using System;
using System.Collections.Generic;
using System.Text;
using RecursiveAI.OneEngine;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using RecursiveAI.OneHtml.Selectors;
using RecursiveAI.OneHtml.Dom;
using ElementState = RecursiveAI.OneEngine.ElementState;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Css;

public sealed class CascadeStyleEngineStateTests
{
    private const string Page = """
        <!doctype html><style>
        div:hover > p { color: red } p:active { color: blue } input:focus + span { color: green } div:focus-within { color: teal }
        li:target ~ li { color: navy } .on > span { color: maroon } .on:hover { font-style: italic } p:last-child { width: 3px } input:checked + span { font-style: italic } input:placeholder-shown { color: gray }
        div:hover > p::before { content: "x" } section:has(input:checked) b { color: red } p:hover span::after { content: "y"; color: red }
        input:focus-visible { width: 7px } div:has(> p:hover) + div { color: olive } :disabled + span { color: purple }
        </style><body><section><div><p>a<span>s</span></p><input type=checkbox><span>c</span><b>b</b></div><div><p>q</p><input placeholder=t><span>d</span></div></section>
        <ul><li id=x>1</li><li>2</li></ul><div><p><span>deep</span></p><input type=radio name=r><span>r</span><input type=radio name=r><button>b</button><span>z</span></div>
        """;

    private static List<MutableNode> Elements(MutableDocument doc)
    {
        var all = new List<MutableNode>();
        var walk = new Stack<MutableNode>([doc.DocumentElement]);
        while (walk.TryPop(out MutableNode node))
        {
            all.Add(node);
            for (MutableNode child = node.LastChild; !child.IsNull; child = child.PreviousSibling)
            {
                if (child.NodeType == 1)
                {
                    walk.Push(child);
                }
            }
        }

        return all;
    }

    private static string Read(CascadeStyleEngine engine, List<MutableNode> elements)
    {
        var text = new StringBuilder();
        foreach (MutableNode element in elements)
        {
            ComputedStyle style = engine.CascadedStyle(element.Slot)!;
            text.Append(element.Slot).Append(' ').Append(style.GetComputedValue("color")).Append(' ').Append(style.GetComputedValue("font-style")).Append(' ')
                .Append(style.GetComputedValue("width"));
            foreach (PseudoElementKind kind in (PseudoElementKind[])[PseudoElementKind.Before, PseudoElementKind.After])
            {
                text.Append(' ').Append(engine.CascadedPseudoStyle(element.Slot, kind)?.GetComputedValue("content"));
            }

            text.Append('\n');
        }

        return text.ToString();
    }

    [Fact]
    public void State_changes_restyle_in_place_to_what_a_fresh_cascade_gives()
    {
        ElementState[] states = [ElementState.Hover, ElementState.Active, ElementState.Focus, ElementState.Target];
        for (int seed = 0; seed < 60; seed++)
        {
            var random = new Random(seed);
            MutableDocument doc = MutableDocument.Parse(Page);
            var engine = new CascadeStyleEngine(doc) { TracksRestyled = true };
            List<MutableNode> elements = Elements(doc);
            var held = new int[states.Length];
            Array.Fill(held, -1);
            var fed = new Dictionary<(int, FormStateKind), bool>();
            var values = new Dictionary<int, string>();
            var seen = new Dictionary<int, ComputedStyle>();
            foreach (MutableNode e in elements)
            {
                seen[e.Slot] = engine.CascadedStyle(e.Slot)!;
            }

            var restyled = new List<(int Slot, ComputedStyle Previous)>();
            var reached = new List<int>();
            for (int step = 0; step < 30; step++)
            {
                int slot = elements[random.Next(elements.Count)].Slot;
                int what = random.Next(9);
                if (what < 4)
                {
                    if (held[what] >= 0)
                    {
                        doc.Store.SetState(held[what], states[what], false);
                    }

                    held[what] = random.Next(4) == 0 ? -1 : slot;
                    if (held[what] >= 0)
                    {
                        doc.Store.SetState(slot, what == 2 && random.Next(2) == 0 ? ElementState.Focus | ElementState.FocusVisible : states[what], true);
                    }
                }
                else if (what < 6)
                {
                    FormStateKind kind = random.Next(3) == 0 ? FormStateKind.Disabled : FormStateKind.Checked;
                    bool value = random.Next(2) == 0;
                    fed[(slot, kind)] = value;
                    engine.SetFormState(slot, kind, value);
                }
                else if (what == 7)
                {
                    MutableNode e = elements[random.Next(1, elements.Count)];
                    e.SetAttribute("class", e.GetAttribute("class") == "on" ? "" : "on");
                }
                else if (what == 8)
                {
                    MutableNode e = elements[random.Next(3, elements.Count)];
                    if (e.LastChild is { IsNull: false, NodeType: 1 } last && last.GetAttribute("class") == "added")
                    {
                        e.RemoveChild(last);
                    }
                    else
                    {
                        MutableNode added = doc.CreateElement("p");
                        added.SetAttribute("class", "added");
                        e.AppendChild(added);
                    }
                }
                else
                {
                    string value = random.Next(2) == 0 ? "" : "typed";
                    values[slot] = value;
                    engine.SetInputValue(slot, value);
                }

                restyled.Clear();
                reached.Clear();
                engine.TakeRestyled(restyled, reached);
                foreach ((int at, ComputedStyle previous) in restyled)
                {
                    Assert.Same(seen[at], previous);
                    seen[at] = engine.CascadedStyle(at)!;
                }

                foreach (MutableNode e in elements)
                {
                    Assert.True(ReferenceEquals(seen[e.Slot], engine.CascadedStyle(e.Slot)), $"seed {seed} step {step}: a change of slot {e.Slot} was not reported");
                }

                using var fresh = new CascadeStyleEngine(doc);
                foreach (((int at, FormStateKind kind), bool value) in fed)
                {
                    fresh.SetFormState(at, kind, value);
                }

                foreach ((int at, string value) in values)
                {
                    fresh.SetInputValue(at, value);
                }

                string expected = Read(fresh, elements), actual = Read(engine, elements);
                doc.Store.StyleEngine = engine;
                Assert.True(expected == actual, $"seed {seed} step {step} what {what} slot {slot}\nexpected:\n{expected}\nactual:\n{actual}");
            }

            Assert.True(engine.StateUpdates > 0);
            engine.Dispose();
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Host_states_restyle_without_setting_the_context(bool withTreeChange)
    {
        MutableDocument doc = MutableDocument.Parse("<!doctype html><style>a:target-current { color: red } a:target-current + b { color: blue } p { width: env(x, 3px) } div::scroll-button(down):disabled { color: red } div::scroll-button(down) { content: 'v' }</style><a id=a>a</a><b id=b>b</b><p id=p>p</p><div id=d>d</div>");
        using var engine = new CascadeStyleEngine(doc) { TracksRestyled = true };
        int Of(string id) => doc.DocumentElement.GetElementById(id).Slot;
        int a = Of("a"), b = Of("b"), p = Of("p"), d = Of("d");
        foreach (int slot in (int[])[a, b, p, d])
        {
            engine.CascadedStyle(slot);
        }

        // Something first, so that the in-place view is there.
        doc.Store.SetState(p, ElementState.Hover, true);
        engine.Flush();
        if (withTreeChange)
        {
            doc.DocumentElement.GetElementById("d").SetAttribute("title", "t");
        }

        engine.SetTargetCurrentSet([a]);
        engine.SetDisabledScrollButtons([(d, PseudoElementKind.ScrollButtonDown)]);

        Assert.Equal("rgb(255, 0, 0)", engine.CascadedStyle(a)!.GetComputedValue("color"));
        Assert.Equal("rgb(0, 0, 255)", engine.CascadedStyle(b)!.GetComputedValue("color"));
        Assert.Equal("rgb(255, 0, 0)", engine.CascadedPseudoStyle(d, PseudoElementKind.ScrollButtonDown)!.GetComputedValue("color"));

        engine.SetTargetCurrentSet([]);
        engine.SetDisabledScrollButtons([]);
        engine.SetEnvironmentValues(EnvironmentValues.Default.With("x", "9px"));

        Assert.NotEqual("rgb(255, 0, 0)", engine.CascadedStyle(a)!.GetComputedValue("color"));
        Assert.NotEqual("rgb(0, 0, 255)", engine.CascadedStyle(b)!.GetComputedValue("color"));
        Assert.NotEqual("rgb(255, 0, 0)", engine.CascadedPseudoStyle(d, PseudoElementKind.ScrollButtonDown)!.GetComputedValue("color"));
        Assert.Equal("9px", engine.CascadedStyle(p)!.GetComputedValue("width"));
    }
}

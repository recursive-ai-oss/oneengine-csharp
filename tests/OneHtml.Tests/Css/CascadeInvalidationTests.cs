using OneRender.Style;
using System;
using System.Collections.Generic;
using System.Linq;
using RecursiveAI.OneEngine;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Mutation;
using FormStateKind = RecursiveAI.OneHtml.Selectors.FormStateKind;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Css;

#pragma warning disable CA1861 // Arrays listed where the random test picks from them.

/// <summary>A flush restyles what a change reaches and leaves the dirt the difference of the styles says.</summary>
public sealed class CascadeInvalidationTests
{
    private static MutableNode Id(MutableDocument doc, string id) => doc.DocumentElement.GetElementById(id);

    private static List<int> Elements(MutableDocument doc)
    {
        var all = new List<int>();
        var walk = new Stack<int>([0]);
        while (walk.TryPop(out int slot))
        {
            if (doc.Store.IsElement(slot))
            {
                all.Add(slot);
                if (doc.Store.ShadowRoot(slot) is >= 0 and int shadow)
                {
                    for (int c = doc.Store.LastChild(shadow); c >= 0; c = doc.Store.PreviousSibling(c))
                    {
                        walk.Push(c);
                    }
                }
            }

            for (int c = doc.Store.LastChild(slot); c >= 0; c = doc.Store.PreviousSibling(c))
            {
                walk.Push(c);
            }
        }

        return all;
    }

    // Styles every element, then forgets the dirt of building the page.
    private static CascadeStyleEngine Styled(MutableDocument doc)
    {
        var engine = new CascadeStyleEngine(doc);
        foreach (int slot in Elements(doc))
        {
            engine.EnsureStyle(slot);
        }

        Clean(doc);
        return engine;
    }

    private static void Clean(MutableDocument doc)
    {
        const Dirt All = Dirt.Style | Dirt.StyleSubtree | Dirt.Boxes | Dirt.Layout | Dirt.Paint | Dirt.Accessibility;
        for (int slot = 0; slot < doc.Store.Count; slot++)
        {
            doc.Store.Clean(slot, All);
            doc.Store.CleanBelow(slot, All);
        }
    }

    [Theory]
    [InlineData("color: red", Dirt.Paint, Dirt.Boxes | Dirt.Layout)]
    [InlineData("font-size: 20px", Dirt.Layout, Dirt.Boxes)]
    [InlineData("white-space-collapse: preserve", Dirt.Boxes, Dirt.None)]
    public void A_change_of_class_leaves_the_dirt_of_the_difference(string declaration, Dirt expected, Dirt unexpected)
    {
        MutableDocument doc = MutableDocument.Parse($"<!doctype html><style>.on {{ {declaration} }}</style><body><div id=a>a</div><div id=b>b</div>");
        using CascadeStyleEngine engine = Styled(doc);
        int a = Id(doc, "a").Slot, b = Id(doc, "b").Slot;

        Id(doc, "a").SetAttribute("class", "on");
        engine.Flush(0);

        Assert.Equal(expected, doc.Store.DirtOf(a) & expected);
        Assert.Equal(Dirt.None, doc.Store.DirtOf(a) & unexpected);
        Assert.Equal(Dirt.None, doc.Store.DirtOf(b));
        Assert.False(doc.Store.IsStyleStale);
    }

    [Fact]
    public void Hover_and_class_changes_on_a_large_page_restyle_a_few_elements()
    {
        string rows = string.Concat(Enumerable.Range(0, 2000).Select(i => $"<div class=row id=r{i}><span id=s{i}>x</span></div>"));
        MutableDocument doc = MutableDocument.Parse("<!doctype html><style>.row:hover{color:blue}.on{color:red}</style><body>" + rows);
        using CascadeStyleEngine engine = Styled(doc);
        int first = Id(doc, "r10").Slot, second = Id(doc, "r1500").Slot;
        doc.Store.SetState(Id(doc, "s10").Slot, ElementState.Hover, true);
        engine.Flush(0);
        Assert.Equal(Dirt.Paint, doc.Store.DirtOf(first));
        Clean(doc);
        int before = engine.Restyled;

        doc.Store.SetState(Id(doc, "s10").Slot, ElementState.Hover, false);
        doc.Store.SetState(Id(doc, "s1500").Slot, ElementState.Hover, true);
        engine.Flush(0);

        Assert.InRange(engine.Restyled - before, 2, 4);
        Assert.Equal(Dirt.Paint, doc.Store.DirtOf(first));
        Assert.Equal(Dirt.Paint, doc.Store.DirtOf(second));
        Assert.Equal(Dirt.None, doc.Store.DirtOf(Id(doc, "r11").Slot));
        before = engine.Restyled;

        Id(doc, "r700").SetAttribute("class", "row on");
        engine.Flush(0);

        Assert.InRange(engine.Restyled - before, 1, 3);
    }

    [Fact]
    public void A_new_viewport_computes_every_value_again()
    {
        MutableDocument doc = MutableDocument.Parse("<!doctype html><body><div id=a style='width:10vw'>a</div>");
        using CascadeStyleEngine engine = Styled(doc);
        int a = Id(doc, "a").Slot;
        Clean(doc);

        engine.SetContext(new StyleContext { Media = MediaFeatures.Default with { Width = 500 } });
        engine.Flush(0);

        Assert.Equal(50, doc.Store.Styles[engine.EnsureStyle(a)].Width.Value);
        Assert.Equal(Dirt.Layout, doc.Store.DirtOf(a) & Dirt.Layout);
    }

    [Fact]
    public void Pseudo_elements_have_slots_while_a_rule_gives_them()
    {
        MutableDocument doc = MutableDocument.Parse("<!doctype html><style>.on::before{content:'x'} div:hover::after{content:'y'}</style><body><div id=a>a</div>");
        using CascadeStyleEngine engine = Styled(doc);
        int a = Id(doc, "a").Slot;
        Assert.Equal(-1, doc.Store.PseudoElement(a, PseudoKind.Before));

        Id(doc, "a").SetAttribute("class", "on");
        doc.Store.SetState(a, ElementState.Hover, true);
        engine.Flush(0);

        Assert.False(doc.Store.Style(doc.Store.PseudoElement(a, PseudoKind.Before)).IsNone);
        Assert.False(doc.Store.Style(doc.Store.PseudoElement(a, PseudoKind.After)).IsNone);
        Assert.Equal(Dirt.Boxes, doc.Store.DirtOf(a) & Dirt.Boxes);
        Clean(doc);

        Id(doc, "a").RemoveAttribute("class");
        doc.Store.SetState(a, ElementState.Hover, false);
        engine.Flush(0);

        Assert.Equal(-1, doc.Store.PseudoElement(a, PseudoKind.Before));
        Assert.Equal(-1, doc.Store.PseudoElement(a, PseudoKind.After));
        Assert.Equal(Dirt.Boxes, doc.Store.DirtOf(a) & Dirt.Boxes);
    }

    [Fact]
    public void Form_state_restyles_what_reads_it()
    {
        MutableDocument doc = MutableDocument.Parse(
            "<!doctype html><style>input:checked + label{color:red} :disabled + label{visibility:hidden} input:placeholder-shown + label{text-transform:uppercase}</style>"
            + "<body><input type=checkbox id=c checked><label id=l>a</label><input id=t placeholder=p><label id=m>b</label>");
        doc.SetFormState(Id(doc, "t"), FormStateKind.Disabled, true);
        using CascadeStyleEngine engine = Styled(doc);
        int l = Id(doc, "l").Slot, m = Id(doc, "m").Slot;
        string Read(int slot, string name) => doc.Store.Styles[engine.EnsureStyle(slot)].GetPropertyValue(name)!;
        Assert.Equal("hidden", Read(m, "visibility"));
        string checkedColor = Read(l, "color");

        doc.SetFormState(Id(doc, "c"), FormStateKind.Checked, false);
        doc.SetFormState(Id(doc, "t"), FormStateKind.Disabled, null);
        doc.Store.EnsureStyle(l);

        Assert.NotEqual(checkedColor, Read(l, "color"));
        Assert.Equal("visible", Read(m, "visibility"));
        Assert.Equal(Dirt.Paint, doc.Store.DirtOf(l) & Dirt.Paint);
        Assert.Equal("uppercase", Read(m, "text-transform"));

        Id(doc, "t").Value = "typed";
        Assert.Equal("none", Read(m, "text-transform"));

        // State given to an element while it is out of the tree comes back with it.
        MutableNode box = Id(doc, "c"), body = box.Parent;
        body.RemoveChild(box);
        engine.Flush(0);
        doc.SetFormState(box, FormStateKind.Checked, true);
        engine.Flush(0);
        body.InsertBefore(box, Id(doc, "l"));
        Assert.Equal(checkedColor, Read(l, "color"));
    }

    [Fact]
    public void The_store_asks_the_engine_for_a_style_it_does_not_have()
    {
        MutableDocument doc = MutableDocument.Parse("<!doctype html><body><div id=a>a</div>");
        using var engine = new CascadeStyleEngine(doc);
        engine.Flush(0);
        int a = Id(doc, "a").Slot;

        doc.Store.EnsureStyle(a);

        Assert.False(doc.Store.Style(a).IsNone);
    }

    [Fact]
    public void Elements_whose_selectors_answer_as_before_are_not_cascaded_again()
    {
        string rows = string.Concat(Enumerable.Range(0, 50).Select(i => $"<p class=x id=p{i}>x</p>"));
        MutableDocument doc = MutableDocument.Parse("<!doctype html><style>section.on .x{color:red} li:first-child{color:blue} .on + p{color:red}</style><body><div id=d>" + rows + "</div><ul id=u>"
            + string.Concat(Enumerable.Range(0, 50).Select(i => $"<li id=l{i}>x</li>")));
        using CascadeStyleEngine engine = Styled(doc);

        // The first change of each kind finds no matches kept from the flush before and cascades.
        Id(doc, "d").SetAttribute("class", "on");
        Id(doc, "u").AppendChild(doc.CreateElement("li"));
        engine.Flush(0);
        int before = engine.Confirmed;

        Id(doc, "d").SetAttribute("class", "");
        Id(doc, "u").AppendChild(doc.CreateElement("li"));
        engine.Flush(0);

        Assert.InRange(engine.Confirmed - before, 100, 110);
    }

    [Fact]
    public void A_color_scheme_named_by_the_page_computes_every_value_again()
    {
        MutableDocument doc = MutableDocument.Parse("<!doctype html><head></head><body><div id=a style='color:light-dark(red, blue)'>a</div>");
        using var engine = new CascadeStyleEngine(doc, new StyleContext { Media = MediaFeatures.Default with { ColorScheme = PrefersColorScheme.Dark } });
        int a = Id(doc, "a").Slot;
        string Read() => doc.Store.Styles[engine.EnsureStyle(a)].GetPropertyValue("color")!;
        string light = Read();

        MutableNode meta = doc.CreateElement("meta");
        meta.SetAttribute("name", "color-scheme");
        meta.SetAttribute("content", "light dark");
        doc.DocumentElement.FirstChild.AppendChild(meta);
        string dark = Read();
        Assert.NotEqual(light, dark);

        meta.SetAttribute("content", "light");
        Assert.Equal(light, Read());
    }

    private const string Page =
        "<!doctype html><style>.a{color:red}.b .c{letter-spacing:9px}.a:has(.d) p{text-indent:3px}.b + div{white-space-collapse:preserve}.c::before{content:'c';color:inherit}" +
        "div:hover{visibility:hidden}.a:hover .c{font-size:20px}p:focus{text-transform:uppercase}html.d{font-size:24px}.d{text-indent:2rem}p:active + p{word-spacing:1px}</style>" +
        "<body><div id=e0><div id=e1><p id=e2>1</p><p id=e3>2</p></div><div id=e4><span id=e5>3</span></div></div><div id=e6><p id=e7>4</p></div>";

    // Without :has(), which answers most changes of shape by looking at everything, so that what else is derived is tested too.
    private const string ShapePage =
        "<!doctype html><style>p:first-child{color:red}p:last-child{letter-spacing:9px}p:nth-child(2) span{text-indent:3px}.a ~ div{white-space-collapse:preserve}" +
        "p:empty{visibility:hidden}.b > p::after{content:'a'}[data-x] p{word-spacing:1px}input:checked ~ span{text-transform:uppercase}fieldset:disabled + p{font-size:20px}" +
        "div:first-child:hover p{text-transform:lowercase}p:empty + p{font-size:12px}#e1 p + p{color:blue}</style>" +
        "<body><div id=e0><div id=e1><p id=e2>1</p><p id=e3><span>2</span></p></div><div id=e4><input type=checkbox id=c><span id=e5>3</span></div></div>" +
        "<fieldset id=f><input type=radio name=r id=e6></fieldset><p id=e7>4</p>";

    [Theory]
    [InlineData(1, false)]
    [InlineData(2, false)]
    [InlineData(3, false)]
    [InlineData(4, false)]
    [InlineData(1, true)]
    [InlineData(2, true)]
    [InlineData(3, true)]
    [InlineData(4, true)]
    [InlineData(5, true)]
    [InlineData(6, true)]
    public void Random_changes_equal_a_fresh_cascade(int seed, bool shapes)
    {
        MutableDocument doc = MutableDocument.Parse(shapes ? ShapePage : Page);
        using CascadeStyleEngine engine = Styled(doc);
        var rng = new Random(seed);
        ElementState[] states = [ElementState.Hover, ElementState.Focus, ElementState.Active];
        var set = new int[states.Length];
        Array.Fill(set, -1);
        string[] classes = ["", "a", "b", "c", "d", "a b", "b c"];
        for (int step = 0; step < 120; step++)
        {
            MutableNode node = rng.Next(9) == 8 ? doc.DocumentElement : Id(doc, "e" + rng.Next(8));
            int op = rng.Next(shapes ? 12 : 6);
            if (node.IsNull)
            {
                continue;
            }

            if (op < 2)
            {
                node.SetAttribute("class", classes[rng.Next(classes.Length)]);
            }
            else if (op < 5)
            {
                int s = op - 2;
                if (set[s] >= 0)
                {
                    doc.Store.SetState(set[s], states[s], false);
                }

                set[s] = node.Slot;
                doc.Store.SetState(node.Slot, states[s], true);
            }
            else if (op == 6)
            {
                if (!node.RemoveAttribute("data-x"))
                {
                    node.SetAttribute("data-x", "");
                }
            }
            else if (op == 7)
            {
                MutableNode added = doc.CreateElement("p");
                if (rng.Next(2) == 0)
                {
                    added.SetTextContent("n");
                }

                node.InsertBefore(added, rng.Next(2) == 0 ? node.FirstChild : default);
            }
            else if (op == 8)
            {
                MutableNode last = node.LastChild;
                if (!last.IsNull && last.Kind == NodeKind.Element && last.GetAttribute("id") is null)
                {
                    last.Remove();
                }
            }
            else if (op == 9)
            {
                if (node.LastChild is { IsNull: false, Kind: NodeKind.Text } text)
                {
                    text.SetData(text.Data.Length == 0 ? "t" : "");
                }
            }
            else if (op is 10 or 11)
            {
                (string id, string name) = op == 10 ? ("c", "checked") : ("f", "disabled");
                MutableNode control = Id(doc, id);
                if (!control.IsNull && !control.RemoveAttribute(name))
                {
                    control.SetAttribute(name, "");
                }
            }
            else if (node != doc.DocumentElement)
            {
                // Out of the tree for a flush, then back somewhere else.
                MutableNode parent = node.Parent;
                parent.RemoveChild(node);
                engine.Flush(0);
                MutableNode to = Id(doc, "e" + rng.Next(8));
                (to.IsNull || Contains(node, to) ? parent : to).AppendChild(node);
            }

            engine.Flush(0);

            doc.Commit();
            MutableDocument copy = MutableDocument.Create(doc.Snapshot().Document);
            using var fresh = new CascadeStyleEngine(copy);
            List<int> mine = Elements(doc), theirs = Elements(copy);
            Assert.Equal(theirs.Count, mine.Count);
            for (int i = 0; i < mine.Count; i++)
            {
                for (int s = 0; s < states.Length; s++)
                {
                    if (mine[i] == set[s])
                    {
                        copy.Store.SetState(theirs[i], states[s], true);
                    }
                }
            }

            for (int i = 0; i < mine.Count; i++)
            {
                StyleId expected = fresh.EnsureStyle(theirs[i]);
                StyleId actual = engine.EnsureStyle(mine[i]);
                string where = $"seed {seed} step {step} element {i}";
                AssertSame(copy.Store, expected, doc.Store, actual, where);
                foreach (PseudoKind kind in new[] { PseudoKind.Before, PseudoKind.After })
                {
                    int a = copy.Store.PseudoElement(theirs[i], kind), b = doc.Store.PseudoElement(mine[i], kind);
                    Assert.True((a < 0) == (b < 0), where + " " + kind);
                    if (a >= 0)
                    {
                        AssertSame(copy.Store, copy.Store.Style(a), doc.Store, doc.Store.Style(b), where + " " + kind);
                    }
                }
            }
        }
    }

    private const string ScopedPage =
        "<!doctype html><style>div:has(.a) p{color:red}section:has(> p:hover)::before{content:'h'}p:has(+ .b){letter-spacing:9px}" +
        "p:has(~ .c) span{text-indent:3px}body:has(.d) .e{visibility:hidden}#top:has(span.a) + p{word-spacing:1px}.a .b{font-size:20px}" +
        ".c ~ .d p{text-transform:uppercase}div:has(x-h.a) .b{white-space-collapse:preserve}x-h::part(q){color:blue}.a x-h::part(q){color:green}" +
        "ul:has(li:first-child.a) li{color:teal}</style>" +
        "<body><section id=top><div><p>1</p><p><span>2</span></p><x-h><template shadowrootmode=open>" +
        "<style>:host(.a) p{color:navy}:host(.b) .e{text-indent:7px}::slotted(.c){letter-spacing:2px}.d ::slotted(p){word-spacing:4px}" +
        ":host(:has(.e)) i{color:olive}.a p{font-size:14px}div:has(.b) i{visibility:hidden}</style>" +
        "<div><i>i</i><slot></slot><p part=q>s</p></div></template><p class=x>l</p><span>m</span></x-h></div></section>" +
        "<ul><li>1</li><li>2</li></ul><p class=e>4</p>";

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    [InlineData(20)]
    [InlineData(87)]
    [InlineData(105)]
    [InlineData(135)]
    [InlineData(166)]
    [InlineData(239)]
    [InlineData(259)]
    [InlineData(282)]
    [InlineData(369)]
    [InlineData(393)]
    public void Random_changes_under_has_and_shadow_trees_equal_a_fresh_cascade(int seed)
    {
        MutableDocument doc = MutableDocument.ParseFromString(ScopedPage, "text/html", declarativeShadowRoots: true);
        using CascadeStyleEngine engine = Styled(doc);
        var rng = new Random(seed);
        string[] classes = ["", "a", "b", "c", "d", "e", "a b", "c d"];
        int hover = -1;
        for (int step = 0; step < 150; step++)
        {
            List<int> all = Elements(doc);
            MutableNode node = Node(doc, all[rng.Next(all.Count)]);
            if (node.LocalName is "html" or "head" or "style")
            {
                continue;
            }

            int op = rng.Next(9);
            if (op < 4)
            {
                node.SetAttribute("class", classes[rng.Next(classes.Length)]);
            }
            else if (op == 4)
            {
                if (hover >= 0)
                {
                    doc.Store.SetState(hover, ElementState.Hover, false);
                }

                hover = node.Slot;
                doc.Store.SetState(hover, ElementState.Hover, true);
            }
            else if (op == 5)
            {
                string[] names = ["p", "span", "li", "slot"];
                MutableNode added = doc.CreateElement(names[rng.Next(names.Length)]);
                added.SetAttribute("class", classes[rng.Next(classes.Length)]);
                node.InsertBefore(added, rng.Next(2) == 0 ? node.FirstChild : default);
            }
            else if (op == 6)
            {
                MutableNode last = node.LastChild;
                if (!last.IsNull && last.Kind == NodeKind.Element && last.LocalName is "p" or "span" or "li" or "slot")
                {
                    last.Remove();
                    if (hover >= 0 && !doc.Store.IsElement(hover))
                    {
                        hover = -1;
                    }
                }
            }
            else if (op == 7)
            {
                if (node.LastChild is { IsNull: false, Kind: NodeKind.Text } text)
                {
                    text.SetData(text.Data.Length == 0 ? "t" : "");
                }
            }
            else if (node.LocalName == "div" && node.ShadowRoot.IsNull && rng.Next(3) == 0)
            {
                node.AttachShadow(new ShadowRootInit(ShadowRootMode.Open)).SetInnerHtml("<style>:host{color:maroon}::slotted(*){text-indent:5px}</style><slot></slot>");
            }

            engine.Flush(0);
            AssertFresh(doc, engine, hover, $"seed {seed} step {step}");
        }
    }

    private const string MixedRules =
        "#top{width:50vw}.a{height:10vh;margin-left:2rem}:root{--w:1px}.v{--w:3vw}.c{padding-left:var(--w)}p::before{content:'b';width:var(--w)}" +
        "@media (max-width:600px){.b{color:red}.d p{display:inline}}@media (prefers-color-scheme:dark){.e{color:white}}" +
        ".d{color-scheme:light dark;background-color:light-dark(white,black)}" +
        "input:checked + label{color:red}input:checked + label::before{content:'c'}form:invalid p{letter-spacing:2px}:placeholder-shown{text-indent:1px}" +
        "input:disabled ~ span{visibility:hidden}fieldset:disabled .a{word-spacing:3px}" +
        ":focus{color:green}div:focus-within > p{margin-left:5px}p:focus::after{content:'f'}p:hover::after{content:'h'}.a:active .b{color:blue}" +
        ":dir(rtl){text-transform:uppercase}:dir(rtl) > p::before{content:'r'}[data-x] + .b{letter-spacing:4px}section:has(.d) p{height:7px}x-h::part(q){color:navy}.a x-h::part(r){color:teal}";

    private const string MixedPage =
        "<!doctype html><style>" + MixedRules + "</style><body><section id=top><div><p>1</p><form><input type=checkbox><label>l</label>" +
        "<input type=radio name=g required><input type=radio name=g><input placeholder=h required><span>s</span><p>in form</p></form></div>" +
        "<div dir=auto><p>abc</p></div><x-h><template shadowrootmode=open><style>:host(.a) p{color:navy}::slotted(.c){letter-spacing:2px}" +
        ".d{width:4vw}</style><div><x-i exportparts=r><template shadowrootmode=open><i part=r>r</i></template></x-i><slot></slot><p part=q>s</p></div></template>" +
        "<p class=c>l</p><span>m</span></x-h></section><fieldset><p class=a>f</p></fieldset><ul><li>1</li><li>2</li></ul>";

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    public void Random_changes_of_state_sheets_and_media_equal_a_fresh_cascade(int seed)
    {
        MutableDocument doc = MutableDocument.ParseFromString(MixedPage, "text/html", declarativeShadowRoots: true);
        var context = new StyleContext();
        using var engine = new CascadeStyleEngine(doc, context);
        foreach (int slot in Elements(doc))
        {
            engine.EnsureStyle(slot);
        }

        var rng = new Random(seed);
        string[] classes = ["", "a", "b", "c", "d", "e", "v", "a b", "c d"];
        string[] texts = ["", "abc", "\u05d0\u05d1", "1"];
        int hover = -1, active = -1, focus = -1;
        var forms = new List<(MutableNode Node, FormStateKind Kind, bool On)>();
        var sheets = new List<MutableNode>();
        for (int step = 0; step < 150; step++)
        {
            List<int> all = Elements(doc);
            MutableNode node = Node(doc, all[rng.Next(all.Count)]);
            if (node.LocalName is "html" or "head" or "style")
            {
                continue;
            }

            string did;
            switch (rng.Next(14))
            {
                case 0 or 1:
                    did = "class";
                    node.SetAttribute("class", classes[rng.Next(classes.Length)]);
                    break;
                case 2:
                    Move(ref hover, ElementState.Hover, node.Slot);
                    did = "hover";
                    break;
                case 3:
                    Move(ref active, ElementState.Active, node.Slot);
                    did = "active";
                    break;
                case 4:
                    Move(ref focus, ElementState.Focus, node.Slot);
                    did = "focus";
                    break;
                case 5:
                    MutableNode added = doc.CreateElement(new[] { "p", "span", "li", "slot", "input" }[rng.Next(5)]);
                    added.SetAttribute("class", classes[rng.Next(classes.Length)]);
                    node.InsertBefore(added, rng.Next(2) == 0 ? node.FirstChild : default);
                    did = "insert";
                    break;
                case 6:
                    did = "remove";
                    if (node.LocalName is not ("body" or "x-h" or "x-i") && rng.Next(3) == 0)
                    {
                        node.Remove();
                    }

                    break;
                case 7:
                    did = "text";
                    if (node.FirstChild is { IsNull: false, Kind: NodeKind.Text } text)
                    {
                        text.SetData(texts[rng.Next(texts.Length)]);
                    }

                    break;
                case 8:
                    string name = new[] { "data-x", "dir", "part", "id", "disabled", "slot", "exportparts", "checked", "required" }[rng.Next(9)];
                    did = name;
                    if (node.HasAttribute(name))
                    {
                        node.RemoveAttribute(name);
                    }
                    else
                    {
                        node.SetAttribute(name, name switch { "dir" => new[] { "auto", "rtl" }[rng.Next(2)], "part" => new[] { "q", "r" }[rng.Next(2)], "exportparts" => "r", "id" => "top", _ => "" });
                    }

                    break;
                case 9:
                    did = "form state";
                    if (node.LocalName == "input")
                    {
                        FormStateKind kind = new[] { FormStateKind.Checked, FormStateKind.Disabled }[rng.Next(2)];
                        bool on = rng.Next(2) == 0;
                        doc.SetFormState(node, kind, on);
                        forms.Add((node, kind, on));
                    }

                    break;
                case 10:
                    did = "sheet";
                    if (sheets.Count > 0 && rng.Next(2) == 0)
                    {
                        sheets[^1].Remove();
                        sheets.RemoveAt(sheets.Count - 1);
                    }
                    else
                    {
                        MutableNode sheet = doc.CreateElement("style");
                        sheet.AppendChild(doc.CreateTextNode(new[] { ".a p{color:olive}", ".b + span{width:3px}", "div:has(.c){margin-left:9px}", "li:hover::before{content:'z'}" }[rng.Next(4)]));
                        doc.DocumentElement.FirstChild.AppendChild(sheet);
                        sheets.Add(sheet);
                    }

                    break;
                case 11:
                    did = "media";
                    context = context with
                    {
                        Media = MediaFeatures.Default with { Width = rng.Next(2) == 0 ? 500 : 900, Height = rng.Next(2) == 0 ? 400 : 700, ColorScheme = rng.Next(2) == 0 ? PrefersColorScheme.Dark : PrefersColorScheme.Light },
                    };
                    engine.SetContext(context);
                    break;
                default:
                    did = "attach";
                    if (node.LocalName == "div" && node.ShadowRoot.IsNull && rng.Next(3) == 0)
                    {
                        node.AttachShadow(new ShadowRootInit(ShadowRootMode.Open)).SetInnerHtml("<style>:host{color:maroon}::slotted(*){text-indent:5px}</style><slot></slot>");
                    }

                    break;
            }

            engine.Flush(0);

            doc.Commit();
            MutableDocument copy = MutableDocument.Create(doc.Snapshot().Document);
            using var fresh = new CascadeStyleEngine(copy, context);
            List<int> mine = Elements(doc), theirs = Elements(copy);
            Assert.Equal(theirs.Count, mine.Count);
            MutableNode Theirs(int slot) => mine.IndexOf(slot) is >= 0 and int at ? Node(copy, theirs[at]) : default;
            foreach ((int slot, ElementState bit) in new[] { (hover, ElementState.Hover), (active, ElementState.Active), (focus, ElementState.Focus) })
            {
                if (slot >= 0 && !Theirs(slot).IsNull)
                {
                    copy.Store.SetState(Theirs(slot).Slot, bit, true);
                }
            }

            foreach ((MutableNode input, FormStateKind kind, bool on) in forms)
            {
                if (doc.Store.IsElement(input.Slot) && !Theirs(input.Slot).IsNull)
                {
                    copy.SetFormState(Theirs(input.Slot), kind, on);
                }
            }

            for (int i = 0; i < mine.Count; i++)
            {
                string where = $"seed {seed} step {step} after {did} element {i} {doc.Store.Atoms.NameOf(doc.Store.Name(mine[i]))}";
                AssertSame(copy.Store, fresh.EnsureStyle(theirs[i]), doc.Store, engine.EnsureStyle(mine[i]), where);
                foreach (PseudoKind kind in new[] { PseudoKind.Before, PseudoKind.After })
                {
                    int a = copy.Store.PseudoElement(theirs[i], kind), b = doc.Store.PseudoElement(mine[i], kind);
                    Assert.True((a < 0) == (b < 0), where + " " + kind);
                    if (a >= 0)
                    {
                        AssertSame(copy.Store, copy.Store.Style(a), doc.Store, doc.Store.Style(b), where + " " + kind);
                    }
                }
            }
        }

        void Move(ref int holder, ElementState bit, int to)
        {
            if (holder >= 0 && doc.Store.IsElement(holder))
            {
                doc.Store.SetState(holder, bit, false);
            }

            holder = to;
            doc.Store.SetState(to, bit, true);
        }
    }

    [Fact]
    public void A_change_in_a_page_with_has_and_shadow_trees_cascades_a_few_elements()
    {
        string rows = string.Concat(Enumerable.Repeat("<div class=row><span>a</span><b>b</b></div>", 500));
        MutableDocument doc = MutableDocument.ParseFromString(
            "<!doctype html><style>body:has(.open) .menu{color:red}.form:has(input:focus) label{color:blue}.q .hint{color:green}</style>" +
            "<body><div class=form><label>l</label><div id=q><b class=hint>h</b></div></div><x-h><template shadowrootmode=open><p>s</p></template></x-h>" + rows,
            "text/html", declarativeShadowRoots: true);
        using CascadeStyleEngine engine = Styled(doc);
        MutableNode q = Id(doc, "q");

        int before = engine.Visited;
        q.SetAttribute("class", "q");
        engine.Flush(0);
        Assert.InRange(engine.Visited - before, 1, 5);

        before = engine.Visited;
        q.SetAttribute("class", "open");
        engine.Flush(0);
        Assert.InRange(engine.Visited - before, 1, 5);

        before = engine.Visited;
        q.AppendChild(doc.CreateElement("em"));
        engine.Flush(0);
        Assert.InRange(engine.Visited - before, 0, 8);
        AssertFresh(doc, engine, -1, "large");
    }

    [Fact]
    public void A_viewport_a_sheet_a_control_and_a_wide_has_cascade_a_few_elements()
    {
        string rows = string.Concat(Enumerable.Repeat("<div class=row><span>a</span><b>b</b></div>", 500));
        MutableDocument doc = MutableDocument.Parse(
            "<!doctype html><style>#w{width:10vw} input:checked + label{color:red} body:has(:checked) .e{visibility:hidden}</style>"
            + "<body><div id=w>w</div><input type=checkbox id=c><label id=l>l</label><p class=e>e</p><x-h><template shadowrootmode=open><i>i</i></template></x-h>" + rows);
        var context = new StyleContext();
        using var engine = new CascadeStyleEngine(doc, context);
        foreach (int slot in Elements(doc))
        {
            engine.EnsureStyle(slot);
        }

        int Cascades(Action change)
        {
            engine.Flush(0);
            int before = engine.Visited;
            change();
            engine.Flush(0);
            return engine.Visited - before;
        }

        Assert.InRange(Cascades(() => engine.SetContext(context with { Media = MediaFeatures.Default with { Width = 500 } })), 1, 3);
        Assert.Equal(50, doc.Store.Styles[engine.EnsureStyle(Id(doc, "w").Slot)].Width.Value);
        Assert.InRange(Cascades(() => doc.SetFormState(Id(doc, "c"), FormStateKind.Checked, true)), 1, 8);
        MutableNode sheet = doc.CreateElement("style");
        sheet.AppendChild(doc.CreateTextNode("#l{color:blue}"));
        Assert.InRange(Cascades(() => doc.DocumentElement.FirstChild.AppendChild(sheet)), 1, 8);
        Assert.InRange(Cascades(() => Id(doc, "c").SetAttribute("class", "x")), 1, 8);
    }

    private static MutableNode Node(MutableDocument doc, int slot) => doc.NodeAt(slot);

    private static void AssertFresh(MutableDocument doc, CascadeStyleEngine engine, int hover, string what)
    {
        doc.Commit();
        MutableDocument copy = MutableDocument.Create(doc.Snapshot().Document);
        using var fresh = new CascadeStyleEngine(copy);
        List<int> mine = Elements(doc), theirs = Elements(copy);
        Assert.Equal(theirs.Count, mine.Count);
        if (mine.IndexOf(hover) is >= 0 and int at)
        {
            copy.Store.SetState(theirs[at], ElementState.Hover, true);
        }

        for (int i = 0; i < mine.Count; i++)
        {
            string where = $"{what} element {i} {doc.Store.Atoms.NameOf(doc.Store.Name(mine[i]))}";
            AssertSame(copy.Store, fresh.EnsureStyle(theirs[i]), doc.Store, engine.EnsureStyle(mine[i]), where);
            foreach (PseudoKind kind in new[] { PseudoKind.Before, PseudoKind.After })
            {
                int a = copy.Store.PseudoElement(theirs[i], kind), b = doc.Store.PseudoElement(mine[i], kind);
                Assert.True((a < 0) == (b < 0), where + " " + kind);
            }
        }
    }

    private static bool Contains(MutableNode node, MutableNode other)
    {
        for (; !other.IsNull; other = other.Parent)
        {
            if (other == node)
            {
                return true;
            }
        }

        return false;
    }

    private static string Html(MutableDocument doc)
    {
        doc.Commit();
        var now = doc.Snapshot().Document;
        return "<!doctype html>" + now.SerializeNode(now.DocumentElement);
    }

    private static void AssertSame(NodeStore expected, StyleId e, NodeStore actual, StyleId a, string where)
    {
        ComputedValues x = expected.Styles[e], y = actual.Styles[a];
        if (!ComputedValues.ValueEquals(in x, in y))
        {
            foreach (string name in new[] { "color", "letter-spacing", "text-indent", "white-space-collapse", "visibility", "text-transform", "font-size", "word-spacing", "width", "height", "margin-left", "display", "direction", "background-color" })
            {
                Assert.True(x.GetPropertyValue(name) == y.GetPropertyValue(name), $"{where} {name}: {y.GetPropertyValue(name)} instead of {x.GetPropertyValue(name)}");
            }

            Assert.Fail(where + ": the values differ");
        }
    }
}

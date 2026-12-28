using System.Collections.Generic;
using RecursiveAI.OneEngine;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Css;

public sealed class CascadeStyleEnginePageTests
{
    private static int Slot(MutableDocument doc, string id) => doc.DocumentElement.GetElementById(id).Slot;

    private static (List<(int Slot, ComputedStyle Previous)> Restyled, List<int> Reached) Take(CascadeStyleEngine engine)
    {
        var restyled = new List<(int, ComputedStyle)>();
        var reached = new List<int>();
        engine.TakeRestyled(restyled, reached);
        return (restyled, reached);
    }

    [Fact]
    public void A_change_reports_the_replaced_styles_and_the_elements_it_reached()
    {
        MutableDocument doc = MutableDocument.Parse("<!doctype html><style>.on { color: red } .mark::before { content: 'x' }</style><p id=a>a</p><p id=b>b</p><p id=c>c</p>");
        using var engine = new CascadeStyleEngine(doc) { TracksRestyled = true };
        int a = Slot(doc, "a"), b = Slot(doc, "b"), c = Slot(doc, "c");
        ComputedStyle before = engine.CascadedStyle(a)!;
        engine.CascadedStyle(b);
        engine.CascadedStyle(c);
        Take(engine);

        doc.DocumentElement.GetElementById("a").SetAttribute("class", "on");
        doc.DocumentElement.GetElementById("b").SetAttribute("class", "mark");
        var (restyled, reached) = Take(engine);

        Assert.Equal((a, before), Assert.Single(restyled));
        Assert.Contains(b, reached);
        Assert.DoesNotContain(c, reached);
        Assert.Equal("rgb(255, 0, 0)", engine.CascadedStyle(a)!.GetComputedValue("color"));
        Assert.NotNull(engine.CascadedPseudoStyle(b, PseudoElementKind.Before));
        Assert.Empty(Take(engine).Restyled);
    }

    [Fact]
    public void Container_sizes_restyle_what_is_inside_the_container()
    {
        MutableDocument doc = MutableDocument.Parse("""
            <!doctype html><style>#box { container-type: inline-size } @container (min-width: 200px) { p { color: red } }
            span { width: 10cqw }</style><div id=box><p id=p>p</p><span id=s>s</span></div><p id=out>o</p>
            """);
        using var engine = new CascadeStyleEngine(doc) { TracksRestyled = true };
        int box = Slot(doc, "box"), p = Slot(doc, "p"), s = Slot(doc, "s"), outside = Slot(doc, "out");
        ComputedStyle unsized = engine.CascadedStyle(p)!;
        engine.CascadedStyle(s);
        engine.CascadedStyle(outside);
        Take(engine);

        engine.SetContainerSizes([(box, new ContainerSize(300, 50))]);
        var (restyled, reached) = Take(engine);

        Assert.Equal("rgb(255, 0, 0)", engine.CascadedStyle(p)!.GetComputedValue("color"));
        Assert.Contains(restyled, r => r.Slot == s);
        Assert.Equal(1, engine.Cascade.Context.ContainerSizes.Count);
        Assert.Contains(restyled, r => r.Slot == p && ReferenceEquals(r.Previous, unsized));
        Assert.DoesNotContain(restyled, r => r.Slot == outside);
        Assert.DoesNotContain(outside, reached);
        Assert.Equal(30, engine.Store.Styles[engine.EnsureStyle(s)].Width.Resolve(0));

        engine.SetContainerSizes([(box, new ContainerSize(300, 50))]);
        Assert.Empty(Take(engine).Reached);

        engine.SetContainerSizes([(box, new ContainerSize(100, 50))]);
        Assert.Equal(10, engine.Store.Styles[engine.EnsureStyle(s)].Width.Resolve(0));
        Assert.Equal(unsized.GetComputedValue("color"), engine.CascadedStyle(p)!.GetComputedValue("color"));
    }

    [Fact]
    public void Styles_under_overrides_are_read_from_the_cascade_after_a_change()
    {
        MutableDocument doc = MutableDocument.Parse("<!doctype html><style>div, p { width: var(--w, 10px) }</style><div id=d><p id=p>x</p></div>");
        using var engine = new CascadeStyleEngine(doc);
        engine.CascadedStyle(Slot(doc, "p"));
        doc.DocumentElement.GetElementById("d").AppendChild(doc.CreateElement("span"));

        var overrides = new CustomPropertyOverrides();
        overrides.Set(engine.NodeAt(Slot(doc, "d")), "--w", "20px");

        Assert.Equal("20px", engine.Cascade.GetStyle(engine.NodeAt(Slot(doc, "p")), overrides).GetComputedValue("width"));
        Assert.Equal("10px", engine.CascadedStyle(Slot(doc, "p"))!.GetComputedValue("width"));
    }
}

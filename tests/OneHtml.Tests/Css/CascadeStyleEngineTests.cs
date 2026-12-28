using System;
using RecursiveAI.OneEngine;
using OneRender.Style;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Css;

public sealed class CascadeStyleEngineTests
{
    private const string Page = """
        <!doctype html><style>
        .a { color: red } .b { color: blue } .a::before { content: "x" } p { display: block }
        </style><body><div class=a id=d><p id=p>one</p><p id=q>two</p></div>
        """;

    private static int Slot(MutableDocument doc, string id) => doc.DocumentElement.GetElementById(id).Slot;

    [Fact]
    public void Styles_are_recorded_by_slot_shared_and_follow_changes()
    {
        MutableDocument doc = MutableDocument.Parse(Page);
        using var engine = new CascadeStyleEngine(doc);
        int d = Slot(doc, "d"), p = Slot(doc, "p"), q = Slot(doc, "q");

        StyleId first = engine.EnsureStyle(p);

        Assert.False(first.IsNone);
        Assert.Equal(first, doc.Store.Style(p));
        Assert.Equal(first, engine.EnsureStyle(q));
        Assert.True(engine.IsDeclared(p, PropertyTable.IdOf("display")));
        Assert.False(engine.IsDeclared(p, PropertyTable.IdOf("color")));
        Assert.False(engine.GetPseudoStyle(d, PseudoElementKind.Before).IsNone);
        Assert.True(engine.GetPseudoStyle(p, PseudoElementKind.Before).IsNone);

        doc.DocumentElement.GetElementById("d").SetAttribute("class", "b");

        Assert.NotEqual(first, engine.EnsureStyle(p));
        Assert.True(engine.GetPseudoStyle(d, PseudoElementKind.Before).IsNone);
    }

    [Fact]
    public void Styles_hold_computed_values_that_follow_the_parent_and_the_root()
    {
        MutableDocument doc = MutableDocument.Parse("<!doctype html><style>html { font-size: 10px } div { font-size: 2em } p { width: 3rem; margin-left: 1em }</style><div><p id=p>x</p></div>");
        using var engine = new CascadeStyleEngine(doc);

        ref readonly ComputedValues p = ref doc.Store.Styles[engine.EnsureStyle(Slot(doc, "p"))];

        Assert.Equal(20, p.FontSize);
        Assert.Equal(30, p.Width.Value);
        Assert.Equal(20, p.MarginLeft.Value);
    }

    [Fact]
    public void A_current_style_is_read_without_allocating()
    {
        MutableDocument doc = MutableDocument.Parse(Page);
        using var engine = new CascadeStyleEngine(doc);
        int p = Slot(doc, "p");
        engine.EnsureStyle(p);

        long before = GC.GetAllocatedBytesForCurrentThread();
        engine.EnsureStyle(p);

        Assert.Equal(before, GC.GetAllocatedBytesForCurrentThread());
    }

    [Fact]
    public void A_deep_tree_does_not_exhaust_the_stack()
    {
        MutableDocument doc = MutableDocument.Parse("<body>");
        MutableNode at = doc.DocumentElement.LastChild;
        for (int i = 0; i < 4_000; i++)
        {
            MutableNode child = doc.CreateElement("div");
            at.AppendChild(child);
            at = child;
        }

        using var engine = new CascadeStyleEngine(doc);

        Assert.False(engine.EnsureStyle(at.Slot).IsNone);
    }
}

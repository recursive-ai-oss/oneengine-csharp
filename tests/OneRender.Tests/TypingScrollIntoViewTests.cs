using OneRender.Interaction;
using OneRender.Image;
using OneRender.Layout;
using OneRender.TestSupport;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>Typing into a field that was scrolled out of sight brings the caret back inside the viewport's scroll-padding (CSS Scroll Snap 1 §3.2).</summary>
public class TypingScrollIntoViewTests
{
    [Theory]
    [InlineData("input")]
    [InlineData("textarea")]
    public void TheCaretComesBackBelowTheRootsScrollPadding(string tag)
    {
        InteractivePage p = Ix.Page("<div style='height:900px'></div><" + tag + " id=f></" + tag + "><div style='height:900px'></div>", 400, 300,
            "body{margin:0}:root{scroll-padding-top:100px}");
        var f = Ix.Id(p, "f");
        p.Focus(f);
        p.ScrollViewport(new ScrollToOptions { Top = 1500 });
        p.InsertText("a");
        Assert.InRange(p.Layout.GetBoundingClientRect(f).Y, 80, 120);
    }

    [Theory]
    [InlineData("input", false)]
    [InlineData("input", true)]
    [InlineData("textarea", false)]
    [InlineData("textarea", true)]
    public void TypingIntoAFieldInViewCostsNoLayoutAndNoAllocationMore(string tag, bool listenerChangesThePage)
    {
        // Fills the text caches both measured runs share.
        Typed(tag, listenerChangesThePage, reveal: true);
        var with = Typed(tag, listenerChangesThePage, reveal: true);
        var without = Typed(tag, listenerChangesThePage, reveal: false);
        Assert.Equal(without.Layouts, with.Layouts);
        Assert.Equal(without.FullWalks, with.FullWalks);
        Assert.Equal(without.Pending, with.Pending);
        Assert.Equal(listenerChangesThePage, with.Pending);
        // A cost of the reveal would show in every window of keystrokes. A buffer that grows now and then shows in a few, at other places in
        // either run when tests running beside this one have changed what the shared caches hold.
        long[] more = new long[with.Bytes.Length];
        for (int w = 0; w < more.Length; w++)
        {
            more[w] = with.Bytes[w] - without.Bytes[w];
        }

        Array.Sort(more);
        Assert.True(more[more.Length / 2] <= 0, "bytes more with the reveal in each window of 8 keystrokes, sorted: " + string.Join(' ', more));
    }

    private static (int Layouts, int FullWalks, bool Pending, long[] Bytes) Typed(string tag, bool listenerChangesThePage, bool reveal)
    {
        MutableDocument doc = MutableDocument.Parse("<!DOCTYPE html><body style=margin:0><" + tag + " id=f></" + tag + "><div id=d></div>");
        InteractivePage p = InteractivePage.Create(doc, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300 });
        p.DisableTypedCaretReveal = !reveal;
        Node field = p.Page.Document.GetElementById("f");
        p.Focus(field);
        if (listenerChangesThePage)
        {
            MutableNode other = Child(doc.Root, "d");
            int n = 0;
            p.Events.AddEventListener(EventTarget.Of(p.NodeOf(Child(doc.Root, "f"))), "input", _ => other.SetAttribute("style", (++n & 1) == 0 ? "height:1px" : "height:2px"));
        }

        // Long enough for buffers that grow with the page to reach their size.
        for (int i = 0; i < 200; i++)
        {
            p.InsertText("a");
        }

        int layouts = p.Generation, walks = p.HitTesterFullWalks;
        long[] bytes = new long[15];
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int w = 0; w < bytes.Length; w++)
        {
            for (int i = 0; i < 8; i++)
            {
                p.InsertText("a");
            }

            long now = GC.GetAllocatedBytesForCurrentThread();
            bytes[w] = now - before;
            before = now;
        }

        return (p.Generation - layouts, p.HitTesterFullWalks - walks, p.HasPendingChanges, bytes);
    }

    private static MutableNode Child(MutableNode n, string id)
    {
        if (n.Kind == NodeKind.Element && n.GetAttribute("id") == id)
        {
            return n;
        }

        for (MutableNode c = n.FirstChild; !c.IsNull; c = c.NextSibling)
        {
            if (Child(c, id) is { IsNull: false } found)
            {
                return found;
            }
        }

        return default;
    }
}

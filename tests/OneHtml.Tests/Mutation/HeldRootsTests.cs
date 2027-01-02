using System.Collections.Generic;
using RecursiveAI.OneHtml.Events;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Mutation;

public sealed class HeldRootsTests
{
    private static MutableDocument Page() => MutableDocument.Parse("<body><div id=a><p id=b><span id=c>x</span></p></div><div id=d></div>");

    private static HashSet<MutableNode> Held(MutableDocument document)
    {
        var roots = new HashSet<MutableNode>();
        document.CollectHeldRoots(roots);
        return roots;
    }

    [Fact]
    public void A_dispatch_holds_the_tree_its_path_ended_up_in()
    {
        MutableDocument d = Page();
        MutableNode a = d.GetElementById("a"), c = d.GetElementById("c"), other = d.GetElementById("d");
        Assert.Empty(Held(d));
        HashSet<MutableNode>? during = null;
        c.AddEventListener("x", _ =>
        {
            other.Remove();
            a.Remove();
            during = Held(d);
        });
        c.DispatchEvent(new DomEvent("x", bubbles: true));

        // The path went from the span up to the document, through the removed div.
        Assert.Contains(a, during!);
        Assert.DoesNotContain(other, during!);
        Assert.Empty(Held(d));
    }

    [Fact]
    public void Records_hold_their_nodes_until_the_callback_has_returned()
    {
        MutableDocument d = Page();
        MutableNode a = d.GetElementById("a"), b = d.GetElementById("b");
        HashSet<MutableNode>? during = null;
        var observer = new MutationObserver((_, _) => during = Held(d));
        observer.Observe(a.Parent, new MutationObserverInit { ChildList = true });
        a.Remove();
        Assert.Contains(a, Held(d));
        d.NotifyMutationObservers();
        Assert.Contains(a, during!);
        Assert.Empty(Held(d));

        observer.Observe(a, new MutationObserverInit { ChildList = true });
        b.Remove();
        Assert.Contains(b, Held(d));
        observer.TakeRecords();
        Assert.Empty(Held(d));
    }

    [Fact]
    public void A_live_range_holds_the_tree_it_is_in()
    {
        MutableDocument d = Page();
        MutableNode a = d.GetElementById("a"), c = d.GetElementById("c");
        a.Remove();
        Assert.Empty(Held(d));
        d.LiveRanges.Register(new BoundaryPoint(c, 0), new BoundaryPoint(c, 1));
        Assert.Contains(a, Held(d));
    }
}

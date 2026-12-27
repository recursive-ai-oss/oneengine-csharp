using System.Collections.Generic;
using System.Linq;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Events;
using RecursiveAI.OneHtml.Mutation;
using RecursiveAI.OneHtml.Selectors;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Events;

/// <summary>Sequential focus navigation with popover invokers a host keeps (HTML 6.6.2, 6.12).</summary>
public class PopoverInvokerTests
{
    private const string Page =
        "<div id=src tabindex=0>s</div><button id=after>a</button><div popover id=p><button id=in>i</button></div>"
        + "<button id=b popovertarget=q>b</button><button id=c>c</button><div popover id=q><button id=in2 popovertarget=p>j</button></div>";

    private static MutableNode In(MutableDocument d, string id) => EV.In(d, id);

    private static string Live(MutableDocument d)
    {
        var order = new List<MutableNode>();
        Focus.SequentialOrder(d.Root, order);
        return string.Join(' ', order.Select(n => n.GetAttribute("id")));
    }

    private static string Snapshot(MutableDocument d)
    {
        var order = new List<Node>();
        ShadowDom.SequentialFocusOrder(d.Snapshot().Document.Root, order);
        return string.Join(' ', order.Select(n => n.GetAttribute("id")));
    }

    [Fact]
    public void KeptInvokersPlaceShowingPopoversInLiveAndSnapshotOrder()
    {
        var d = MutableDocument.Parse(Page);
        MutableNode p = In(d, "p");
        d.SetPopoverInvoker(p, In(d, "src"));
        Assert.Equal("src after b c", Live(d).Replace(" in2", "").Replace(" in", ""));
        d.SetFormState(p, FormStateKind.PopoverOpen, true);

        Assert.StartsWith("src in after", Live(d));
        Assert.StartsWith("src in after", Snapshot(d));

        // A change makes a new snapshot, which follows too.
        In(d, "after").SetAttribute("title", "x");
        d.Commit();
        Assert.StartsWith("src in after", Snapshot(d));

        // A popover shown with no source stays in tree order, whatever popovertarget says.
        d.SetFormState(In(d, "q"), FormStateKind.PopoverOpen, true);
        d.SetPopoverInvoker(In(d, "q"), default);
        Assert.EndsWith("b c in2", Live(d));
    }

    [Fact]
    public void InvokersThatLeadBackToTheirPopoverAreLeftOut()
    {
        var d = MutableDocument.Parse(Page);
        MutableNode p = In(d, "p");
        MutableNode q = In(d, "q");
        d.SetFormState(p, FormStateKind.PopoverOpen, true);
        d.SetFormState(q, FormStateKind.PopoverOpen, true);
        d.SetPopoverInvoker(p, In(d, "in2"));
        d.SetPopoverInvoker(q, In(d, "in"));

        // One of the two is left where it is; the other then has a place.
        Assert.Equal("src after in in2 b c", Live(d));
        Assert.False(Focus.NextSequential(d.Root, In(d, "in2"), forward: false).IsNull);
    }

    [Fact]
    public void AnInvokerIsTakenBetweenACommitAndTheNextSnapshot()
    {
        var d = MutableDocument.Parse(Page);
        MutableNode p = In(d, "p");
        d.SetFormState(p, FormStateKind.PopoverOpen, true);
        In(d, "after").SetAttribute("title", "x");
        d.Commit();

        d.SetPopoverInvoker(p, In(d, "src"));

        Assert.StartsWith("src in after", Live(d));
        Assert.StartsWith("src in after", Snapshot(d));
    }
}

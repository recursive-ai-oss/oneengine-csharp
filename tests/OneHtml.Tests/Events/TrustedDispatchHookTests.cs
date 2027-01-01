using System.Collections.Generic;
using RecursiveAI.OneHtml.Events;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Events;

public class TrustedDispatchHookTests
{
    private sealed class Hooks : EventHostHooks
    {
        public readonly List<string> Seen = [];

        public override void TrustedDispatchStarting(EventTargetRef target, DomEvent e) => Seen.Add(e.Type);
    }

    // DOM 2.9: a related target that retargets to the target keeps the path inside the shadow tree, or empties it.
    [Fact]
    public void TheDocumentsHooksHearOfATrustedEventWhereverItsPathEnds()
    {
        MutableDocument document = MutableDocument.Parse("<!DOCTYPE html><div id=host></div>");
        var hooks = new Hooks();
        document.EventHooks = hooks;
        MutableNode host = document.GetElementById("host");
        MutableNode root = host.AttachShadow(new ShadowRootInit(ShadowRootMode.Closed));
        root.SetInnerHtml("<b></b><i></i>");
        MutableNode b = root.FirstChild, i = b.NextSibling;

        // Inside the tree, and between the tree and its host; dispatched with other hooks, which are not asked.
        EventDispatcher.Dispatch(b, new MouseEvent("mouseover", bubbles: true, composed: true) { RelatedTarget = i, IsTrusted = true }, new EventHostHooks());
        EventDispatcher.Dispatch(host, new MouseEvent("mouseout", bubbles: true, composed: true) { RelatedTarget = b, IsTrusted = true });
        EventDispatcher.Dispatch(b, new DomEvent("untrusted"));

        Assert.Equal(["mouseover", "mouseout"], hooks.Seen);
    }
}

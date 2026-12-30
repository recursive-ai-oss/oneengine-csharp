using System.Collections.Generic;
using RecursiveAI.OneHtml.Events;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Events;

/// <summary>Adopting and moving nodes of a path while their event is being dispatched (DOM 2.9, 4.5).</summary>
public class AdoptionDispatchTests
{
    [Fact]
    public void TheDispatchGoesOnWithTheAdoptedNodes()
    {
        MutableDocument from = EV.Doc("<div id=p><div id=t></div></div>"), to = EV.Doc("<div></div>");
        MutableNode target = EV.In(from, "t"), parent = EV.In(from, "p"), moved = default;
        var log = new List<string>();
        target.AddEventListener("x", _ => moved = to.AdoptNode(parent).FirstChild);
        target.AddEventListener("x", e =>
        {
            Assert.True(e.CurrentTarget.Node == moved);
            Assert.True(e.Target.Node == moved);
            Assert.Equal(2, System.Array.FindAll(e.ComposedPath(), n => n.IsNode && n.Node.Document == to).Length);
            e.CurrentTarget.Node.AddEventListener("y", _ => { });
            log.Add("second");
        });
        parent.AddEventListener("x", e => log.Add(e.CurrentTarget.Node.Document == to ? "parent" : "stale"));

        EventDispatcher.Dispatch(target, new DomEvent("x", bubbles: true));

        Assert.Equal(["second", "parent"], log);
    }

    [Fact]
    public void AClickStillActivatesAnElementAdoptedByItsListener()
    {
        MutableDocument from = EV.Doc("<input type=checkbox id=c>"), to = EV.Doc("<div></div>");
        MutableNode box = EV.In(from, "c"), moved = default;
        box.AddEventListener("click", _ => moved = to.AdoptNode(box));

        EventDispatcher.Dispatch(box, new MouseEvent("click", bubbles: true));

        Assert.True(moved.Checked);
    }

    [Fact]
    public void WhetherAListenerIsInAShadowTreeIsSettledWithThePath()
    {
        MutableDocument d = EV.Doc("<div id=host></div>");
        MutableNode host = EV.In(d, "host");
        MutableNode root = host.AttachShadow(new ShadowRootInit(ShadowRootMode.Open));
        MutableNode child = d.CreateElement("b"), inner = d.CreateElement("i");
        child.AppendChild(inner);
        root.AppendChild(child);
        var log = new List<bool>();
        inner.AddEventListener("x", _ => host.AppendChild(child));
        child.AddEventListener("x", e => log.Add(e.CurrentTargetInShadowTree));
        host.AddEventListener("x", e => log.Add(e.CurrentTargetInShadowTree));
        var x = new DomEvent("x", bubbles: true, composed: true);

        EventDispatcher.Dispatch(inner, x);

        Assert.Equal([true, false], log);
        Assert.False(x.CurrentTargetInShadowTree);
    }

    [Fact]
    public void ASlotAttributeInANamespaceAssignsNoSlot()
    {
        MutableDocument d = EV.Doc("<div id=host></div>");
        MutableNode host = EV.In(d, "host");
        MutableNode slot = d.CreateElement("slot"), child = d.CreateElement("span");
        slot.SetAttribute("name", "target");
        host.AttachShadow(new ShadowRootInit(ShadowRootMode.Open)).AppendChild(slot);
        child.SetAttributeNS("https://example.com/attributes", "slot", "target");
        host.AppendChild(child);

        Assert.True(child.AssignedSlot.IsNull);
        Assert.Empty(slot.GetAssignedNodes());
    }
}

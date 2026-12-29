using OneRender.Image;
using OneRender.Interaction;
using OneRender.TestSupport;
using OneRender.Text;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Events;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

// Pointer Events 3, capture: where the events go when the capture target differs or leaves.
public class PointerCaptureWptTests
{
    private sealed class Host(InteractivePage inner) : IFrameHost
    {
        public bool TryGetFrame(Node element, double width, double height, out InteractivePage page)
        {
            page = inner;
            return true;
        }
    }

    private static InteractivePage Make(string body) =>
        InteractivePage.Create(MutableDocument.Parse("<!DOCTYPE html><body style=margin:0>" + body), new HtmlPageOptions(FontProviders.CreateDefault()));

    private static void On(InteractivePage p, MutableNode n, string label, List<string> log, params string[] types)
    {
        foreach (string type in types)
        {
            p.Events.AddEventListener(EventTarget.Of(p.NodeOf(n)), type, e => log.Add(e.Type + "@" + label));
        }
    }

    [Fact]
    public void TheClickOfACapturedPointerGoesToTheCaptureTarget()
    {
        InteractivePage p = Make("<div id=a style=height:50px></div><div id=b style=height:50px></div>");
        MutableDocument doc = p.MutableDocument!;
        MutableNode a = doc.GetElementById("a"), b = doc.GetElementById("b");
        var log = new List<string>();
        On(p, a, "a", log, "pointerup", "mouseup", "click");
        On(p, b, "b", log, "pointerup", "mouseup", "click");
        p.Events.AddEventListener(EventTarget.Of(p.NodeOf(a)), "pointerdown", e => p.SetPointerCapture(1, p.NodeOf(b)));
        p.HandlePointer(Ix.Down(10, 10));
        p.HandlePointer(Ix.Up(10, 10));
        Assert.Equal(["pointerup@b", "mouseup@b", "click@b"], log);
    }

    // A listener that removes the slot leaves the target in the document but not on screen: the mouse event goes to the slot's parent.
    [Fact]
    public void AMouseEventAfterItsSlotIsRemovedGoesToTheSlotsParent()
    {
        InteractivePage p = Make("<div id=host><div id=child style=height:100px></div></div>");
        MutableDocument doc = p.MutableDocument!;
        MutableNode root = doc.GetElementById("host").AttachShadow(new ShadowRootInit(ShadowRootMode.Open));
        root.SetInnerHtml("<div id=wrap><slot></slot></div>");
        MutableNode child = doc.GetElementById("child"), wrap = root.FirstChild, slot = wrap.FirstChild;
        var log = new List<string>();
        On(p, wrap, "wrap", log, "mousedown");
        p.Events.AddEventListener(EventTarget.Of(p.NodeOf(child)), "pointerdown", _ => slot.Remove());
        p.HandlePointer(Ix.Down(10, 10));
        Assert.Equal(["mousedown@wrap"], log);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ARemovedCaptureTargetsLossGoesToTheDocument(bool shadow)
    {
        InteractivePage p = Make("<div id=host></div><button id=b>go</button>");
        MutableDocument doc = p.MutableDocument!;
        MutableNode host = doc.GetElementById("host");
        MutableNode target = doc.CreateElement("div");
        target.SetAttribute("style", "height:50px");
        if (shadow)
        {
            host.AttachShadow(new ShadowRootInit(ShadowRootMode.Open)).AppendChild(target);
        }
        else
        {
            host.AppendChild(target);
        }

        p.Flush();
        var log = new List<string>();
        On(p, target, "target", log, "lostpointercapture");
        p.Events.AddEventListener(p.DocumentTarget, "lostpointercapture", e => log.Add("lost@document"));
        p.Events.AddEventListener(EventTarget.Of(p.NodeOf(target)), "gotpointercapture", e => host.Remove());
        p.Events.AddEventListener(EventTarget.Of(p.NodeOf(doc.GetElementById("b"))), "pointerdown", e => p.SetPointerCapture(1, p.NodeOf(target)));
        double y = p.GetBoundingClientRect(doc.GetElementById("b")).Y + 5;
        p.HandlePointer(Ix.Down(10, y));
        p.HandlePointer(Ix.Up(10, y));
        Assert.Equal(["lost@document"], log);
    }

    [Fact]
    public void APendingCaptureTargetRemovedByTheLossNeverGetsThePointer()
    {
        InteractivePage p = Make("<div id=a style=height:50px></div><div id=b style=height:50px></div>");
        MutableDocument doc = p.MutableDocument!;
        MutableNode a = doc.GetElementById("a"), b = doc.GetElementById("b");
        var log = new List<string>();
        On(p, a, "a", log, "gotpointercapture", "lostpointercapture");
        On(p, b, "b", log, "gotpointercapture");
        p.Events.AddEventListener(EventTarget.Of(p.NodeOf(a)), "pointerdown", e => p.SetPointerCapture(1, p.NodeOf(a)));
        p.Events.AddEventListener(EventTarget.Of(p.NodeOf(a)), "lostpointercapture", e => b.Remove());
        p.HandlePointer(Ix.Down(10, 10));
        p.Events.AddEventListener(EventTarget.Of(p.NodeOf(a)), "pointermove", e => p.SetPointerCapture(1, p.NodeOf(b)));
        p.HandlePointer(Ix.Move(12, 10) with { Buttons = MouseButtons.Primary });
        p.HandlePointer(Ix.Move(14, 10) with { Buttons = MouseButtons.Primary });
        Assert.Equal(["gotpointercapture@a", "lostpointercapture@a"], log);
    }

    // Pointer Events 3 §4.2.2: an element removed under the pointer and put back where it was is entered again.
    [Fact]
    public void AnElementPutBackUnderThePointerIsEnteredAgain()
    {
        InteractivePage p = Make("<div id=a><div id=b style=height:50px></div></div>");
        MutableDocument doc = p.MutableDocument!;
        MutableNode a = doc.GetElementById("a"), b = doc.GetElementById("b");
        var log = new List<string>();
        p.HandlePointer(Ix.Move(10, 10));
        On(p, b, "b", log, "pointerover");
        a.AppendChild(b);
        p.HandlePointer(Ix.Move(12, 10));
        Assert.Equal(["pointerover@b"], log);
    }

    // A change that lays the page out again between the release and the next event moves no boundary ahead of lostpointercapture.
    [Fact]
    public void ALostCaptureComesBeforeTheBoundaryEvents()
    {
        InteractivePage p = Make("<div id=a style=height:50px></div><div id=b style=height:50px></div>");
        MutableDocument doc = p.MutableDocument!;
        MutableNode a = doc.GetElementById("a"), b = doc.GetElementById("b");
        var log = new List<string>();
        On(p, b, "b", log, "lostpointercapture", "pointerout", "pointerleave");
        p.Events.AddEventListener(EventTarget.Of(p.NodeOf(a)), "pointerdown", e => p.SetPointerCapture(1, p.NodeOf(b)));
        p.Events.AddEventListener(EventTarget.Of(p.NodeOf(b)), "gotpointercapture", e =>
        {
            p.ReleasePointerCapture(1, p.NodeOf(b));
            a.SetAttribute("style", "height:60px");
        });
        p.HandlePointer(Ix.Down(10, 10));
        p.HandlePointer(Ix.Move(12, 10) with { Buttons = MouseButtons.Primary });
        p.Flush();
        p.HandlePointer(Ix.Move(14, 10) with { Buttons = MouseButtons.Primary });
        Assert.Equal(["lostpointercapture@b", "pointerout@b", "pointerleave@b"], log);
    }

    [Theory]
    [InlineData(10, 250)]
    [InlineData(10, 50)]
    public void APressThatBeganInAFrameIsReleasedThere(double x, double y)
    {
        InteractivePage inner = InteractivePage.Create("<!DOCTYPE html><body>x", new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 200, ViewportHeight = 100 });
        InteractivePage outer = InteractivePage.Create("<!DOCTYPE html><body style=margin:0><iframe style='display:block;border:0;width:200px;height:100px'></iframe>",
            new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 300, ViewportHeight = 300, FrameHost = new Host(inner) });
        var log = new List<string>();
        foreach (string type in new[] { "pointerup", "mouseup" })
        {
            inner.Events.AddEventListener(EventTarget.Window, type, e => log.Add(e.Type + "@inner"));
            outer.Events.AddEventListener(EventTarget.Window, type, e => log.Add(e.Type + "@outer"));
        }

        outer.HandlePointer(Ix.Down(10, 20));
        outer.HandlePointer(Ix.Move(x, y, b: MouseButtons.Primary));
        outer.HandlePointer(Ix.Up(x, y));
        Assert.Equal(["pointerup@inner", "mouseup@inner"], log);
    }
}

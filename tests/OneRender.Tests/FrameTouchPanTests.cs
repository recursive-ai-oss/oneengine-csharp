using OneRender.Image;
using OneRender.Interaction;
using OneRender.TestSupport;
using OneRender.Text;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Events;
using Xunit;

namespace OneRender.Tests;

public class FrameTouchPanTests
{
    private sealed class Host(InteractivePage inner) : IFrameHost
    {
        public bool TryGetFrame(Node element, double width, double height, out InteractivePage page)
        {
            page = inner;
            return true;
        }
    }

    // As Chrome: the outer page's touch-action does not reach into the frame; the frame's page's own does.
    [Theory]
    [InlineData("auto", "auto", 20, true, false)]
    [InlineData("none", "auto", 20, true, false)]
    [InlineData("auto", "none", 20, false, false)]
    [InlineData("auto", "auto", 2000, false, true)]
    public void ADragOverAFrameScrollsWhatCanScroll(string outerAction, string innerAction, int innerHeight, bool outerScrolls, bool innerScrolls)
    {
        InteractivePage inner = InteractivePage.Create($"<!DOCTYPE html><style>html{{touch-action:{innerAction}}}</style><body style=margin:0><div style='height:{innerHeight}px'>x</div>", new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 200, ViewportHeight = 100 });
        var log = new List<string>();
        inner.Events.AddEventListener(EventTarget.Window, "pointercancel", e => log.Add(e.Type));
        InteractivePage outer = InteractivePage.Create($"<!DOCTYPE html><body style='margin:0;touch-action:{outerAction}'><iframe style='display:block;border:0;width:200px;height:100px'></iframe><div style='height:2000px'></div>",
            new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 300, ViewportHeight = 200, FrameHost = new Host(inner) });

        foreach ((PointerAction action, double y) in new[] { (PointerAction.Down, 80.0), (PointerAction.Move, 50.0), (PointerAction.Move, 20.0), (PointerAction.Up, 20.0) })
        {
            outer.HandlePointer(new PointerInput { Action = action, X = 50, Y = y, Button = 0, Buttons = action == PointerAction.Up ? MouseButtons.None : MouseButtons.Primary, PointerId = 1, PointerType = "touch", Time = 0 });
        }

        Assert.Equal(outerScrolls, outer.Scroll.ViewportY > 0);
        Assert.Equal(innerScrolls, inner.Scroll.ViewportY > 0);
        Assert.Equal(outerScrolls || innerScrolls, log.Count > 0);
    }

    // A touchmove the frame's page cancels keeps that movement from the page around it too, and no more than that.
    [Fact]
    public void ACanceledTouchMoveInAFrameKeepsOnlyItsOwnMovementFromThePageAroundIt()
    {
        InteractivePage inner = InteractivePage.Create("<!DOCTYPE html><body style=margin:0><div style='height:20px'>x</div>", new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 200, ViewportHeight = 100 });
        int moves = 0;
        inner.Events.AddEventListener(EventTarget.Window, "touchmove", e =>
        {
            if (++moves == 1)
            {
                e.PreventDefault();
            }
        }, new EventListenerOptions { NonPassive = true });
        InteractivePage outer = InteractivePage.Create("<!DOCTYPE html><body style=margin:0><iframe style='display:block;border:0;width:200px;height:100px'></iframe><div style='height:2000px'></div>",
            new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 300, ViewportHeight = 200, FrameHost = new Host(inner) });
        void Finger(PointerAction action, double y) =>
            outer.HandlePointer(new PointerInput { Action = action, X = 50, Y = y, Button = 0, Buttons = action == PointerAction.Up ? MouseButtons.None : MouseButtons.Primary, PointerId = 1, PointerType = "touch" });

        Finger(PointerAction.Down, 90);
        Finger(PointerAction.Move, 60);
        Assert.Equal(0, outer.Scroll.ViewportY);
        Finger(PointerAction.Move, 40);
        Assert.Equal(20, outer.Scroll.ViewportY);
    }
}

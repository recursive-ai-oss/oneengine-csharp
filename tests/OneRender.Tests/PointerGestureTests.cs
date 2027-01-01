using OneRender.Image;
using OneRender.Interaction;
using OneRender.TestSupport;
using OneRender.Text;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

public class PointerGestureTests
{
    private static InteractivePage Page(string body) => Page(body, out _);

    private static InteractivePage Page(string body, out MutableDocument doc)
    {
        doc = MutableDocument.Parse("<!DOCTYPE html><body style=margin:0>" + body);
        return InteractivePage.Create(doc, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300 });
    }

    private static MutableNode Find(MutableNode n, string id)
    {
        if (n.Kind == NodeKind.Element && n.GetAttribute("id") == id)
        {
            return n;
        }

        for (MutableNode c = n.FirstChild; !c.IsNull; c = c.NextSibling)
        {
            MutableNode found = Find(c, id);
            if (!found.IsNull)
            {
                return found;
            }
        }

        return default;
    }

    private static List<string> Log(InteractivePage page, params string[] types)
    {
        var log = new List<string>();
        foreach (string type in types)
        {
            page.Events.AddEventListener(EventTarget.Window, type, e => log.Add(e.Type + "@" + Id(page.MutableNodeOf(e.Target.Node))), new EventListenerOptions { Capture = true });
        }

        return log;
    }

    private static string Id(MutableNode n) => n.IsNull || n.Kind != NodeKind.Element ? "" : n.GetAttribute("id") ?? n.LocalName;

    private static void Touch(InteractivePage page, PointerAction action, double x, double y, int id = 2, bool secondary = false) =>
        page.HandlePointer(new PointerInput { Action = action, X = x, Y = y, Button = 0, Buttons = action is PointerAction.Up ? MouseButtons.None : MouseButtons.Primary, PointerId = id, PointerType = "touch", NotPrimary = secondary });

    private static void Mouse(InteractivePage page, PointerAction action, double x, double y, int button = 0, MouseButtons buttons = MouseButtons.None, double time = 0) =>
        page.HandlePointer(new PointerInput { Action = action, X = x, Y = y, Button = button, Buttons = buttons, Time = time });

    [Fact]
    public void ATouchDragIsTakenOverWhereNothingCanScrollAndItsTouchEventsGoOn()
    {
        InteractivePage page = Page("<div id=t style='width:200px;height:200px'></div>");
        List<string> log = Log(page, "pointerdown", "pointerup", "pointercancel", "touchmove", "touchend", "touchcancel", "click");
        Touch(page, PointerAction.Down, 50, 50);
        Touch(page, PointerAction.Move, 80, 50);
        Touch(page, PointerAction.Move, 100, 50);
        Touch(page, PointerAction.Up, 100, 50);
        Assert.Equal(["pointerdown@t", "touchmove@t", "pointercancel@t", "touchmove@t", "touchend@t"], log);
    }

    [Theory]
    [InlineData("pinch-zoom", "pointercancel")]
    [InlineData("pan-x pan-y", "pointerup")]
    public void TwoFingersArePinchOnlyWherePinchZoomIsAllowed(string action, string ending)
    {
        InteractivePage page = Page($"<div id=t style='width:200px;height:200px;touch-action:{action}'></div>");
        List<string> log = Log(page, "pointercancel", "pointerup");
        Touch(page, PointerAction.Down, 50, 50);
        Touch(page, PointerAction.Down, 60, 50, id: 3, secondary: true);
        Touch(page, PointerAction.Move, 50, 70);
        Touch(page, PointerAction.Move, 60, 70, id: 3, secondary: true);
        Touch(page, PointerAction.Up, 50, 70);
        Touch(page, PointerAction.Up, 60, 70, id: 3, secondary: true);
        Assert.Equal([ending + "@t", ending + "@t"], log);
    }

    [Fact]
    public void ChordedButtonsArePointerMoves()
    {
        InteractivePage page = Page("<div id=t style='width:200px;height:200px'></div>");
        var log = new List<string>();
        foreach (string type in new[] { "pointerdown", "pointermove", "pointerup" })
        {
            page.Events.AddEventListener(EventTarget.Window, type, e => log.Add($"{e.Type} {((PointerEvent)e).Button} {(int)((PointerEvent)e).Buttons}"));
        }

        Mouse(page, PointerAction.Down, 50, 50, 0, MouseButtons.Primary);
        Mouse(page, PointerAction.Down, 50, 50, 1, MouseButtons.Primary | MouseButtons.Auxiliary);
        Mouse(page, PointerAction.Up, 50, 50, 1, MouseButtons.Primary);
        Mouse(page, PointerAction.Up, 50, 50, 0);
        Assert.Equal(["pointerdown 0 1", "pointermove 1 5", "pointermove 1 1", "pointerup 0 0"], log);
    }

    [Fact]
    public void AnAreaOfAnImageMapIsUnderThePointerWithTheMapsAncestors()
    {
        InteractivePage page = Page("<div id=c><map id=m name=m><area id=a shape=rect coords=0,0,100,100 href=#></map><img usemap=#m width=100 height=100></div><div id=out style='height:50px'></div>");
        var log = Log(page, "pointerover", "pointerenter", "pointerout", "pointerleave", "pointermove");
        Mouse(page, PointerAction.Move, 50, 125);
        log.Clear();
        Mouse(page, PointerAction.Move, 50, 50);
        Mouse(page, PointerAction.Move, 50, 125);
        Assert.Equal(["pointerout@out", "pointerleave@out", "pointerover@a", "pointerenter@c", "pointerenter@m", "pointerenter@a", "pointermove@a",
            "pointerout@a", "pointerleave@a", "pointerleave@m", "pointerleave@c", "pointerover@out", "pointerenter@out", "pointermove@out"], log);
    }

    [Fact]
    public void APressOnAnotherElementStartsANewClickCount()
    {
        InteractivePage page = Page("<div id=a style='position:absolute;width:100px;height:100px'></div><div id=b style='position:absolute;width:100px;height:100px'></div>", out MutableDocument doc);
        var counts = new List<int>();
        page.Events.AddEventListener(EventTarget.Window, "mousedown", e => counts.Add(((MouseEvent)e).Detail));
        Mouse(page, PointerAction.Down, 50, 50, 0, MouseButtons.Primary);
        Mouse(page, PointerAction.Up, 50, 50);
        Find(doc.Root, "b").Remove();
        Mouse(page, PointerAction.Down, 50, 50, 0, MouseButtons.Primary, time: 100);
        Mouse(page, PointerAction.Up, 50, 50, time: 100);
        Assert.Equal([1, 1], counts);
    }

    [Fact]
    public void AFieldTurnedIntoAButtonIsClickedByEnter()
    {
        InteractivePage page = Page("<input id=t>", out MutableDocument doc);
        List<string> log = Log(page, "click");
        Mouse(page, PointerAction.Down, 20, 10, 0, MouseButtons.Primary);
        Mouse(page, PointerAction.Up, 20, 10);
        log.Clear();
        Find(doc.Root, "t").SetAttribute("type", "button");
        page.HandleKey(new KeyInput { Down = true, Key = "Enter", Code = "Enter" });
        Assert.Equal(["click@t"], log);
    }

    [Fact]
    public void AVerticalSliderFollowsThePointerDownwards()
    {
        InteractivePage page = Page("<input id=t type=range style='writing-mode:vertical-lr;margin:0;width:20px;height:200px'>");
        var values = new List<string>();
        page.Events.AddEventListener(EventTarget.Window, "input", e => values.Add(page.GetRangeValue(e.Target.Node).ToString(System.Globalization.CultureInfo.InvariantCulture)));
        Mouse(page, PointerAction.Down, 10, 199, 0, MouseButtons.Primary);
        Mouse(page, PointerAction.Move, 10, 100, 0, MouseButtons.Primary);
        Mouse(page, PointerAction.Move, 60, 100, 0, MouseButtons.Primary);
        Assert.Equal(["100", "50"], values);
    }

    [Fact]
    public void ANumberFieldsSpinButtonsStepItAndChangeFollowsTheRelease()
    {
        InteractivePage page = Page("<input id=t type=number value=5 max=6 style='width:100px;height:30px;margin:0;border:0;padding:0'>");
        List<string> log = Log(page, "beforeinput", "input", "change", "click");
        Mouse(page, PointerAction.Down, 92, 7, 0, MouseButtons.Primary);
        Assert.Equal(["beforeinput@t", "input@t"], log);
        Mouse(page, PointerAction.Up, 92, 7);
        Assert.Equal(["beforeinput@t", "input@t", "change@t", "click@t"], log);
        log.Clear();
        Mouse(page, PointerAction.Down, 92, 7, 0, MouseButtons.Primary, time: 1000);
        Mouse(page, PointerAction.Up, 92, 7, time: 1000);
        Assert.Equal(["click@t"], log);
        log.Clear();
        Mouse(page, PointerAction.Down, 92, 22, 0, MouseButtons.Primary, time: 2000);
        Mouse(page, PointerAction.Up, 92, 22, time: 2000);
        Assert.Equal(["beforeinput@t", "input@t", "change@t", "click@t"], log);
    }

    [Fact]
    public void AnEventAScriptWrappedIsNotFilledAgain()
    {
        InteractivePage page = Page("<div id=a style='width:100px;height:100px'></div>", out MutableDocument doc);
        var kept = new List<RecursiveAI.OneHtml.Events.MouseEvent>();
        RecursiveAI.OneHtml.Events.NodeEvents.AddEventListener(Find(doc.Root, "a"), "pointermove", e =>
        {
            // As a scripting binding does with the wrapper it makes.
            e.HostData = kept;
            kept.Add((RecursiveAI.OneHtml.Events.MouseEvent)e);
        });
        Mouse(page, PointerAction.Move, 10, 10);
        Mouse(page, PointerAction.Move, 20, 20);
        Assert.Equal([10, 20], kept.ConvertAll(e => (int)e.ClientX));
    }
}

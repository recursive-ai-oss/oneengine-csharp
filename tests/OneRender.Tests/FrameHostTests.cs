using System.Collections.Generic;
using OneRender.Image;
using OneRender.Interaction;
using OneRender.Style;
using OneRender.Tree;
using OneRender.Painting;
using OneRender.TestSupport;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>Frames whose pages the host supplies (<see cref="IFrameHost"/>), and sequential focus and scroll chaining across any frame.</summary>
public class FrameHostTests
{
    private sealed class Host : IFrameHost
    {
        public readonly Dictionary<string, InteractivePage> Frames = [];
        public readonly List<(double W, double H)> Asked = [];

        public bool TryGetFrame(Node element, double width, double height, out InteractivePage page)
        {
            if (!Frames.TryGetValue(element.GetAttribute("id") ?? "", out page!))
            {
                return false;
            }

            Asked.Add((width, height));
            page.Resize(width, height);
            return true;
        }
    }

    private const string Frame = "<iframe id=f style='display:block;border:0;width:200px;height:50px'";

    private static HtmlPageOptions Options(IFrameHost? host) => new(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300, FrameHost = host, Scrollbars = Layout.ScrollbarMode.Hidden };

    private static InteractivePage Make(string body, IFrameHost? host = null) => InteractivePage.Create("<!DOCTYPE html><body style='margin:0'>" + body, Options(host));

    // The frame's document comes from the host, or from srcdoc as before.
    private static (InteractivePage Page, InteractivePage Inner) Pair(bool hosted, string outerBefore, string inner, string outerAfter = "")
    {
        var host = new Host();
        InteractivePage p;
        if (hosted)
        {
            host.Frames["f"] = Make(inner);
            p = Make(outerBefore + Frame + "></iframe>" + outerAfter, host);
        }
        else
        {
            p = Make(outerBefore + Frame + " srcdoc=\"<body style='margin:0'>" + inner + "\"></iframe>" + outerAfter);
        }

        Paint(p);
        Assert.True(p.TryGetFramePage(Id(p, "f"), out InteractivePage? frame));
        if (hosted)
        {
            Assert.Same(host.Frames["f"], frame);
        }

        return (p, frame!);
    }

    private static Node Id(InteractivePage p, string id) => p.Page.Document.GetElementById(id);

    // CSS Color Adjust 1 section 2.2: a frame is transparent, so the picture a view transition takes of its page is too. That holds also
    // where the picture was taken before the page around the frame was first painted.
    [Fact]
    public void AViewTransitionInAFrameNotPaintedYetKeepsItsPageTransparent()
    {
        var host = new Host();
        host.Frames["f"] = Make("<style>::view-transition{background:rgb(0,128,0)}"
            + "::view-transition-group(*),::view-transition-image-pair(*),::view-transition-old(*),::view-transition-new(*){animation-play-state:paused}</style>");
        InteractivePage p = Make(Frame + "></iframe>", host);
        Assert.True(p.TryGetFramePage(Id(p, "f"), out InteractivePage? frame));
        frame!.StartViewTransition();
        frame.Advance(16);
        frame.RunViewTransitionSteps();
        frame.ActiveViewTransition!.UpdateCallbackSettled(true);
        frame.Advance(32);
        frame.RunViewTransitionSteps();

        RgbaImage image = DisplayListRasterizer.Render(Paint(p), 400, 300, new RasterOptions());
        int at = ((25 * 400) + 100) * 4;
        Assert.Equal((0, 128, 0), (image.Pixels[at], image.Pixels[at + 1], image.Pixels[at + 2]));
    }

    // An object whose data the host runs as a document (typed SVG, say) shows that document, though its address also names a picture.
    [Fact]
    public void AnObjectWithAHostedDocumentShowsItNotThePicture()
    {
        var host = new Host();
        host.Frames["o"] = Make("<body style='margin:0;background:red'>");
        InteractivePage p = Make("<object id=o type=image/svg+xml data=a.svg style='display:block;width:200px;height:50px'></object>", host);
        Paint(p);
        Assert.True(p.TryGetFramePage(Id(p, "o"), out InteractivePage? frame));
        Assert.Same(host.Frames["o"], frame);
    }

    // CSS Color Adjust 1 section 2.2: a frame's document prefers the scheme its element uses, the root's when the element's is normal.
    [Theory]
    [InlineData("", "", false)]
    [InlineData("", "color-scheme:dark", true)]
    [InlineData("color-scheme:dark", "", true)]
    [InlineData("color-scheme:dark", "color-scheme:light", false)]
    [InlineData("color-scheme:dark", "display:none", true)]
    [InlineData("", "display:none;color-scheme:dark", true)]
    public void TheFramesSchemeIsTheElements(string root, string element, bool dark)
    {
        InteractivePage p = Make("<style>:root{" + root + "}</style><iframe id=f style='" + element + "'></iframe>");
        Assert.Equal(dark ? RecursiveAI.OneHtml.Css.PrefersColorScheme.Dark : RecursiveAI.OneHtml.Css.PrefersColorScheme.Light, p.GetFrameColorScheme(Id(p, "f")));
    }

    // A preference of the embedding page goes on to the frame where neither the element, the root nor a meta element names a scheme.
    [Theory]
    [InlineData("", "", "", true)]
    [InlineData("color-scheme:light", "", "", false)]
    [InlineData("", "color-scheme:light", "", false)]
    [InlineData("", "", "<meta name=color-scheme content=light>", false)]
    [InlineData("", "", "<meta name=color-scheme content='light dark'>", true)]
    public void ADarkPreferenceGoesOnToTheFrame(string root, string element, string meta, bool dark)
    {
        InteractivePage p = InteractivePage.Create("<!DOCTYPE html>" + meta + "<style>:root{" + root + "}</style><iframe id=f style='" + element + "'></iframe>",
            new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300, PrefersDarkColorScheme = true });
        Assert.Equal(dark ? RecursiveAI.OneHtml.Css.PrefersColorScheme.Dark : RecursiveAI.OneHtml.Css.PrefersColorScheme.Light, p.GetFrameColorScheme(Id(p, "f")));
    }

    // CSS Color Adjust 1 section 2.2: the canvas backplate goes by the used schemes, not by the preference handed on.
    [Fact]
    public void AHandedOnPreferenceDoesNotMakeTheFrameOpaque()
    {
        var options = new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 200, ViewportHeight = 100, PrefersDarkColorScheme = true, Scrollbars = Layout.ScrollbarMode.Hidden };
        using InteractivePage p = InteractivePage.Create("<!DOCTYPE html><body style='margin:0;background:rgb(0,128,0)'><iframe style='border:0' srcdoc='<p></p>'></iframe>", options);
        var list = new DisplayList();
        p.Page.Paint(list);
        byte[] pixels = DisplayListRasterizer.Render(list, 200, 100, new RasterOptions()).Pixels;
        Assert.Equal(new byte[] { 0, 128, 0 }, pixels.AsSpan(((50 * 200) + 50) * 4, 3).ToArray());
    }

    // HTML's meta color-scheme can change, and the frame that is shown follows.
    [Fact]
    public void AChangedMetaColorSchemeReachesTheFrame()
    {
        var document = RecursiveAI.OneHtml.Mutation.MutableDocument.Parse(
            "<!DOCTYPE html><meta id=m name=color-scheme><iframe id=f srcdoc=\"<div id=d style='color-scheme:light dark;color:light-dark(lime,green)'>x</div>\"></iframe>");
        using InteractivePage p = InteractivePage.Create(document, Options(null));
        string Color()
        {
            Paint(p);
            Assert.True(p.TryGetFramePage(Id(p, "f"), out InteractivePage? frame));
            return ComputedStyleSerializer.Get(frame!.Page.Styled.FindBySource(Id(frame, "d").Index), "color")!;
        }

        Assert.Equal("rgb(0, 255, 0)", Color());
        foreach ((string content, string color, bool dark) in new[] { ("dark", "rgb(0, 128, 0)", true), ("light", "rgb(0, 255, 0)", false) })
        {
            document.GetElementById("m")!.SetAttribute("content", content);
            Assert.Equal(dark ? RecursiveAI.OneHtml.Css.PrefersColorScheme.Dark : RecursiveAI.OneHtml.Css.PrefersColorScheme.Light, p.GetFrameColorScheme(Id(p, "f")));
            Assert.Equal(color, Color());
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheWindowLosesFocusToAFrameAndTakesItBack(bool hosted)
    {
        (InteractivePage p, _) = Pair(hosted, "<button id=a>a</button>", "<input type=checkbox id=c>", "<button id=b>b</button>");
        var log = new List<string>();
        foreach (string type in new[] { "focus", "blur" })
        {
            p.Events.AddEventListener(EventTarget.Window, type, _ => log.Add("window " + type), new EventListenerOptions());
            p.Events.AddEventListener(EventTarget.Of(Id(p, "a")), type, _ => log.Add("a " + type));
            p.Events.AddEventListener(EventTarget.Of(Id(p, "b")), type, _ => log.Add("b " + type));
        }

        p.Focus(Id(p, "a"));
        p.HandleKey(Ix.Key("Tab"));
        Assert.Equal(["a focus", "a blur", "window blur"], log);

        log.Clear();
        p.HandleKey(Ix.Key("Tab"));
        Assert.Equal(["window focus", "b focus"], log);

        log.Clear();
        p.HandleKey(Ix.Key("Tab", m: KeyModifiers.Shift));
        Assert.Equal(["b blur", "window blur"], log);

        log.Clear();
        p.Focus(Id(p, "a"));
        Assert.Equal(["window focus", "a focus"], log);

        // A press outside the frame: the window has its focus back after mousedown, before the button takes it.
        p.HandleKey(Ix.Key("Tab"));
        p.Events.AddEventListener(EventTarget.Window, "mousedown", _ => log.Add("mousedown"));
        log.Clear();
        var b = p.Layout.GetBoundingClientRect(Id(p, "b"));
        p.HandlePointer(Ix.Down(b.X + 2, b.Y + 2));
        Assert.Equal(["mousedown", "window focus", "b focus"], log);
    }

    private static DisplayList Paint(InteractivePage p, Painter? painter = null, RetainedDisplayList? list = null)
    {
        list ??= new RetainedDisplayList();
        p.Repaint(painter ?? new Painter(), list, new PaintOptions(400, 300));
        return list.Current;
    }

    private static List<RectF> Green(DisplayList list)
    {
        var found = new List<RectF>();
        for (int i = 0; i < list.Count; i++)
        {
            if (list[i].Kind == ItemKind.FillRect && list[i].Paint.Color is { G: > 0.9f, R: < 0.1f, B: < 0.1f })
            {
                found.Add(list[i].RootBounds);
            }
        }

        return found;
    }

    private static void Click(InteractivePage p, double x, double y)
    {
        p.HandlePointer(new PointerInput { Action = PointerAction.Down, X = x, Y = y, Button = 0, Buttons = MouseButtons.Primary, Time = 1 });
        p.HandlePointer(new PointerInput { Action = PointerAction.Up, X = x, Y = y, Button = 0, Time = 2 });
    }

    private static void Tab(InteractivePage p, bool back = false) =>
        p.HandleKey(new KeyInput { Down = true, Key = "Tab", Code = "Tab", Modifiers = back ? KeyModifiers.Shift : KeyModifiers.None, Time = 3 });

    // The id of the element that has focus, looking into the frame.
    private static string Focused(InteractivePage p, InteractivePage frame) =>
        !frame.FocusedElement.IsNull ? frame.FocusedElement.GetAttribute("id")! : p.FocusedElement.IsNull ? "" : p.FocusedElement.GetAttribute("id")!;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TabMovesIntoAFrameAndOutAgainBothWays(bool hosted)
    {
        (InteractivePage p, InteractivePage frame) = Pair(hosted, "<button id=a>a</button>", "<button id=b>b</button><button id=c>c</button>", "<button id=d>d</button>");
        foreach (string expected in new[] { "a", "b", "c", "d" })
        {
            Tab(p);
            Assert.Equal(expected, Focused(p, frame));
        }

        foreach (string expected in new[] { "c", "b", "a" })
        {
            Tab(p, back: true);
            Assert.Equal(expected, Focused(p, frame));
        }

        p.MoveFocus(true);
        Assert.Equal("b", Focused(p, frame));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TabPassesThroughAFrameWithNothingToFocusAndPastTheEndOfThePage(bool hosted)
    {
        (InteractivePage p, InteractivePage frame) = Pair(hosted, "<button id=a>a</button>", "<p>text");
        Tab(p);
        Tab(p); // the frame's document
        Assert.Equal("", Focused(p, frame));
        Tab(p); // out of the page
        Assert.Equal("", Focused(p, frame));
        Tab(p);
        Assert.Equal("a", Focused(p, frame));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AWheelAtTheEndOfAFrameScrollsThePageWithoutAWheelEventThere(bool hosted)
    {
        (InteractivePage p, InteractivePage frame) = Pair(hosted, "", "<div style='height:80px'></div>", "<div style='height:900px'></div>");
        int outer = 0;
        p.Events.AddEventListener(Interaction.EventTarget.Of(Id(p, "f")), "wheel", _ => outer++);
        var turn = new WheelInput { X = 10, Y = 25, DeltaY = 40, Time = 1 };
        p.HandleWheel(in turn);
        Assert.Equal(30, frame.Scroll.ViewportY);
        Assert.Equal(0, p.Scroll.ViewportY);
        InputOutcome o = p.HandleWheel(in turn);
        Assert.True((o & InputOutcome.Scrolled) != 0);
        Assert.Equal(40, p.Scroll.ViewportY);
        Assert.Equal(0, outer);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void APressAndTypedTextReachTheFrameAtItsOwnCoordinates(bool hosted)
    {
        (InteractivePage p, InteractivePage frame) = Pair(hosted, "<div style='height:20px'></div>", "<input id=i style='display:block;border:0;width:150px;height:30px'>");
        var seen = new List<double>();
        frame.Events.AddEventListener(Interaction.EventTarget.Of(Id(frame, "i")), "click", e => seen.Add(((MouseEvent)e).ClientY));
        Click(p, 10, 35);
        Assert.Equal([15.0], seen);
        p.HandleKey(new KeyInput { Down = true, Key = "h", Code = "KeyH", TextFollows = true, Time = 3 });
        p.InsertText("hi", 4);
        Assert.Equal("hi", frame.GetValue(Id(frame, "i")));
        Assert.True(p.TryElementFromPointInFrame(10, 35, out _, out Node hit));
        Assert.Equal("i", hit.GetAttribute("id"));
    }

    [Fact]
    public void TheHostsPageIsPaintedInTheContentBoxFollowsItsSizeAndIsLeftToTheHost()
    {
        var host = new Host();
        InteractivePage inner = host.Frames["f"] = Make("<style>@keyframes k{from{height:10px}to{height:20px}} div{background:#0f0;animation:k 1s linear forwards}</style><div></div>");
        InteractivePage p = Make("<div style='height:20px'></div><iframe id=f style='display:block;border:0;width:33.3%;height:50px'></iframe>"
            + "<iframe id=g srcdoc=\"<body style='margin:0'><div style='height:5px;background:#0f0'></div>\" style='display:block;border:0;width:40px;height:30px'></iframe>", host);
        List<RectF> green = Green(Paint(p));
        Assert.Equal(2, green.Count); // the declined frame still shows its srcdoc
        Assert.Equal(20, green[0].Y);
        Click(p, 10, 25);
        Assert.All(host.Asked, a => Assert.Equal(host.Asked[0], a)); // painting and input ask for the same size
        Assert.Equal(inner.Viewport.Width, host.Asked[0].W);
        Assert.False(p.IsAnimating); // the host runs its page's clock
        p.Advance(500);
        Assert.Equal(10, Green(Paint(p))[0].Height);
        p.ReloadFrames();
        Assert.True(p.TryGetFramePage(Id(p, "f"), out InteractivePage? same));
        Assert.Same(inner, same);

        p.Resize(600, 300);
        Assert.Equal(200, Green(Paint(p))[0].Width); // 33.3% of 600, snapped to whole pixels
        Assert.InRange(inner.Viewport.Width, 199, 200);
    }

    // A layout since the paint hands the fragment numbers to other fragments, ones without a box among them.
    [Fact]
    public void InvalidateFrameAfterALayoutThatWasNotPaintedDrawsTheFrame()
    {
        var host = new Host();
        host.Frames["f"] = Make("<body style='margin:0'><div style='height:10px;background:#0f0'></div>");
        MutableDocument md = MutableDocument.Parse("<body style='margin:0'><div id=top></div><iframe id=f style='display:block;border:0;width:200px;height:50px'></iframe>");
        InteractivePage p = InteractivePage.Create(md, Options(host));
        var painter = new Painter();
        var list = new RetainedDisplayList();
        Assert.Single(Green(Paint(p, painter, list)));

        p.MutableNodeOf(Id(p, "top")).SetInnerHtml("a");
        p.Flush();

        Assert.Equal(InputOutcome.Relaid, p.InvalidateFrame(Id(p, "f")));
        List<RectF> green = Green(Paint(p, painter, list));
        Assert.Equal(Green(Paint(p)), green);
    }

    [Fact]
    public void InvalidateFrameRepaintsWithoutLayoutAndARemovedFrameIsForgotten()
    {
        var host = new Host();
        MutableDocument md = MutableDocument.Parse("<body style='margin:0'><iframe id=f style='display:block;border:0;width:200px;height:50px'></iframe>");
        InteractivePage p = InteractivePage.Create(md, Options(host));
        var painter = new Painter();
        var list = new RetainedDisplayList();
        Assert.Empty(Green(Paint(p, painter, list)));

        InteractivePage inner = host.Frames["f"] = Make("<input id=i style='display:block;width:150px;height:30px;background:#0f0'>");
        HtmlPage page = p.Page;
        Node element = Id(p, "f");
        Assert.Equal(InputOutcome.Relaid, p.InvalidateFrame(element));
        Assert.Single(Green(Paint(p, painter, list)));
        Assert.Same(page, p.Page);

        Click(p, 10, 10);
        p.InsertText("a", 3);
        Assert.Equal("a", inner.GetValue(Id(inner, "i")));

        p.MutableNodeOf(element).Remove();
        p.Flush();
        p.InsertText("b", 4);
        p.HandleKey(new KeyInput { Down = true, Key = "x", Code = "KeyX", Time = 5 });
        Assert.Equal("a", inner.GetValue(Id(inner, "i")));
        Assert.Equal(InputOutcome.None, p.InvalidateFrame(element));
        Assert.Equal(InputOutcome.None, p.InvalidateFrame(default(Node)));
        Assert.Empty(Green(Paint(p, painter, list)));
    }

    [Fact]
    public void PagesThatShowEachOtherStopAtTheDepthBound()
    {
        var host = new Host();
        InteractivePage a = host.Frames["a"] = Make("<div style='height:5px;background:#0f0'></div><iframe id=b style='border:0;width:100px;height:40px'></iframe>", host);
        host.Frames["b"] = Make("<iframe id=a style='border:0;width:100px;height:40px'></iframe>", host);
        InteractivePage p = Make("<iframe id=a style='border:0;width:100px;height:40px'></iframe>", host);
        Assert.InRange(Green(Paint(p)).Count, 1, 10);
        Assert.NotSame(a, p);
    }
}

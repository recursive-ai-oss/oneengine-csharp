using OneRender.Image;
using OneRender.Interaction;
using OneRender.Painting;
using OneRender.TestSupport;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>SVG animation elements (SVG Animations 2 and the SMIL Animation timing model) on the page clock.</summary>
public class SvgAnimationTests
{
    private static InteractivePage Page(string svg)
    {
        InteractivePage p = Ix.Page("<svg id=s width=200 height=200>" + svg + "</svg>");
        p.Advance(0);
        return p;
    }

    private static string? Shown(InteractivePage p, string id, string attribute) => p.GetSvgAnimatedAttribute(Ix.Id(p, id), attribute);

    private static string? At(InteractivePage p, double seconds, string id = "r", string attribute = "width")
    {
        p.SetSvgCurrentTime(Ix.Id(p, "s"), seconds);
        return Shown(p, id, attribute);
    }

    private static InteractivePage Rect(string animations) => Page("<rect id=r width=10 height=10>" + animations + "</rect>");

    [Theory]
    [InlineData("<animate attributeName=width from=10 to=110 dur=10s />", 5, "60")]
    [InlineData("<animate attributeName=width from=10 to=110 dur=10s />", 12, null)]
    [InlineData("<animate attributeName=width from=10 to=110 dur=10s fill=freeze />", 12, "110")]
    [InlineData("<animate attributeName=width by=20 dur=2s />", 1, "20")]
    [InlineData("<animate attributeName=width from=0 by=20 dur=2s additive=sum />", 1, "20")]
    [InlineData("<animate attributeName=width to=30 dur=2s />", 1, "20")]
    [InlineData("<animate attributeName=width values='0;30;20' dur=2s repeatCount=3 accumulate=sum />", 3, "50")]
    [InlineData("<animate attributeName=width values='0;100' keyTimes='0;1' keySplines='0 0 1 1' calcMode=spline dur=4s />", 1, "25")]
    [InlineData("<animate attributeName=width values='0;10;100' calcMode=paced dur=10s />", 5, "50")]
    [InlineData("<animate attributeName=width values='1;2;3' calcMode=discrete dur=3s />", 1.5, "2")]
    [InlineData("<animate attributeName=width from=10 to=20 keyTimes='0;0.5' dur=2s />", 1, null)]
    [InlineData("<animate attributeName=width from=10 to=bogus dur=2s />", 1, null)]
    [InlineData("<set attributeName=width to=44 begin=1s dur=1s />", 1.5, "44")]
    [InlineData("<set attributeName=width to=44 begin=1s dur=1s />", 2, null)]
    [InlineData("<animate attributeName=width from=0 to=10 begin=-5s dur=10s />", 0, "5")]
    [InlineData("<animate attributeName=width from=0 to=10 dur=2s repeatDur=5s fill=freeze />", 9, "5")]
    public void AValueFollowsTheDocumentTime(string animation, double time, string? expected) => Assert.Equal(expected, At(Rect(animation), time));

    [Theory]
    [InlineData("<animate attributeName=width by='calc(4% + 8px)' dur=4s />", 2, "18")]
    [InlineData("<animate attributeName=width from=100 to=200px dur=4s />", 1, "125")]
    [InlineData("<animate attributeName=width from=100 to=200px dur=4s />", 3, "175px")]
    public void SumsAndUnitsOfLengths(string animation, double time, string expected) => Assert.Equal(expected, At(Rect(animation), time));

    [Theory]
    [InlineData(1, "M 12.5 12.5 l 30 0 Z")]
    [InlineData(5, "M20,20 l60,0 z")]
    public void PathCommandsAreMixedInTheFormOfTheOneApproached(double time, string expected)
    {
        InteractivePage p = Page("<path id=r d='M 0 0'><animate attributeName=d from='M 10 10 L 30 10 Z' to='M20,20 l60,0 z' dur=4s fill=freeze /></path>");
        Assert.Equal(expected, At(p, time, attribute: "d"));
    }

    [Theory]
    [InlineData("<set xlink:href=#r systemLanguage=x-xl attributeName=width to=20 />", null)]
    [InlineData("<set xlink:href=#r systemLanguage='x-xl, en' attributeName=width to=20 />", "20")]
    [InlineData("<set xlink:href=#r requiredExtensions=x attributeName=width to=20 />", null)]
    [InlineData("<switch><set systemLanguage=x-xl attributeName=width to=20 xlink:href=#r /><set attributeName=width to=30 xlink:href=#r /></switch>", "30")]
    [InlineData("<switch><g><set attributeName=width to=20 xlink:href=#r /></g><g><set attributeName=width to=30 xlink:href=#r /></g></switch>", "20")]
    public void ConditionalProcessingDecidesWhichAnimationsRun(string animation, string? expected) =>
        Assert.Equal(expected, At(Page("<rect id=r width=10 height=10 />" + animation), 1));

    [Fact]
    public void AnElementThatJoinsARunningTimelineIsNotToldOfEarlierRepeats()
    {
        MutableDocument md = MutableDocument.Parse(Ix.Head + "<svg id=s><rect id=r width=10 height=10><set attributeName=height to=5 begin=100s /></rect></svg></body></html>");
        InteractivePage p = InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()));
        p.Advance(3500);
        MutableNode added = md.CreateElementNS("http://www.w3.org/2000/svg", "animate");
        added.SetAttribute("attributeName", "width");
        added.SetAttribute("to", "20");
        added.SetAttribute("dur", "2s");
        added.SetAttribute("repeatCount", "4");
        var seen = new List<long>();
        md.GetElementById("r").AppendChild(added);
        p.Flush();
        p.Events.AddEventListener(p.NodeOf(added), "repeatEvent", e => seen.Add(((SvgTimeEvent)e).Detail));
        p.Advance(3600);
        Assert.Empty(seen);
        p.Advance(4100);
        Assert.Equal([2L], seen);
    }

    [Fact]
    public void SeekingSendsNoEventsForWhatItPassesOver()
    {
        InteractivePage p = Rect("<set id=a attributeName=width to=1 begin=1s dur=1s /><set id=b attributeName=width to=2 begin=5s dur=9s />");
        var seen = new List<string>();
        foreach (string id in (string[])["a", "b"])
        {
            p.Events.AddEventListener(Ix.Id(p, id), "beginEvent", _ => seen.Add("begin " + id));
            p.Events.AddEventListener(Ix.Id(p, id), "endEvent", _ => seen.Add("end " + id));
        }

        At(p, 7);
        p.Advance(1);
        Assert.Equal(["begin b"], seen);
        At(p, 1.5);
        p.Advance(2);
        Assert.Equal(["begin b", "begin a", "end b"], seen);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ASeekBeforeTheDocumentBeginsIsWhereItBegins(bool started)
    {
        InteractivePage p = Rect("<set id=a attributeName=width to=1 begin=5s dur=1s repeatCount=2 />");
        var seen = new List<string>();
        if (started)
        {
            p.StartSvgTimelines(0);
        }

        p.PauseSvgAnimations(Ix.Id(p, "s"));
        p.SetSvgCurrentTime(Ix.Id(p, "s"), 5.5);
        foreach (string type in (string[])["beginEvent", "repeatEvent", "endEvent"])
        {
            p.Events.AddEventListener(Ix.Id(p, "a"), type, e => seen.Add(e.Type));
        }

        if (!started)
        {
            p.StartSvgTimelines(0);
        }

        p.Advance(16);
        Assert.Equal(["beginEvent"], seen);
        p.SetSvgCurrentTime(Ix.Id(p, "s"), 11);
        Assert.True(p.IsAnimating);
        p.Advance(32);
        Assert.Equal(["beginEvent", "endEvent"], seen);
    }

    [Fact] // SVG 2 section 11.8.2: the path attribute of a textPath is animatable path data
    public void TheInlinePathOfATextPathInterpolates()
    {
        InteractivePage p = Page("<text><textPath id=r path='M 0 100 L 90 100'>A<animate attributeName=path from='M 0 100 L 90 100' to='M 0 300 L 90 300' dur=10s fill=freeze /></textPath></text>");
        Assert.Contains("200", At(p, 5, "r", "path"));
    }

    [Fact]
    public void AUseInAnotherDrawingFollowsTheAnimationOfWhatItCopies()
    {
        InteractivePage p = Ix.Page("<svg width=50 height=50 style=display:block><use href='#h'/></svg><svg style='display:none'><symbol id=h>"
            + "<rect width=50 height=50 fill=red><set attributeName=fill to=lime begin=1s /></rect></symbol></svg>");
        p.Advance(0);
        p.Advance(2000);
        var list = new RetainedDisplayList();
        p.Repaint(new Painter(), list, new PaintOptions(400, 300) { Fonts = FontProviders.CreateDefault() });
        RgbaImage shown = DisplayListRasterizer.Render(list.Current, 50, 50);
        Assert.Equal([0, 255, 0, 255], shown.Pixels.AsSpan(0, 4).ToArray());
    }

    // A frame of a moving drawing changes its item alone; the document it writes there is the one a full paint writes.
    [Theory]
    [InlineData("")]
    [InlineData(";overflow:visible")]
    public void APatchedDrawingEqualsAFreshPaintOfIt(string style)
    {
        string body = "<svg width=400 height=400 style='display:block;width:200px;height:200px" + style + "'><rect width=100 height=100 fill=red>"
            + "</rect></svg><style>rect{animation:c 1s linear forwards}@keyframes c{from{fill:red}to{fill:lime}}</style>";
        var options = new PaintOptions(400, 300) { Fonts = FontProviders.CreateDefault() };
        RgbaImage Raster(RetainedDisplayList list) => DisplayListRasterizer.Render(list.Current, 250, 250);
        InteractivePage patched = Ix.Page(body), fresh = Ix.Page(body);
        var painter = new Painter();
        var list = new RetainedDisplayList();
        patched.Advance(0);
        patched.Repaint(painter, list, options);
        patched.Advance(500);
        Assert.True(patched.PatchAnimations(painter, list) > 0);
        fresh.Advance(0);
        fresh.Advance(500);
        var whole = new RetainedDisplayList();
        fresh.Repaint(new Painter(), whole, options);
        RgbaImage after = Raster(list);
        Assert.Equal(0, after.Pixels[(((99 * 250) + 99) * 4) + 2]);
        Assert.Equal(Raster(whole).Pixels, after.Pixels);
    }

    // CSS Color 5: currentcolor inside color-mix() follows the color of the element that paints, also after it changes.
    [Fact]
    public void AMixWithCurrentColorFillsWithTheElementsColor()
    {
        MutableDocument md = MutableDocument.Parse("<!DOCTYPE html><style>body{margin:0}#c{color:red}#c.green{color:green}</style>"
            + "<div id=c><svg><rect width=100 height=100 fill='color-mix(in hsl, transparent 0%, currentColor 100%)' /></svg></div>");
        InteractivePage p = InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()));
        var painter = new Painter();
        var list = new RetainedDisplayList();
        var options = new PaintOptions(400, 300) { Fonts = FontProviders.CreateDefault() };
        byte[] Shown()
        {
            p.Repaint(painter, list, options);
            return DisplayListRasterizer.Render(list.Current, 100, 100).Pixels.AsSpan(((50 * 100) + 50) * 4, 4).ToArray();
        }

        Assert.Equal([255, 0, 0, 255], Shown());
        md.GetElementById("c").SetAttribute("class", "green");
        p.Flush();
        Assert.Equal([0, 128, 0, 255], Shown());
    }

    [Fact]
    public void LaterBeginsWinAndSumOnEarlierOnes()
    {
        InteractivePage p = Rect("<animate attributeName=width from=100 to=100 begin=1s dur=4s /><animate attributeName=width by=5 begin=0s dur=4s fill=freeze />"
            + "<animate attributeName=width from=1 to=1 begin=2s dur=1s additive=sum />");
        Assert.Equal("101", At(p, 2.5));
        Assert.Equal("100", At(p, 4));
    }

    [Fact]
    public void SyncbasesChainAndFollowAnEndGivenByScript()
    {
        InteractivePage p = Rect("<set id=a attributeName=width to=1 dur=5s /><set attributeName=height to=9 begin='a.end+1s' />");
        Assert.Null(At(p, 5.5, attribute: "height"));
        Assert.Equal("9", At(p, 6, attribute: "height"));
        At(p, 0);
        At(p, 2);
        p.EndSvgElement(p.Page.Document.GetElementById("a"));
        Assert.Null(Shown(p, "r", "width"));
        Assert.Equal("9", At(p, 3.5, attribute: "height"));
    }

    [Theory]
    [InlineData("always", "0")]
    [InlineData("whenNotActive", "5")]
    public void BeginElementRestartsAsRestartSays(string restart, string expected)
    {
        InteractivePage p = Rect($"<animate id=a attributeName=width from=0 to=10 dur=10s begin='0s' restart={restart} />");
        At(p, 5);
        p.BeginSvgElement(Ix.Id(p, "a"));
        Assert.Equal(expected, Shown(p, "r", "width"));
        Assert.True(p.TryGetSvgStartTime(Ix.Id(p, "a"), out double start));
        Assert.Equal(restart == "always" ? 5 : 0, start);
    }

    [Fact]
    public void EventsBeginAnimationsAndTheirOwnEventsAreDispatched()
    {
        InteractivePage p = Rect("<animate id=a attributeName=width from=0 to=10 begin=click dur=1s repeatCount=2 />");
        var seen = new List<string>();
        foreach (string type in (string[])["beginEvent", "repeatEvent", "endEvent"])
        {
            p.Events.AddEventListener(Ix.Id(p, "a"), type, e => seen.Add(e.Type + ((SvgTimeEvent)e).Detail));
        }

        p.Events.Dispatch(new DomEvent("click", bubbles: true), Ix.Id(p, "r"));
        Assert.True(p.IsAnimating);
        p.Advance(100);
        p.Advance(1100);
        p.Advance(2100);
        Assert.Equal(["beginEvent0", "repeatEvent1", "endEvent0"], seen);
        Assert.False(p.IsAnimating);
    }

    [Fact]
    public void APausedTimelineStaysAndTheClockStartsWhenTold()
    {
        InteractivePage p = Rect("<animate attributeName=width from=0 to=100 dur=10s />");
        p.StartSvgTimelines(2000);
        p.Advance(3000);
        Assert.Equal(1, p.GetSvgCurrentTime(Ix.Id(p, "s")));
        p.PauseSvgAnimations(Ix.Id(p, "s"));
        p.Advance(9000);
        Assert.Equal("10", Shown(p, "r", "width"));
        p.UnpauseSvgAnimations(Ix.Id(p, "s"));
        p.Advance(10000);
        Assert.Equal("20", Shown(p, "r", "width"));
    }

    [Fact]
    public void AnAnimatedClassIsStyledAsTheClassAndLeavesTheAttribute()
    {
        InteractivePage p = Ix.Page("<style>.a{fill:rgb(0,0,255)} .g{fill:rgb(0,128,0)} .a + rect{stroke:rgb(0,0,255)}</style><svg id=s>"
            + "<rect id=r class=base width=9 height=9><set attributeName=class to=a /></rect><rect id=next width=9 height=9 />"
            + "<rect id=v width=9 height=9><animate attributeName=class values='g;;a' dur=3s fill=freeze /></rect></svg>");
        p.Advance(0);
        string? Style(string id, string property = "fill") => p.GetResolvedValue(Ix.Id(p, id), property);
        Assert.Equal("rgb(0, 0, 255)", Style("r"));
        Assert.Equal("base", Ix.Id(p, "r").GetAttribute("class"));
        Assert.Equal("rgb(0, 0, 255)", Style("next", "stroke"));
        Assert.Equal("rgb(0, 128, 0)", Style("v"));
        p.SetSvgCurrentTime(Ix.Id(p, "s"), 1.5);
        Assert.Equal("rgb(0, 0, 0)", Style("v"));
        p.SetSvgCurrentTime(Ix.Id(p, "s"), 4);
        Assert.Equal("rgb(0, 0, 255)", Style("v"));
    }

    [Fact]
    public void AnAnimatedClassStaysThroughEditsAndGoesWithItsAnimation()
    {
        MutableDocument md = MutableDocument.Parse(Ix.Head + "<style>.a{fill:rgb(0,0,255)}</style><svg><rect id=r width=9 height=9><set id=t attributeName=class to=a /></rect></svg><p id=p>x</p>");
        InteractivePage p = InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()));
        p.Advance(0);
        string? Fill() => p.GetResolvedValue(p.NodeOf(md.GetElementById("r")), "fill");
        Assert.Equal("rgb(0, 0, 255)", Fill());
        md.GetElementById("p").SetAttribute("title", "y");
        p.Flush();
        Assert.Equal("rgb(0, 0, 255)", Fill());
        md.GetElementById("t").Remove();
        p.Flush();
        Assert.Equal("rgb(0, 0, 0)", Fill());
    }

    [Fact]
    public void PropertiesReachTheComputedValueAndWhatInherits()
    {
        InteractivePage p = Page("<g id=g><rect id=r width=10 height=10 /><rect id=own width=10 height=10 fill=red /><animate attributeName=fill from=blue to=blue dur=9s /></g>"
            + "<rect id=c width=5 height=5 fill=currentColor><set attributeName=color to=lime /></rect>");
        Assert.Equal("rgb(0, 0, 255)", p.GetAnimatedValue(Ix.Id(p, "r"), "fill"));
        Assert.Null(p.GetAnimatedValue(Ix.Id(p, "own"), "fill"));
        Assert.Equal("rgb(0, 255, 0)", p.GetAnimatedValue(Ix.Id(p, "c"), "fill"));
    }

    [Fact]
    public void PathsOfRelativeAndAbsoluteCommandsInterpolate()
    {
        InteractivePage p = Page("<path id=r><animate attributeName=d from='M 0 0 L 10 10' to='m 10 10 l 10 10' dur=2s /></path>");
        Assert.Equal("M 5 5 l 10 10", At(p, 1, attribute: "d"));
    }

    [Fact]
    public void TransformsAndMotionAreGivenAsTransformLists()
    {
        InteractivePage p = Page("<rect id=t transform='translate(1 1)' width=5 height=5><animateTransform attributeName=transform type=rotate from=0 to=90 dur=2s additive=sum /></rect>"
            + "<rect id=m width=5 height=5><animateMotion path='M 0 0 L 0 100' rotate=auto dur=2s /></rect>"
            + "<path id=p d='M 0 0 H 40' /><rect id=n width=5 height=5><animateMotion dur=2s><mpath href='#p' /></animateMotion></rect>");
        Assert.Equal("translate(1 1) rotate(45 0 0)", At(p, 1, "t", "transform"));
        Assert.Equal("translate(0 50) rotate(90)", p.GetSvgMotionTransform(Ix.Id(p, "m")));
        Assert.Equal("translate(20 0)", p.GetSvgMotionTransform(Ix.Id(p, "n")));
    }

    [Fact]
    public void TheDrawingShowsTheValueAtTheTimeOfAStillPicture()
    {
        const string html = "<style>body{margin:0}</style><svg width=100 height=100><rect width=100 height=100 fill=red><set attributeName=fill to=lime /></rect></svg>";
        RgbaImage still = HtmlRender.ToImage(html, new HtmlRenderOptions { Width = 100, Height = 100, AnimationTime = 0 });
        Assert.Equal([0, 255, 0, 255], still.Pixels.AsSpan(0, 4).ToArray());
    }

    [Theory]
    [InlineData("<rect id=r width=100 height=10 fill=lime><set attributeName=height to=100 /></rect>")]
    [InlineData("<switch><set systemLanguage=x-xl href=#r attributeName=width to=0 /><set href=#r attributeName=height to=100 /></switch><rect id=r width=100 height=0 fill=lime />")]
    public void AnAnimatedGeometryAttributeIsDrawn(string drawing)
    {
        RgbaImage still = HtmlRender.ToImage("<style>body{margin:0}</style><svg width=100 height=100>" + drawing + "</svg>", new HtmlRenderOptions { Width = 100, Height = 100, AnimationTime = 0 });
        Assert.Equal([0, 255, 0, 255], still.Pixels.AsSpan(((50 * 100) + 50) * 4, 4).ToArray());
    }

    [Fact]
    public void EditingTheDocumentKeepsWhatRunsAndStartsWhatIsNew()
    {
        MutableDocument md = MutableDocument.Parse(Ix.Head + "<svg id=s><rect id=r width=10 height=10><animate id=a attributeName=width from=0 to=100 dur=10s begin=indefinite /></rect></svg></body></html>");
        InteractivePage p = InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()));
        p.Advance(1000);
        MutableNode Get(string id) => md.GetElementById(id);
        p.BeginSvgElement(Get("a"));
        MutableNode added = md.CreateElementNS("http://www.w3.org/2000/svg", "set");
        added.SetAttribute("attributeName", "height");
        added.SetAttribute("to", "7");
        Get("r").AppendChild(added);
        // Nodes before the svg number every later one anew.
        MutableNode svg = Get("s");
        svg.Parent.InsertBefore(md.CreateElement("div"), svg);
        p.Flush();
        p.Advance(3000);
        Assert.Equal("20", p.GetSvgAnimatedAttribute(Get("r"), "width"));
        Assert.Equal("7", p.GetSvgAnimatedAttribute(Get("r"), "height"));
        added.Remove();
        Assert.Null(p.GetSvgAnimatedAttribute(Get("r"), "height"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AFrameOfADrawingWithoutAnimationElementsAllocatesNothing(bool mutable)
    {
        string html = Ix.Head + "<style>@keyframes k{to{opacity:.5}}div{width:9px;height:9px;animation:k 100s linear}</style><div></div><svg width=50 height=50><rect width=10 height=10 /></svg></body></html>";
        var options = new HtmlPageOptions(FontProviders.CreateDefault());
        InteractivePage p = mutable ? InteractivePage.Create(MutableDocument.Parse(html), options) : InteractivePage.Create(html, options);
        double now = 0;
        Action frame = () => p.Advance(now += 16);
        Allocation.AssertZero(frame, "a frame of a page with a drawing", warmup: 40);
    }

    // Intervals that chain on each other, or repeat every microsecond, are walked a bounded number of steps.
    [Fact]
    public void EndlessChainsAreCutShort()
    {
        InteractivePage p = Rect("<set id=a attributeName=width to=1 begin='0s;b.end' dur=0.000001s /><set id=b attributeName=width to=2 begin='a.end' dur=0.000001s />"
            + "<set id=c attributeName=width to=3 begin='d.begin' /><set id=d attributeName=width to=4 begin='c.begin;0s' />");
        At(p, 1e9);
        p.Advance(10);
        At(p, 0);
    }
}

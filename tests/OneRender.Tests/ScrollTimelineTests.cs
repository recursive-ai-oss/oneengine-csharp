using System.Linq;
using OneRender.Image;
using OneRender.Interaction;
using OneRender.Painting;
using RecursiveAI.OneEngine.Layout;
using OneRender.Style;
using OneRender.Tree;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Mutation;

namespace OneRender.Tests;

// Scroll-driven Animations 1: CSS animations on scroll and view progress timelines.
public class ScrollTimelineTests
{
    private const string Head = "<style>body{margin:0}@keyframes grow{from{width:100px}to{width:200px}}" +
        "#s{overflow:hidden;width:200px;height:100px;position:relative}#t{height:10px;width:50px}";

    private static InteractivePage Page(string css, string body)
    {
        var page = InteractivePage.Create("<!DOCTYPE html>" + Head + css + "</style>" + body,
            new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 800, ViewportHeight = 600, AnimationTime = 0, SvgGeometry = new SvgElementGeometry() });
        page.Advance(16);
        return page;
    }

    private static string Width(InteractivePage page, string id = "t") =>
        ComputedStyleSerializer.Get(page.Page.Styled.FindBySource(page.Page.Document.GetElementById(id).Index), "width")!;

    private static string Css(InteractivePage page, string name) =>
        ComputedStyleSerializer.Get(page.Page.Styled.FindBySource(page.Page.Document.GetElementById("t").Index), name)!;

    private static void Scroll(InteractivePage page, double y, string id = "s")
    {
        page.ScrollElementTo(page.Page.Document.GetElementById(id), 0, y);
        page.Advance(page.AnimationTime + 16);
    }

    [Theory]
    [InlineData("animation:grow linear;animation-timeline:scroll()")]
    [InlineData("animation:grow 10s linear;animation-timeline:scroll(nearest block)")]
    [InlineData("animation:grow linear;animation-timeline:--x")]
    public void ProgressFollowsTheScrollOffset(string animation)
    {
        using var page = Page($"#s{{scroll-timeline:--x}}#t{{{animation}}}", "<div id=s><div id=t></div><div style='height:190px'></div></div>");
        Assert.Equal("100px", Width(page));
        Scroll(page, 50);
        Assert.Equal("150px", Width(page));
        Scroll(page, 100);
        Assert.Equal("200px", Width(page));
        Scroll(page, 0);
        Assert.Equal("100px", Width(page));
    }

    // CSS Overflow 3: a box that clips one axis and scrolls the other is a scroll container for the second only.
    [Theory]
    [InlineData("scroll(nearest block)")]
    [InlineData("scroll(nearest x)")]
    public void TheNearestScrollerOfAnAxisPassesOverSingleAxisOnesThatClipIt(string timeline)
    {
        using var page = Page(
            ".i{overflow-block:clip;overflow-inline:scroll;height:100px}#o{width:100px}#i{writing-mode:vertical-rl;width:300px}" +
            $"#t{{writing-mode:horizontal-tb;animation:grow linear;animation-timeline:{timeline}}}",
            "<div class=i id=o><div class=i id=i><div id=t></div></div></div>");
        page.ScrollElementTo(page.Page.Document.GetElementById("o"), 100, 0);
        page.Advance(32);
        Assert.Equal("150px", Width(page));
    }

    [Fact]
    public void AViewTimelinePassesOverSingleAxisScrollersThatClipItsAxis()
    {
        using var page = Page(
            "#c{overflow-x:clip;overflow-y:scroll;height:400px}#t{height:100px;animation:grow linear both;animation-timeline:view(x)}" +
            "#o{overflow-x:scroll;overflow-y:clip;width:100px;height:100px}",
            "<div id=o><div style='width:500px'><div id=c style='margin-left:200px;width:100px'><div id=t></div></div></div></div>");
        page.ScrollElementTo(page.Page.Document.GetElementById("o"), 200, 0);
        page.Advance(32);
        Assert.Equal("150px", Width(page));
    }

    [Fact]
    public void AnAxisNothingScrollsLeavesTheTimelineInactive()
    {
        using var page = Page("#s{overflow-x:clip;overflow-y:scroll}#t{animation:grow linear;animation-timeline:scroll(nearest inline)}",
            "<div id=s><div id=t></div><div style='height:190px'></div></div>");
        Scroll(page, 50);
        Assert.Equal("50px", Width(page));
    }

    // The viewport's axes are those of the writing mode it takes from the body.
    [Fact]
    public void TheViewportsBlockAxisFollowsTheBodysWritingMode()
    {
        using var page = Page("html{overflow-x:clip;overflow-y:scroll}body{writing-mode:vertical-rl}" +
            "#t{animation:grow linear;animation-timeline:scroll(nearest block)}",
            "<div id=t></div><div style='width:10px;height:2000px'></div>");
        Assert.Equal("50px", Width(page));
    }

    // CSSOM 6.7.2: a shorthand reads as the shortest text its longhands make.
    [Theory]
    [InlineData("scroll-timeline:--a inline,--b block", "scroll-timeline", "--a inline, --b")]
    [InlineData("view-timeline:--a x 1px 2px,--b", "view-timeline", "--a x 1px 2px, --b")]
    [InlineData("", "scroll-timeline", "none")]
    public void ATimelineShorthandIsReadFromItsLonghands(string css, string property, string expected)
    {
        using var page = Page($"#t{{{css}}}", "<div id=t></div>");
        Assert.Equal(expected, Css(page, property));
    }

    // Scroll-driven Animations 1 section 3: an element an svg draws is a subject by its bounding box.
    [Theory]
    [InlineData("<path id=t d='M 50 0 V 100'></path>")]
    [InlineData("<svg y='0'><rect id=t style='width:10px;height:100px'/></svg>")]
    public void AnElementAnSvgDrawsIsTheSubjectOfAViewTimeline(string content)
    {
        using var page = Page("@keyframes w{from{stroke-width:1px}to{stroke-width:3px}}#t{animation:w linear both;animation-timeline:view()}svg{display:block}",
            $"<div id=s><div style='height:200px'></div><svg width=100 height=100 stroke=red>{content}</svg><div style='height:400px'></div></div>");
        Scroll(page, 200);
        StyledTree styled = page.Page.Styled;
        int node = styled.SvgMotionNodeOf(page.Page.Document.GetElementById("t").Index);
        Assert.Equal("2", styled.SvgStateOf(node)?.Animated?["stroke-width"]);
    }

    // A script keeps the timeline of an animation while it edits the document.
    [Fact]
    public void AHeldTimelineGoesOnAfterTheDocumentChanged()
    {
        MutableDocument document = MutableDocument.Parse(Head +
            "#t{animation:grow linear;animation-timeline:scroll()}</style><div id=s><div id=t></div><div style='height:190px'></div></div>");
        using var page = InteractivePage.Create(document,
            new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 800, ViewportHeight = 600, AnimationTime = 0 });
        page.Advance(16);
        PageTimeline held = page.GetAnimations()[0].Timeline!;
        MutableNode style = document.DocumentElement.FirstChild;
        MutableNode body = style.NextSibling;
        body.InsertBefore(document.CreateElement("div"), body.FirstChild);
        page.Advance(24);
        page.ScrollElementTo(page.Page.Document.GetElementById("s"), 0, 50);
        page.Advance(32);
        Assert.Equal(50, held.CurrentTime);
        Assert.Same(held, page.GetAnimations()[0].Timeline);
    }

    // The index of a removed element comes to name whatever takes its place.
    [Fact]
    public void AHeldTimelineOfARemovedElementReadsNothing()
    {
        MutableDocument document = MutableDocument.Parse(Head +
            "#t{animation:grow linear;animation-timeline:scroll()}.s{height:100px;overflow:auto}</style><div id=s class=s><div id=t></div><div style='height:190px'></div></div>");
        using var page = InteractivePage.Create(document,
            new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 800, ViewportHeight = 600, AnimationTime = 0 });
        page.Advance(16);
        PageTimeline held = page.GetAnimations()[0].Timeline!;
        MutableNode body = document.DocumentElement.FirstChild.NextSibling;
        body.RemoveChild(body.FirstChild);
        MutableNode other = document.CreateElement("div");
        other.SetAttribute("class", "s");
        other.SetAttribute("id", "o");
        MutableNode first = document.CreateElement("div");
        MutableNode tall = document.CreateElement("div");
        tall.SetAttribute("style", "height:190px");
        other.AppendChild(first);
        other.AppendChild(tall);
        body.AppendChild(other);
        page.Advance(24);
        page.ScrollElementTo(page.Page.Document.GetElementById("o"), 0, 50);
        page.Advance(32);
        Assert.Equal(double.NaN, held.CurrentTime);
    }

    [Fact]
    public void ScrollIsSampledOncePerFrame()
    {
        using var page = Page("#t{animation:grow linear;animation-timeline:scroll()}", "<div id=s><div id=t></div><div style='height:190px'></div></div>");
        page.ScrollElementTo(page.Page.Document.GetElementById("s"), 0, 50);
        Assert.Equal("100px", Width(page));
        page.Advance(32);
        Assert.Equal("150px", Width(page));
    }

    [Theory]
    // A subject of 100px in a port of 100px that starts 200px down: cover runs from 100 to 300, contain is the single offset 200.
    [InlineData("normal", 100, "100px")]
    [InlineData("normal", 200, "150px")]
    [InlineData("normal", 300, "200px")]
    [InlineData("entry", 150, "150px")]
    [InlineData("exit 0% exit 100%", 250, "150px")]
    [InlineData("cover 25% cover 75%", 200, "150px")]
    public void ViewProgressFollowsTheSubject(string range, double offset, string width)
    {
        using var page = Page($"#t{{height:100px;animation:grow linear both;animation-timeline:view();animation-range:{range}}}",
            "<div id=s><div style='height:200px'></div><div id=t></div><div style='height:400px'></div></div>");
        Scroll(page, offset);
        Assert.Equal(width, Width(page));
    }

    [Fact]
    public void ANameIsFoundThroughTimelineScope()
    {
        using var page = Page("body{timeline-scope:--x}#s{scroll-timeline-name:--x}#t{animation:grow linear;animation-timeline:--x}",
            "<div id=t></div><div id=s><div style='height:200px'></div></div>");
        Scroll(page, 50);
        Assert.Equal("150px", Width(page));
    }

    [Theory]
    [InlineData("animation-timeline:none")]
    [InlineData("animation-timeline:--nothing")]
    [InlineData("animation-timeline:scroll(self)")]
    public void AnInactiveTimelineHasNoEffect(string timeline)
    {
        using var page = Page($"#t{{animation:grow linear both;{timeline}}}", "<div id=s><div id=t></div><div style='height:190px'></div></div>");
        Scroll(page, 50);
        Assert.Equal("50px", Width(page));
    }

    [Fact]
    public void AScrolledFrameDoesNotAskForMore()
    {
        using var page = Page("#t{animation:grow linear;animation-timeline:scroll()}", "<div id=s><div id=t></div><div style='height:190px'></div></div>");
        // The first frame changed the width, so one more reads the timelines of that layout.
        page.Advance(32);
        Assert.False(page.IsAnimating);
        page.ScrollElementTo(page.Page.Document.GetElementById("s"), 0, 50);
        Assert.Equal(page.AnimationTime, page.NextAnimationFrameTime);
        page.Advance(48);
        page.Advance(64);
        Assert.False(page.IsAnimating);
    }

    [Fact]
    public void AScrolledFrameOfATransformAllocatesNothing()
    {
        using var page = Page("body{timeline-scope:--x}@keyframes slide{to{transform:translateX(100px)}}#s{scroll-timeline:--x}" +
            "#t{animation:slide linear;animation-timeline:--x}#u{height:10px;animation:slide linear both;animation-timeline:view()}",
            "<div id=t></div><div id=s><div style='height:40px'></div><div id=u></div><div style='height:200px'></div></div>");
        Node scroller = page.Page.Document.GetElementById("s");
        double time = 16;
        long Frame(int i)
        {
            page.ScrollElementTo(scroller, 0, 10 + (i % 7));
            long before = GC.GetAllocatedBytesForCurrentThread();
            page.Advance(time += 16);
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }

        for (int i = 0; i < 100; i++)
        {
            Frame(i);
        }

        long allocated = 0;
        for (int i = 0; i < 50; i++)
        {
            allocated += Frame(i);
        }

        Assert.Equal(0, allocated);
    }

    [Theory]
    // Scroll-driven Animations 1 §3.2: the subject sits 50px into a box that sticks 400px down a 500px port. Without sticking it would be in
    // view from 250 to 850; the box falls behind by up to 200px.
    [InlineData("cover", 250, 1050)]
    [InlineData("contain", 550, 950)]
    [InlineData("entry", 250, 550)]
    [InlineData("exit", 950, 1050)]
    public void AViewRangeFollowsAStickySubject(string range, double start, double end)
    {
        using var page = Page("#s{height:500px;overflow:auto}.g{height:550px}#k{position:sticky;top:400px;height:200px}#t{position:relative;top:50px;height:100px;width:50px;" +
            $"animation:grow linear both;animation-timeline:view();animation-range:{range}}}",
            "<div id=s><div class=g></div><div class=g><div style='height:150px'></div><div id=k><div id=t></div></div></div><div class=g></div></div>");
        Scroll(page, start);
        Assert.Equal("100px", Width(page));
        Scroll(page, (start + end) / 2);
        Assert.Equal("150px", Width(page));
        Scroll(page, end);
        Assert.Equal("200px", Width(page));
    }

    [Theory]
    [InlineData(280)]
    [InlineData(300)]
    [InlineData(320)]
    public void AStickyInlineBoxMovesTheTimelineAsAStickyBlockDoes(double offset)
    {
        string Progress(string wrapper)
        {
            using var page = Page("#s{height:100px}.sp{height:300px}.w{position:sticky;top:40px}#t{height:50px;animation:grow linear both;animation-timeline:view()}",
                $"<div id=s><div class=sp></div><{wrapper} class=w><div id=t></div></{wrapper}><div class=sp></div></div>");
            Scroll(page, offset);
            return Width(page);
        }

        Assert.Equal(Progress("div"), Progress("span"));
    }

    [Fact]
    public void AChangedRangeMovesTheAnimationOnTheNextFrame()
    {
        using var page = Page("@keyframes s{from{transform:translateX(100px)}to{transform:translateX(0px)}}#s{height:200px}" +
            "#t{margin:800px 0;height:100px;width:100px;animation:s auto linear;animation-timeline:--t;view-timeline:--t}#t.x{animation-range:exit 0% exit 100%}", "<div id=s><div id=t></div></div>");
        Scroll(page, 860);
        Assert.Equal("matrix(1, 0, 0, 1, 13.3333, 0)", Css(page, "transform"));
        page.SetAttribute(page.Page.Document.GetElementById("t"), "class", "x");
        page.Advance(page.AnimationTime + 16);
        Assert.Equal("matrix(1, 0, 0, 1, 40, 0)", Css(page, "transform"));
    }

    [Fact]
    public void ATimelineNamesItsScrollContainerAsACommitDoes()
    {
        using var page = Page("#s{scroll-timeline:--x}", "<div id=s><div id=t></div><div style='height:190px'></div></div><div style='height:900px'></div>");
        Node scroller = page.Page.Document.GetElementById("s");
        PageTimeline element = page.CreateScrollTimeline(scroller);
        PageTimeline view = page.CreateViewTimeline(page.Page.Document.GetElementById("t"));
        PageTimeline viewport = page.CreateScrollTimeline(page.Page.Document.DocumentElement);
        var painter = new Painter();
        var list = new RetainedDisplayList();
        page.Repaint(painter, list, new PaintOptions(800, 600) { Scroll = page.Page.Scroll });
        FrameCommit commit = new FrameCommitter().Commit(painter, list, new System.Numerics.Vector2(800, 600));
        Assert.Equal(0, viewport.SourceKey);
        Assert.Contains(commit.Scrollers, s => s.Key != 0 && s.Key == element.SourceKey);
        Assert.Equal(element.SourceKey, view.SourceKey);
        Assert.Null(page.CreateScrollTimeline(page.Page.Document.GetElementById("t")).SourceKey);
    }

    [Fact]
    public void AScriptAnimationRunsOnAScrollTimelineInPercent()
    {
        using var page = Page(string.Empty, "<div id=s><div id=t></div><div style='height:190px'></div></div>");
        PageTimeline timeline = page.CreateScrollTimeline(page.Page.Document.GetElementById("s"));
        Assert.Equal(0, timeline.CurrentTime);
        Assert.Equal(100, timeline.EndOffset);
        PageAnimation animation = page.Animate(page.Page.Document.GetElementById("t"), [Frame("100px"), Frame("200px")], timeline: timeline);
        page.Advance(32);
        Assert.Equal(0, animation.CurrentTime);
        Assert.Equal("100px", Width(page));
        Scroll(page, 50);
        Assert.Equal(50, animation.CurrentTime);
        Assert.Equal("150px", Width(page));
        // The end of the timeline is still inside an effect that ends there.
        Scroll(page, 100);
        Assert.Equal("200px", Width(page));
        Scroll(page, 25);
        Assert.Equal("125px", Width(page));
        animation.RangeStart = "50%";
        Scroll(page, 75);
        Assert.Equal("150px", Width(page));
        Assert.Equal("50%", animation.RangeStart);
        Assert.Throws<ArgumentException>(() => animation.RangeStart = "later");
    }

    [Fact]
    public void APausedAnimationHoldsItsPlaceWhilePageScrolls()
    {
        using var page = Page("#t{animation:grow linear;animation-timeline:scroll()}", "<div id=s><div id=t></div><div style='height:190px'></div></div>");
        Scroll(page, 50);
        PageAnimation animation = Assert.Single(page.GetAnimations());
        Assert.True(animation.Timeline.IsProgressBased);
        animation.Pause();
        page.Advance(page.AnimationTime + 16);
        Scroll(page, 80);
        Assert.Equal("150px", Width(page));
        animation.Play();
        page.Advance(page.AnimationTime + 16);
        page.Advance(page.AnimationTime + 16);
        Assert.Equal("180px", Width(page));
        animation.Timeline = page.DocumentTimeline;
        Assert.False(animation.Timeline.IsProgressBased);
    }

    [Fact]
    public void ManyNamesBelowADeepTreeAreLookedUpAgainWhenStylesChange()
    {
        const int Depth = 300;
        string names = string.Join(",", Enumerable.Repeat("grow", 64));
        string timelines = string.Join(",", Enumerable.Range(0, 64).Select(i => "--n" + i));
        using var page = Page("#s2{overflow:hidden;height:100px}.named{scroll-timeline:--n63}.a{animation-name:" + names + ";animation-timing-function:linear;animation-timeline:" + timelines + "}",
            "<div id=s>" + string.Concat(Enumerable.Repeat("<div>", Depth)) + "<div id=t class=a></div>" + string.Concat(Enumerable.Repeat("<div class=a></div>", 200))
            + string.Concat(Enumerable.Repeat("</div>", Depth)) + "<div style='height:5000px'></div></div>");
        page.Advance(32);
        // Ready at one frame, its values seen by the timelines at the next.
        page.Advance(page.AnimationTime + 16);
        page.Advance(page.AnimationTime + 16);
        Assert.False(page.IsAnimating);
        Assert.Equal("50px", Width(page));

        // A name declared further up is found, and one nearer takes over, once styles say so.
        page.SetAttribute(page.Page.Document.GetElementById("s"), "class", "named");
        page.Advance(page.AnimationTime + 16);
        page.Advance(page.AnimationTime + 16);
        Assert.Equal("100px", Width(page));
        page.SetAttribute(page.Page.Document.GetElementById("s"), "class", "");
        page.Advance(page.AnimationTime + 16);
        page.Advance(page.AnimationTime + 16);
        Assert.Equal("50px", Width(page));
    }

    [Fact]
    public void StickySubjectsPastTheFramesSearchLimitAreInactive()
    {
        const int Count = 3000;
        using var page = Page(".k{position:sticky;top:0}.v{height:10px;width:50px;animation:grow linear both;animation-timeline:view()}",
            "<div id=s><div class=k>" + string.Concat(Enumerable.Repeat("<div>", 8)) + "<div id=t class=v></div>" + string.Concat(Enumerable.Repeat("<div class=v></div>", Count))
            + "<div id=last class=v></div>" + string.Concat(Enumerable.Repeat("</div>", 8)) + "</div></div>");
        page.Advance(32);
        page.Advance(48);
        // Ready at one frame, its values seen by the timelines at the next.
        page.Advance(64);
        page.Advance(80);
        Assert.False(page.IsAnimating);
        Assert.NotEqual("50px", Width(page));
        Assert.Equal("50px", Width(page, "last"));
    }

    [Fact]
    public void APageWithMoreViewTimelinesThanThePageHoldsComesToRest()
    {
        using var page = Page(".v{height:1px;width:50px;animation:grow linear both;animation-timeline:view()}",
            "<div id=s><div id=t class=v></div>" + string.Concat(Enumerable.Repeat("<div class=v></div>", 10_100)) + "<div id=last class=v></div></div>");
        page.Advance(32);
        page.Advance(48);
        // Ready at one frame, its values seen by the timelines at the next.
        page.Advance(64);
        page.Advance(80);
        Assert.False(page.IsAnimating);
        Assert.NotEqual("50px", Width(page));
        Assert.Equal("50px", Width(page, "last"));
        Scroll(page, 5);
        page.Advance(page.AnimationTime + 16);
        Assert.False(page.IsAnimating);
    }

    [Theory]
    [InlineData("animation-range:entry 1e308% exit 1e308%")]
    [InlineData("view-timeline-inset:1e308% 1e308%;animation-timeline:view(1e308% -1e308%)")]
    public void ARangeThatOverflowsDoesNotKeepThePageBusy(string extra)
    {
        using var page = Page("#t{animation:grow linear both;animation-timeline:view();" + extra + "}", "<div id=s><div id=t></div><div style='height:190px'></div></div>");
        page.Advance(32);
        page.Advance(48);
        Assert.False(page.IsAnimating);
    }

private const string Plain = "<div id=s><div id=t></div><div style='height:190px'></div></div>";

    private static void Frames(InteractivePage page, int count = 1)
    {
        for (int i = 0; i < count; i++)
        {
            page.Advance(page.AnimationTime + 16);
        }
    }

    private static PageAnimation Grow(InteractivePage page, PageTimeline timeline, bool play = true, AnimationTiming? timing = null) =>
        page.Animate(page.Page.Document.GetElementById("t"), [Frame("100px"), Frame("200px")], timing, timeline: timeline, play: play);

    private static PageTimeline OnScroller(InteractivePage page) => page.CreateScrollTimeline(page.Page.Document.GetElementById("s"));

    [Fact]
    public void AnAnimationWaitsWhileItsTimelineIsInactive()
    {
        using var page = Page("#s.off{overflow:visible}", Plain);
        Node scroller = page.Page.Document.GetElementById("s");
        PageTimeline timeline = OnScroller(page);
        page.SetAttribute(scroller, "class", "off");
        Frames(page, 2);
        PageAnimation animation = Grow(page, timeline);
        Frames(page, 2);
        Assert.True(animation.Pending);
        Assert.Equal(AnimationPlayState.Running, animation.PlayState);
        Assert.True(double.IsNaN(timeline.CurrentTime));
        Assert.True(double.IsNaN(animation.CurrentTime));
        Assert.True(double.IsNaN(animation.StartTime));
        Assert.Equal("50px", Width(page));
        Assert.Throws<AnimationStateException>(animation.Reverse);

        // A pause holds no time either until there is one.
        animation.Pause();
        Frames(page);
        Assert.True(animation.Pending);
        Assert.True(double.IsNaN(animation.CurrentTime));
        animation.Play();

        page.SetAttribute(scroller, "class", string.Empty);
        Frames(page, 3);
        Assert.False(animation.Pending);
        Assert.Equal(0, animation.StartTime);
        Assert.Equal("100px", Width(page));

        page.SetAttribute(scroller, "class", "off");
        Frames(page, 2);
        Assert.Equal(AnimationPlayState.Running, animation.PlayState);
        Assert.True(double.IsNaN(animation.CurrentTime));
        Assert.Equal("50px", Width(page));
        animation.CurrentTime = 50;
        Assert.True(double.IsNaN(animation.StartTime));
        Assert.Equal("150px", Width(page));
    }

    [Fact]
    public void PlayAndReverseAlignTheStartWithTheRangeAgain()
    {
        using var page = Page(string.Empty, Plain);
        PageAnimation animation = Grow(page, OnScroller(page));
        Frames(page);
        Scroll(page, 40);
        animation.StartTime = 10;
        Assert.Equal(30, animation.CurrentTime);
        animation.Play();
        Frames(page);
        Assert.Equal(0, animation.StartTime);
        Assert.Equal(40, animation.CurrentTime);

        animation.Reverse();
        Frames(page);
        Assert.Equal(100, animation.StartTime);
        Assert.Equal(60, animation.CurrentTime);

        animation.PlaybackRate = 0;
        animation.Reverse();
        Frames(page);
        Assert.False(double.IsNegative(animation.PlaybackRate));

        animation.CurrentTime = 33;
        animation.Cancel();
        animation.PlaybackRate = 1;
        animation.Play();
        Frames(page);
        Assert.Equal(40, animation.CurrentTime);

        animation.Cancel();
        animation.Finish();
        Assert.Equal(AnimationPlayState.Finished, animation.PlayState);
        Assert.Equal(100, animation.CurrentTime);
    }

    [Fact]
    public void ATurnedRateMirrorsTheStartTimeInTheRange()
    {
        using var page = Page(string.Empty, Plain);
        PageAnimation animation = Grow(page, OnScroller(page));
        Frames(page);
        Scroll(page, 40);
        animation.PlaybackRate = 0.5;
        Assert.Equal(20, animation.CurrentTime);
        animation.PlaybackRate = -1;
        Assert.Equal(100, animation.StartTime);
        Assert.Equal(60, animation.CurrentTime);
    }

    [Fact]
    public void TheEndIsInclusiveOnlyWhereTheScrollCanGoNoFurther()
    {
        using var page = Page("#t{animation:grow linear;animation-timeline:scroll();animation-range:0% 80%}", Plain);
        Scroll(page, 80);
        Assert.Equal("50px", Width(page));
        Scroll(page, 100);
        Assert.Equal("50px", Width(page));

        // A view range that ends inside the scroll range: the end of its cover range is after the effect.
        using var view = Page("#t{height:100px;animation:grow linear;animation-timeline:view()}",
            "<div id=s><div style='height:200px'></div><div id=t></div><div style='height:400px'></div></div>");
        Scroll(view, 300);
        Assert.Equal("50px", Width(view));
        Scroll(view, 250);
        Assert.Equal("175px", Width(view));
    }

    [Theory]
    [InlineData("40px", "70px")]
    [InlineData("calc(30% + 10px)", "calc(80% - 10px)")]
    public void LengthsBoundAScrollRange(string start, string end)
    {
        using var css = Page($"#t{{animation:grow linear;animation-timeline:scroll();animation-range:{start} {end}}}", Plain);
        Scroll(css, 55);
        Assert.Equal("150px", Width(css));

        using var page = Page(string.Empty, Plain);
        PageAnimation animation = Grow(page, OnScroller(page));
        animation.RangeStart = start;
        animation.RangeEnd = end;
        Frames(page);
        Scroll(page, 55);
        Assert.Equal("150px", Width(page));
    }

    [Fact]
    public void TheTimelineOfAnAnimationCanBeSet()
    {
        using var page = Page(string.Empty, Plain);
        PageTimeline timeline = OnScroller(page);
        Scroll(page, 10);
        PageAnimation animation = Grow(page, page.DocumentTimeline, timing: new AnimationTiming { Duration = 100_000 });
        Frames(page);
        animation.Timeline = timeline;
        Assert.True(animation.Pending);
        Frames(page);
        Assert.Equal(10, animation.CurrentTime);

        animation.Pause();
        Frames(page);
        animation.Timeline = page.DocumentTimeline;
        Assert.Equal(AnimationPlayState.Paused, animation.PlayState);
        Assert.Equal(10_000, animation.CurrentTime, 3);
        animation.Timeline = timeline;
        Assert.Equal(AnimationPlayState.Paused, animation.PlayState);
        Assert.Equal(10, animation.CurrentTime, 6);

        PageAnimation idle = Grow(page, page.DocumentTimeline, play: false);
        idle.Timeline = timeline;
        Assert.Equal(AnimationPlayState.Idle, idle.PlayState);
    }

    [Fact]
    public void AViewSubjectScrollsWithItsContainingBlock()
    {
        using var page = Page("#o{position:relative;overflow:hidden;height:100px;width:200px}#s{position:static}#t{position:absolute;top:200px;height:100px}",
            "<div id=o><div id=s><div id=t></div><div style='height:900px'></div></div><div style='height:500px'></div></div>");
        PageTimeline timeline = page.CreateViewTimeline(page.Page.Document.GetElementById("t"));
        Assert.Equal("o", timeline.Source.GetAttribute("id"));
        Assert.Equal(100, timeline.StartOffset);
        Assert.Equal(300, timeline.EndOffset);
    }

    [Fact]
    public void TheSourceFollowsTheCurrentStyles()
    {
        using var page = Page("#o{overflow:hidden;height:100px}#s.off{overflow:visible}", "<div id=o>" + Plain + "<div style='height:500px'></div></div>");
        PageTimeline timeline = page.CreateViewTimeline(page.Page.Document.GetElementById("t"));
        Assert.Equal("s", timeline.Source.GetAttribute("id"));
        page.SetAttribute(page.Page.Document.GetElementById("s"), "class", "off");
        Assert.Equal("o", timeline.Source.GetAttribute("id"));
        page.SetAttribute(page.Page.Document.GetElementById("t"), "style", "display:none");
        Assert.True(timeline.Source.IsNull);
        Assert.Null(timeline.SourceKey);
    }

    [Fact]
    public void AFieldsetIsAScrollContainer()
    {
        using var page = Page("fieldset{overflow:hidden;height:100px;border:0;margin:0;padding:0}",
            "<fieldset id=f><div id=t></div><div style='height:400px'></div></fieldset>");
        PageTimeline view = page.CreateViewTimeline(page.Page.Document.GetElementById("t"));
        Assert.Equal("f", view.Source.GetAttribute("id"));
        Assert.True(page.CreateScrollTimeline(page.Page.Document.GetElementById("f")).EndOffset > 0);
    }

    [Fact]
    public void TheScrollRangeOfAViewTimelineCanBeSet()
    {
        using var page = Page("#t{height:100px}", "<div id=s><div style='height:200px'></div><div id=t></div><div style='height:400px'></div></div>");
        PageAnimation animation = Grow(page, page.CreateViewTimeline(page.Page.Document.GetElementById("t")));
        Frames(page);
        animation.RangeStart = "scroll 10%";
        animation.RangeEnd = "scroll 90%";
        Scroll(page, 300);
        Assert.Equal("scroll 10%", animation.RangeStart);
        Assert.Equal("150px", Width(page));
    }

    [Theory]
    [InlineData("cover")]
    [InlineData("contain")]
    [InlineData("entry")]
    [InlineData("exit")]
    [InlineData("entry-crossing")]
    [InlineData("exit-crossing")]
    public void NoRangeOfAStuckSubjectWithoutASizeIsTurnedAround(string range)
    {
        using var page = Page("#s{height:500px;overflow:auto}.g{height:550px}#k{position:sticky;top:400px;height:200px}#t{height:0}",
            "<div id=s><div class=g></div><div class=g><div style='height:150px'></div><div id=k><div id=t></div></div></div><div class=g></div></div>");
        PageTimeline timeline = page.CreateViewTimeline(page.Page.Document.GetElementById("t"));
        PageAnimation animation = Grow(page, timeline);
        animation.RangeEnd = "scroll 100%";
        double At(string offset)
        {
            animation.RangeStart = range + " " + offset;
            animation.Play();
            Frames(page, 2);
            return animation.StartTime;
        }

        Assert.True(At("0%") <= At("100%") + 1e-6);
    }

    // Scroll-driven Animations 1 section 3: a scroll container with nothing to scroll still has the ranges of a view in it.
    [Fact]
    public void AViewTimelineRunsInAContainerWithNothingToScroll()
    {
        using var page = Page("#t{position:relative;top:25px;height:50px;width:auto;view-timeline:--x}#s{overflow:hidden}" +
            "#u{animation:grow linear;animation-timeline:--x;height:1px;position:absolute;top:0}body{timeline-scope:--x}",
            "<div id=s><div id=t></div></div><div id=u></div>");
        Assert.Equal("150px", Width(page, "u"));
    }

    // A foreignObject is a subject by its own rectangle, turned as the svg turns it.
    [Fact]
    public void AForeignObjectIsTheSubjectOfAViewTimeline()
    {
        using var page = Page("@keyframes w{from{stroke-width:1px}to{stroke-width:3px}}#t{animation:w linear both;animation-timeline:view()}svg{display:block}",
            "<div id=s><div style='height:200px'></div><svg width=100 height=100><foreignObject id=t x=50 width=100 height=5 transform='rotate(90,50,0)'><div></div></foreignObject></svg><div style='height:400px'></div></div>");
        Scroll(page, 200);
        PageTimeline timeline = page.GetAnimations()[0].Timeline!;
        // The turned rectangle is 50px tall: it covers the 100px port from 100 to 250.
        Assert.Equal(100 * 100 / 150.0, timeline.CurrentTime, 3);
    }

    // Scroll-driven Animations 1 section 2.3.5: a timeline declared on ::file-selector-button reports the input as its source.
    [Fact]
    public void ATimelineOfTheFileButtonHasTheInputAsItsSource()
    {
        using var page = Page("input::file-selector-button{scroll-timeline:--x}body{timeline-scope:--x}#t{animation:grow linear;animation-timeline:--x}",
            "<div id=t></div><input id=f type=file>");
        Assert.Equal("input", page.GetAnimations()[0].Timeline!.Source.LocalName);
    }

    // The viewport's block axis follows the body's writing mode until containment stops it, on the timeline a script holds too.
    [Fact]
    public void AHeldViewportTimelineFollowsTheViewportsWritingMode()
    {
        MutableDocument document = MutableDocument.Parse(Head +
            "html{overflow-x:clip;overflow-y:scroll}body{writing-mode:vertical-rl}#t{animation:grow linear;animation-timeline:scroll(nearest block)}</style>" +
            "<div id=t></div><div style='width:10px;height:2000px'></div>");
        using var page = InteractivePage.Create(document,
            new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 800, ViewportHeight = 600, AnimationTime = 0 });
        page.Advance(16);
        PageTimeline held = page.GetAnimations()[0].Timeline!;
        Assert.Equal(double.NaN, held.CurrentTime);
        document.DocumentElement.FirstChild.NextSibling.SetAttribute("style", "contain:style");
        page.Advance(32);
        page.Advance(48);
        Assert.Equal(0, held.CurrentTime);
    }

    // HTML's event loop samples the timelines in a frame (Scroll-driven Animations 1 section 5.1): a script sees them inactive until then.
    [Fact]
    public void AScriptHostsTimelinesAreSampledByItsFrames()
    {
        using var page = InteractivePage.Create("<!DOCTYPE html>" + Head + "#t{animation:grow linear;animation-timeline:scroll()}</style><div id=s><div id=t></div><div style='height:190px'></div></div>",
            new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 800, ViewportHeight = 600, AnimationTime = 0, HostRunsScripts = true });
        Assert.Equal("50px", Width(page));
        PageTimeline timeline = page.GetAnimations()[0].Timeline!;
        Assert.Equal(double.NaN, timeline.CurrentTime);
        Assert.True(page.NextAnimationFrameTime <= page.AnimationTime);
        page.Advance(16);
        Assert.Equal(0, timeline.CurrentTime);
        Assert.Equal("100px", Width(page));
    }

    // CSS Animations 2 section 2: a timeline a script set, the document's included, stays when animation-timeline changes.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AScriptsTimelineOutlastsAStyleChange(bool documentTimeline)
    {
        MutableDocument document = MutableDocument.Parse(Head +
            "#s{scroll-timeline:--x}main{timeline-scope:--x}#t{animation:grow 1000s linear;animation-timeline:--x}</style><div id=s><div id=t></div><div style='height:190px'></div></div>");
        using var page = InteractivePage.Create(document,
            new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 800, ViewportHeight = 600, AnimationTime = 0 });
        page.Advance(16);
        page.ScrollElementTo(page.Page.Document.GetElementById("s"), 0, 20);
        page.Advance(32);
        Assert.Equal("120px", Width(page));
        PageAnimation animation = page.GetAnimations()[0];
        if (documentTimeline)
        {
            animation.Timeline = page.DocumentTimeline;
        }
        else
        {
            animation.ClearTimeline();
        }

        page.Advance(48);
        Assert.Equal(120, double.Parse(Width(page)[..^2], System.Globalization.CultureInfo.InvariantCulture), 1.0);
        MutableNode t = document.DocumentElement.FirstChild.NextSibling.FirstChild.FirstChild;
        t.SetAttribute("style", "animation-timeline:--other");
        page.Advance(64);
        page.Advance(80);
        Assert.Equal(120, double.Parse(Width(page)[..^2], System.Globalization.CultureInfo.InvariantCulture), 1.0);
    }

    // A range of no length puts its keyframes nowhere, which is told apart from a place that is not known yet.
    [Theory]
    [InlineData("contain 50% contain 50%", true)]
    [InlineData("contain 0% contain 100%", false)]
    public void KeyframesOfAnEmptyAttachmentRangeSaySo(string range, bool empty)
    {
        using var page = Page($"@keyframes r{{cover 0%{{width:10px}}cover 100%{{width:20px}}}}#t{{height:50px;animation:r linear both;animation-timeline:view();animation-range:{range}}}",
            "<div id=s><div style='height:200px'></div><div id=t></div><div style='height:400px'></div></div>");
        Scroll(page, 150);
        AnimationKeyframe frame = page.GetAnimations()[0].GetKeyframes().First(k => k.TimelineOffset is not null);
        Assert.Equal(empty, frame.IsAttachmentRangeEmpty);
        Assert.Equal(empty, double.IsNaN(frame.ComputedOffset));
    }

    private static AnimationKeyframe Frame(string width)
    {
        var frame = new AnimationKeyframe();
        frame.Set("width", width);
        return frame;
    }

    // Web Animations 2, "at progress timeline boundary": the end of an effect counts as inside it only where the scroll can go no further in
    // the direction of playback.
    [Theory]
    [InlineData(300, "60px")]
    [InlineData(0, "50px")]
    public void AnEffectThatEndsAtTheTimelineIsOverAtTheStartOfTheScrollRangeOnly(double scroll, string width)
    {
        // One subject at the top of the scroller, one at the bottom: each ends its contain range at that end of the scroll range.
        using var page = Page("#t,#e{animation:grow linear;animation-timeline:view();animation-range:contain;height:50px}" +
            "@keyframes grow{from{width:50px}to{width:60px}}",
            scroll == 0 ? "<div id=s><div id=t></div><div style='height:300px'></div></div>" : "<div id=s><div style='height:300px'></div><div id=t></div><div style='height:50px'></div></div>");
        Scroll(page, scroll == 0 ? 0 : 300);
        Assert.Equal(width, Width(page));
    }

    // Web Animations 2, "normalize specified timing": an endless iteration fills the range like an automatic one.
    [Fact]
    public void AnInfiniteDurationFillsTheTimeline()
    {
        using var page = Page("", "<div id=s><div id=t></div><div style='height:190px'></div></div>");
        PageTimeline timeline = page.CreateScrollTimeline(page.Page.Document.GetElementById("s"));
        PageAnimation a = page.Animate(page.Page.Document.GetElementById("t"), [], new AnimationTiming { Duration = double.PositiveInfinity }, timeline: timeline);
        page.Advance(32);
        Assert.Equal(100, a.GetComputedTiming().Duration);
    }

    // A scroll position set before play is the one the animation is ready with, also when no frame comes between the two.
    [Fact]
    public void PlayAtTheEndOfAFrameReadsTheTimelineAsScrolled()
    {
        using var page = Page("", "<div id=s><div id=t></div><div style='height:190px'></div></div>");
        PageTimeline timeline = page.CreateScrollTimeline(page.Page.Document.GetElementById("s"));
        PageAnimation a = page.Animate(page.Page.Document.GetElementById("t"), [], new AnimationTiming { Duration = 1000 }, timeline: timeline);
        page.Advance(32);
        a.Cancel();
        page.ScrollElementTo(page.Page.Document.GetElementById("s"), 0, 50);
        a.Play();
        page.StartPendingAnimations();
        Assert.False(a.Pending);
        Assert.Equal(50, a.CurrentTime);
    }

    // CSSOM View: a box that stops being a scroll container reads 0 and has its position again once it is one.
    [Fact]
    public void AScrollPositionOutlastsOverflowVisible()
    {
        MutableDocument document = MutableDocument.Parse(Head + "</style><div id=s><div style='height:300px'></div></div>");
        using var page = InteractivePage.Create(document, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 800, ViewportHeight = 600, AnimationTime = 0 });
        page.Advance(16);
        MutableNode s = document.GetElementById("s");
        page.ScrollElementTo(page.Page.Document.GetElementById("s"), 0, 80);
        s.SetAttribute("style", "overflow:visible");
        page.Advance(32);
        Assert.Equal(0, page.Layout.ScrollTop(s));
        s.SetAttribute("style", "");
        page.Advance(48);
        Assert.Equal(80, page.Layout.ScrollTop(s));
    }
}

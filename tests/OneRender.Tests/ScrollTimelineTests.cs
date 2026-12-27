using OneRender.Image;
using OneRender.Interaction;
using OneRender.Style;
using RecursiveAI.OneHtml;

namespace OneRender.Tests;

// Scroll-driven Animations 1: CSS animations on scroll and view progress timelines.
public class ScrollTimelineTests
{
    private const string Head = "<style>body{margin:0}@keyframes grow{from{width:100px}to{width:200px}}" +
        "#s{overflow:hidden;width:200px;height:100px;position:relative}#t{height:10px;width:50px}";

    private static InteractivePage Page(string css, string body)
    {
        var page = InteractivePage.Create("<!DOCTYPE html>" + Head + css + "</style>" + body,
            new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 800, ViewportHeight = 600, AnimationTime = 0 });
        page.Advance(16);
        return page;
    }

    private static string Width(InteractivePage page, string id = "t") =>
        ComputedStyleSerializer.Get(page.Page.Styled.FindBySource(page.Page.Document.GetElementById(id).Index), "width")!;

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
}

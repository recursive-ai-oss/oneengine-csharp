using System;
using System.Linq;
using OneRender.Image;
using OneRender.Interaction;
using OneRender.Style;
using RecursiveAI.OneEngine.Layout;
using RecursiveAI.OneHtml;

namespace OneRender.Tests;

// Scroll-driven Animations 1: keyframes written on a named range of a timeline.
public class RangeKeyframeTests
{
    // The subject's cover range runs from 100px to 220px of scroll, its entry range to 120px and its exit range from 200px.
    private static InteractivePage Page(string css) => InteractivePage.Create(
        "<!DOCTYPE html><style>body{margin:0}#s{overflow:hidden;width:200px;height:100px}.sp{height:200px}#v{height:20px;width:20px}" + css
        + "</style><div id=s><div class=sp></div><div id=v></div><div class=sp></div></div>",
        new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 800, ViewportHeight = 600, AnimationTime = 0 });

    private static double Opacity(InteractivePage page, double y)
    {
        page.ScrollElementTo(page.Page.Document.GetElementById("s"), 0, y);
        for (int i = 0; i < 3; i++)
        {
            page.Advance(page.AnimationTime + 16);
        }

        return double.Parse(ComputedStyleSerializer.Get(page.Page.Styled.FindBySource(page.Page.Document.GetElementById("v").Index), "opacity")!, System.Globalization.CultureInfo.InvariantCulture);
    }

    private const string EntryAndExit = "@keyframes k{entry 0%,exit 100%{opacity:0}entry 100%,exit 0%{opacity:1}}#v{animation:k linear both;animation-timeline:view()}";

    [Fact]
    public void KeyframesSitWhereTheTimelinePutsTheirRange()
    {
        using var page = Page(EntryAndExit);
        Assert.Equal(0.5, Opacity(page, 110), 0.01);
        Assert.Equal(1, Opacity(page, 160), 0.01);
        Assert.Equal(0.5, Opacity(page, 210), 0.01);

        // A change of layout moves them.
        page.SetAttribute(page.Page.Document.GetElementById("v"), "style", "height:40px");
        Assert.Equal(0.5, Opacity(page, 120), 0.01);
    }

    [Fact]
    public void GetKeyframesReportsRangesAfterThePlainKeyframes()
    {
        using var page = Page("@keyframes k{cover 100%{width:40px}cover 0%{width:30px}50%{opacity:.5}}#v{animation:k linear both;animation-timeline:view()}");
        Opacity(page, 160);
        var frames = Assert.Single(page.GetAnimations()).GetKeyframes();
        Assert.Equal([null, "cover 0%", "cover 100%"], frames.Where(f => f.TimelineOffset is not null || f.Offset == 0.5).Select(f => f.TimelineOffset));
        Assert.Equal([0.5, 0, 1], frames.Where(f => f.TimelineOffset is not null || f.Offset == 0.5).Select(f => f.ComputedOffset));
    }

    [Fact]
    public void WithoutATimelineRangeKeyframesAreLeftOut()
    {
        using var page = Page("@keyframes k{cover 0%{opacity:0}cover 100%{opacity:.2}}#v{animation:k 1s linear both}");
        page.Advance(500);
        Assert.Equal(1, Opacity(page, 0), 0.01);
        Assert.All(Assert.Single(page.GetAnimations()).GetKeyframes(), f => Assert.True(double.IsNaN(f.ComputedOffset)));
    }

    [Fact]
    public void AHostDrivenAnimationHasItsRangeKeyframesPlaced()
    {
        using var page = Page("");
        var target = page.Page.Document.GetElementById("v");
        PageAnimation animation = page.Animate(target, [new AnimationKeyframe { TimelineOffset = "cover 0%" }.Set("opacity", "0"), new AnimationKeyframe { TimelineOffset = "cover 100%" }.Set("opacity", "0.4")],
            new AnimationTiming { Duration = 1000, Fill = AnimationFill.Both });
        animation.Pause();
        animation.CurrentTime = 500;
        Assert.Equal(1, Opacity(page, 0), 0.01);
        animation.PlaceTimelineKeyframes(page.CreateViewTimeline(target), 0, 100);
        Assert.Equal(0.2, Opacity(page, 0), 0.01);
        animation.PlaceTimelineKeyframes(null, 0, 100);
        Assert.Equal(1, Opacity(page, 0), 0.01);
    }

    [Fact]
    public void ScriptKeyframesTakeTimelineOffsets()
    {
        using var page = Page("");
        var target = page.Page.Document.GetElementById("v");
        PageAnimation animation = page.Animate(target, [new AnimationKeyframe { TimelineOffset = "entry 0%" }.Set("opacity", "0"), new AnimationKeyframe { TimelineOffset = "entry 100%" }.Set("opacity", "1")],
            new AnimationTiming { Fill = AnimationFill.Both });
        animation.Timeline = page.CreateViewTimeline(target, TimelineAxis.Block, "auto");
        Assert.Equal(0.5, Opacity(page, 110), 0.01);
        Assert.Equal(["entry 0%", "entry 100%"], animation.GetKeyframes().Select(f => f.TimelineOffset));
        Assert.True(page.CreateViewTimeline(target).TryGetRange("entry", out double start, out double end));
        Assert.Equal(100, start, 0.001);
        Assert.Equal(120, end, 0.001);
        Assert.Throws<ArgumentException>(() => page.Animate(target, [new AnimationKeyframe { TimelineOffset = "entry" }.Set("opacity", "0")], new AnimationTiming()));
    }

    [Fact]
    public void ANewAnimationKnowsWhereItsRangeKeyframesAreBeforeAFrame()
    {
        using var page = Page("");
        var target = page.Page.Document.GetElementById("v");
        PageAnimation animation = page.Animate(target, [new AnimationKeyframe { TimelineOffset = "entry 0%" }.Set("opacity", "0"), new AnimationKeyframe { TimelineOffset = "entry 100%" }.Set("opacity", "1")],
            new AnimationTiming { Fill = AnimationFill.Both }, timeline: page.CreateViewTimeline(target));
        Assert.All(animation.GetKeyframes(), f => Assert.False(double.IsNaN(f.ComputedOffset)));
    }

    [Fact]
    public void ReplacedKeyframesKnowWhereTheyAreBeforeAFrame()
    {
        using var page = Page("");
        var target = page.Page.Document.GetElementById("v");
        PageAnimation animation = page.Animate(target, [new AnimationKeyframe { TimelineOffset = "contain 25%" }.Set("opacity", "0")],
            new AnimationTiming { Fill = AnimationFill.Both }, timeline: page.CreateViewTimeline(target));
        animation.RangeStart = "contain 0%";
        animation.RangeEnd = "contain 100%";
        Opacity(page, 160);
        animation.SetKeyframes([new AnimationKeyframe { TimelineOffset = "cover 0%" }.Set("opacity", "0"), new AnimationKeyframe { TimelineOffset = "cover 100%" }.Set("opacity", "1")]);

        // Cover reaches beyond contain at both ends.
        double[] offsets = animation.GetKeyframes().Select(f => f.ComputedOffset).ToArray();
        Assert.True(offsets[0] < 0 && offsets[1] > 1, string.Join(' ', offsets));
    }

    [Fact]
    public void GetKeyframesReportsNoMoreRangeKeyframesThanAreAnimated()
    {
        var rule = new System.Text.StringBuilder("@keyframes k{");
        for (int i = 0; i < 1500; i++)
        {
            rule.Append("cover ").Append(i).Append("%{opacity:0}");
        }

        using var page = Page(rule.Append("}#v{animation:k linear both;animation-timeline:view()}").ToString());
        Opacity(page, 160);
        Assert.Equal(1024, Assert.Single(page.GetAnimations()).GetKeyframes().Count(f => f.TimelineOffset is not null));
    }

    // The page is styled a second time for its timelines, and keeps what was measured of its containers.
    [Fact]
    public void APageWithAContainerAndAProgressTimelineSettles()
    {
        using var page = Page(".sp{container-type:inline-size}@keyframes k{from,to{opacity:.5;width:30px}}#v{animation:k linear;animation-timeline:view()}");
        Assert.Equal(0.5, Opacity(page, 160), 0.01);
    }

    // The keyframes' places move only when the timeline does; a frame that only scrolls them along allocates nothing.
    [Fact]
    public void ScrolledFramesWithRangeKeyframesAllocateNothing()
    {
        using var page = Page(EntryAndExit);
        var scroller = page.Page.Document.GetElementById("s");
        Frames();
        Frames();

        long allocated = 0;
        for (int i = 0; i < 5; i++)
        {
            allocated += Frames();
        }

        Assert.Equal(0, allocated);

        long Frames()
        {
            long total = 0;
            for (int y = 100; y < 220; y += 10)
            {
                page.ScrollElementTo(scroller, 0, y);
                long before = GC.GetAllocatedBytesForCurrentThread();
                page.Advance(page.AnimationTime + 16);
                total += GC.GetAllocatedBytesForCurrentThread() - before;
            }

            return total;
        }
    }
}

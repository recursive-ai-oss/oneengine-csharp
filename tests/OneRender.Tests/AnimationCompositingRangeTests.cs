using OneRender.Interaction;
using Xunit;

namespace OneRender.Tests;

/// <summary>Values and times that are clamped only where the specifications clamp them.</summary>
public class AnimationCompositingRangeTests
{
    private static InteractivePage Page(string css)
    {
        InteractivePage p = Ix.Page("<div id=a>a</div>", extraStyle: css);
        p.Advance(0);
        return p;
    }

    private static string Value(InteractivePage p, string property) => p.GetResolvedValue(Ix.Id(p, "a"), property)!;

    // Web Animations 1 section 5.4: what one effect arrives at is composited as it is; only the result of all of them is clamped.
    [Theory]
    [InlineData("-1", "1", "0")]
    [InlineData("2", "-1", "1")]
    [InlineData("2", "2", "1")]
    public void OpacityIsClampedAfterCompositing(string under, string added, string expected)
    {
        InteractivePage p = Page("@keyframes u{from,to{opacity:" + under + "}}@keyframes o{from,to{opacity:" + added + "}}" +
            "#a{animation:u 1s both,o 1s both;animation-composition:replace,add}");
        p.Advance(500);
        Assert.Equal(expected, Value(p, "opacity"));
    }

    [Fact]
    public void AnInfiniteDurationFromScriptStaysInfinite()
    {
        InteractivePage p = Page(string.Empty);
        PageAnimation a = p.Animate(Ix.Id(p, "a"), [new AnimationKeyframe().Set("opacity", "0"), new AnimationKeyframe().Set("opacity", "1")],
            new AnimationTiming { Duration = double.PositiveInfinity, Iterations = 3 });
        p.Advance(100);
        p.Advance(5000);
        ComputedAnimationTiming t = a.GetComputedTiming();
        Assert.Equal(double.PositiveInfinity, t.Duration);
        Assert.Equal(double.PositiveInfinity, t.ActiveDuration);
        Assert.Equal(0, t.Progress);
        Assert.Equal(0, t.CurrentIteration);
        Assert.Equal(AnimationPlayState.Running, a.PlayState);
        Assert.Equal("0", Value(p, "opacity"));
    }
}

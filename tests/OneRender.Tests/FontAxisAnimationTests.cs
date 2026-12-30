using OneRender.Image;
using OneRender.Interaction;
using OneRender.TestSupport;
using Xunit;

namespace OneRender.Tests;

/// <summary>Animated font properties (CSS Fonts 4): variation settings interpolate axis by axis, and an oblique angle stays within a right angle.</summary>
public class FontAxisAnimationTests
{
    // The computed value half way through an animation whose easing holds its progress at the given point.
    private static string? At(string property, string from, string to, string progress)
    {
        InteractivePage p = InteractivePage.Create(
            $"<style>@keyframes k{{from{{{property}:{from}}}to{{{property}:{to}}}}} #t{{animation:k 100s linear({progress},{progress}) -50s paused}}</style><div id=t>x</div>",
            new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 200, ViewportHeight = 100 });
        return p.GetResolvedValue(Ix.Id(p, "t"), property);
    }

    [Theory]
    [InlineData("\"wght\" 10, \"wdth\" 100", "\"wdth\" 200, \"wght\" 20", "-0.5", "\"wdth\" 50, \"wght\" 5")]
    [InlineData("\"wght\" 10", "\"wdth\" 20", "0.4", "\"wght\" 10")]
    public void VariationSettingsInterpolateWhenTheyNameTheSameAxes(string from, string to, string progress, string expected) =>
        Assert.Equal(expected, At("font-variation-settings", from, to, progress));

    [Fact]
    public void AnExtrapolatedSizeAdjustStopsAtZeroNotNone() => Assert.Equal("0", At("font-size-adjust", "0.5", "2", "-2"));

    [Fact]
    public void AnExtrapolatedObliqueAngleStopsAtARightAngle() =>
        Assert.Equal("oblique -90deg", At("font-style", "oblique -90deg", "oblique 90deg", "-2"));
}

using OneRender.Image;
using OneRender.Interaction;
using Xunit;

namespace OneRender.Tests;

/// <summary>Properties that boxes do not draw still animate for <c>getComputedStyle()</c> (Web Animations 1 §5.2).</summary>
public class ScriptTextPropertyAnimationTests
{
    private static string? HalfWay(string property, string from, string to)
    {
        string html = Ix.Head.Replace("</style>", "#box{font-size:20px}</style>", StringComparison.Ordinal) + "<div id=box></div></body></html>";
        var p = InteractivePage.Create(html, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300, AnimationTime = 0 });
        PageAnimation a = p.Animate(Ix.Id(p, "box"),
            [new AnimationKeyframe().Set(property, from), new AnimationKeyframe().Set(property, to)],
            new AnimationTiming { Duration = 1000, Fill = AnimationFill.Both });
        p.Advance(10);
        a.Pause();
        p.Advance(20);
        a.CurrentTime = 500;
        return p.GetAnimatedValue(Ix.Id(p, "box"), property);
    }

    [Theory]
    [InlineData("baseline-shift", "3em", "5em", "80px")]
    [InlineData("stroke-dasharray", "1em 2em", "1em 2em", "20px, 40px")]
    [InlineData("dynamic-range-limit", "no-limit", "standard", "dynamic-range-limit-mix(standard 50%, no-limit 50%)")]
    [InlineData("text-size-adjust", "100%", "60%", "80%")]
    [InlineData("d", "path(\"M 0 0 H 100\")", "path(\"M 0 0 H 200\")", "path(\"M 0 0 H 150\")")]
    [InlineData("scrollbar-color", "black white", "white black", "rgb(128, 128, 128) rgb(128, 128, 128)")]
    public void HalfWayBetweenTheKeyframes(string property, string from, string to, string expected) =>
        Assert.Equal(expected, HalfWay(property, from, to));
}

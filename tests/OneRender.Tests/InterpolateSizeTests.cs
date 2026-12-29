using OneRender.Image;
using System;
using OneRender.Interaction;
using Xunit;

namespace OneRender.Tests;

/// <summary><c>interpolate-size</c> and animating <c>calc-size()</c>, CSS Values 5.</summary>
public class InterpolateSizeTests
{
    private static string? Height(string from, string to, double time, string css = "", AnimationComposite composite = AnimationComposite.Replace, string property = "height")
    {
        string style = "#box{width:100px}#in{height:60px}" + css + "</style>";
        string html = Ix.Head.Replace("</style>", style, StringComparison.Ordinal) + "<div id=box><div id=in></div></div></body></html>";
        var p = InteractivePage.Create(html, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300, AnimationTime = 0 });
        PageAnimation a = p.Animate(Ix.Id(p, "box"),
            [new AnimationKeyframe { Composite = composite }.Set(property, from), new AnimationKeyframe { Composite = composite }.Set(property, to)],
            new AnimationTiming { Duration = 1000, Fill = AnimationFill.Both });
        a.Pause();
        a.CurrentTime = time;
        return p.GetResolvedValue(Ix.Id(p, "box"), property);
    }

    private const string Keywords = "#box{interpolate-size:allow-keywords}";

    [Theory]
    [InlineData("auto", "10px", 500, Keywords, "35px")]
    [InlineData("min-content", "100px", 250, Keywords, "70px")]
    [InlineData("auto", "10px", 400, "", "60px")]
    [InlineData("auto", "10px", 600, "", "10px")]
    [InlineData("calc-size(auto, size)", "calc-size(auto, size * 2)", 250, "", "75px")]
    [InlineData("calc-size(auto, size)", "20px", 500, "", "40px")]
    [InlineData("calc-size(any, 20px)", "calc-size(max-content, size)", 500, "", "40px")]
    [InlineData("calc-size(10px, size * 2)", "40px", 500, "", "30px")]
    public void SizesInterpolate(string from, string to, double time, string css, string expected) => Assert.Equal(expected, Height(from, to, time, css));

    [Fact]
    public void TheComputedValueIsACalcSizeOverTheSharedBasis()
    {
        // Easing that runs backwards takes the progress below 0.
        string html = Ix.Head.Replace("</style>", "#box{interpolate-size:allow-keywords}</style>", StringComparison.Ordinal) + "<div id=box></div></body></html>";
        var p = InteractivePage.Create(html, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300, AnimationTime = 0 });
        PageAnimation a = p.Animate(Ix.Id(p, "box"), [new AnimationKeyframe().Set("min-height", "auto"), new AnimationKeyframe().Set("min-height", "20px")],
            new AnimationTiming { Duration = 1000, Fill = AnimationFill.Both, Easing = "cubic-bezier(0.5, -1, 0.5, 2)" });
        a.Pause();
        a.CurrentTime = 200;
        string? value = p.GetResolvedValue(Ix.Id(p, "box"), "min-height");
        Assert.StartsWith("calc-size(auto, -", value, StringComparison.Ordinal);
        Assert.Contains("px + (1.", value, StringComparison.Ordinal);
        Assert.EndsWith(" * size))", value, StringComparison.Ordinal);
    }

    [Fact]
    public void Inherits()
    {
        var p = InteractivePage.Create("<style>html{interpolate-size:allow-keywords}</style><div id=box></div>", new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300, AnimationTime = 0 });
        Assert.Equal("allow-keywords", p.GetResolvedValue(Ix.Id(p, "box"), "interpolate-size"));
    }

    [Fact]
    public void KeywordsAddToLengths() =>
        Assert.Equal("160px", Height("100px", "100px", 500, Keywords + "#box{height:max-content}", AnimationComposite.Add));
}

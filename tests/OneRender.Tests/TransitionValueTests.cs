using OneRender.Image;
using OneRender.Interaction;
using Xunit;

namespace OneRender.Tests;

/// <summary>Values a transition shows half way, read as <c>getComputedStyle()</c> reads them.</summary>
public class TransitionValueTests
{
    private static string? AtHalf(string property, string listed, string from, string to)
    {
        string css = "#a{width:50px;height:50px;" + property + ":" + from + "}#a:hover{" + property + ":" + to + ";transition:" + listed + " 1s -500ms linear}";
        string html = Ix.Head.Replace("</style>", css + "</style>", StringComparison.Ordinal) + "<div id=a></div></body></html>";
        var p = InteractivePage.Create(html, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300, AnimationTime = 0 });
        p.Advance(0);
        p.HandlePointer(Ix.Move(10, 10, 100));
        p.Advance(100);
        return p.GetAnimatedValue(Ix.Id(p, "a"), property);
    }

    [Theory]
    [InlineData("fill", "rgb(255, 255, 0)", "rgb(0, 128, 0)", "rgb(128, 192, 0)")]
    [InlineData("stroke-width", "2px", "6px", "4px")]
    public void AllTakesInThePropertiesNoBoxDraws(string property, string from, string to, string expected) =>
        Assert.Equal(expected, AtHalf(property, "all", from, to));

    [Theory]
    [InlineData("color(srgb 0 0 0)", "rgb(255 255 255)", "oklab(0.5 0 0)")]
    [InlineData("rgb(0, 0, 0)", "rgb(255, 165, 0)", "rgb(128, 83, 0)")]
    public void AColorOutsideTheLegacySyntaxesMixesInOklab(string from, string to, string expected) =>
        Assert.Equal(expected, AtHalf("fill", "fill", from, to));

    [Theory]
    [InlineData("skewY(0deg)", "skewY(60deg)", "matrix(1, 0.57735, 0, 1, 0, 0)")]
    [InlineData("skew(60deg, 0deg)", "skew(0deg, 60deg)", "matrix(1, 0.57735, 0.57735, 1, 0, 0)")]
    public void SkewFunctionsInterpolateTheirAngles(string from, string to, string expected) =>
        Assert.Equal(expected, AtHalf("transform", "transform", from, to));

    // CSS Shapes 2 "Interpolating the shape() Function": a path() mixes with a shape() that has the same commands.
    [Fact]
    public void APathMixesWithAShapeAsAnOffsetPath() =>
        Assert.Equal(
            "shape(from 10px 10px, hline to 15px, vline to -10px, close)",
            AtHalf("offset-path", "offset-path", "shape(from 5px 5px, hline to 5px, vline to -5px, close)", "path('M 15 15 H 25 V -15 Z')"));

    [Fact]
    public void MatricesOfThePlaneMixToAMatrixOfThePlane() =>
        Assert.StartsWith("matrix(", AtHalf("transform", "transform", "skewX(45deg) skewY(45deg)", "skewY(45deg) skewX(45deg)"), StringComparison.Ordinal);

    [Fact]
    public void AnXywhMixesWithAnInsetAsAnOffsetPath() =>
        Assert.Equal("inset(30px calc(50% - 80px) calc(50% - 30px) 30px)", AtHalf("offset-path", "offset-path", "xywh(10px 10px 200px 100px)", "inset(50px)"));

    [Fact]
    public void ATranslateKeepsAZeroPercentage() => Assert.Equal("4px 0%", AtHalf("translate", "translate", "0px 0%", "8px"));

    [Fact]
    public void RotateTakesCalculationsInEveryPart() =>
        Assert.Equal("0.57735 0.57735 0.57735 3deg", AtHalf("rotate", "rotate", "calc(sign(1em - 1px) * 2) calc(sign(1em - 1px) * 2) calc(sign(1em - 1px) * 2) calc(sign(1em - 1px) * 2deg)", "2 2 2 4deg"));
}

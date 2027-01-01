using OneRender.Image;
using Xunit;

namespace OneRender.Tests;

/// <summary>
/// SVG 2 section 13.2: the alpha of a paint and its fill-opacity or stroke-opacity multiply, so half-transparent paint draws the
/// same pixels whichever of the two carries the half, shadows included.
/// </summary>
public class SvgTextShadowAlphaTests
{
    private static byte[] Draw(string paint, string css)
    {
        string html = "<!doctype html><style>svg { font: bold 64px Arial, sans-serif; text-shadow: grey 10px 10px }" + css
            + "</style><svg width=\"240\" height=\"80\"><text x=\"30\" y=\"50\" " + paint + ">Hello</text></svg>";
        return HtmlRender.ToImage(html, new HtmlRenderOptions { Width = 300, Height = 100 }).Pixels.AsSpan().ToArray();
    }

    [Theory]
    [InlineData("fill=\"#FFFF00\" fill-opacity=\"0.5\"", "")]
    [InlineData("fill=\"#FFFF00\" fill-opacity=\"50%\"", "")]
    [InlineData("fill=\"#FFFF00\" style=\"fill-opacity: 0.5\"", "")]
    [InlineData("fill=\"#FFFF00\"", "text { fill-opacity: 0.5 }")]
    public void TranslucentFillAndFillOpacityDrawTheSame(string paint, string css) =>
        Assert.Equal(Draw("fill=\"rgba(255, 255, 0, 0.5)\"", ""), Draw(paint, css));

    [Fact]
    public void TranslucentStrokeAndStrokeOpacityDrawTheSame() =>
        Assert.Equal(
            Draw("fill=\"none\" stroke-width=\"3\" stroke=\"rgba(0, 0, 255, 0.5)\"", ""),
            Draw("fill=\"none\" stroke-width=\"3\" stroke=\"#0000FF\" stroke-opacity=\"0.5\"", ""));
}

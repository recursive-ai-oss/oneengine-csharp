using OneRender.Image;
using Xunit;

namespace OneRender.Tests;

/// <summary>How far an svg element's drawing reaches outside its viewport (CSS Overflow 3 section 3, Overflow 4 section 3.2).</summary>
public sealed class SvgOverflowClipTests
{
    [Theory]
    [InlineData("overflow:clip visible", 100, 150)]
    [InlineData("overflow:visible clip", 150, 100)]
    [InlineData("overflow-clip-margin:10px", 110, 110)]
    [InlineData("overflow:visible;contain:paint;overflow-clip-margin:10px", 110, 110)]
    [InlineData("overflow:visible clip;border-radius:50px", 150, 100)]
    public void TheDrawingStopsAtTheClipEdgeOfEachAxis(string style, int width, int height)
    {
        RgbaImage image = HtmlRender.ToImage("<body style='margin:0'><svg style='display:block;width:100px;height:100px;" + style
            + "'><rect width='150' height='150' fill='#008000'/></svg>", new HtmlRenderOptions { Width = 200, Height = 200 });
        bool Green(int x, int y) => image.Pixels[((y * 200) + x) * 4] < 80;
        Assert.True(Green(0, 0));
        Assert.True(Green(width - 1, height - 1));
        Assert.False(Green(width, 0));
        Assert.False(Green(0, height));
    }

    // SVG 2 section 8.2: the width and height attributes only hint at the box CSS gives the element; without a viewBox nothing scales.
    [Theory]
    [InlineData("")]
    [InlineData(";overflow:visible")]
    public void SizeAttributesThatCssOverridesDoNotScaleTheDrawing(string style)
    {
        RgbaImage image = HtmlRender.ToImage("<body style='margin:0'><svg width='400' height='400' style='display:block;width:200px;height:200px" + style
            + "'><rect width='100' height='100' fill='#008000'/></svg>", new HtmlRenderOptions { Width = 200, Height = 200 });
        bool Green(int x, int y) => image.Pixels[((y * 200) + x) * 4] < 80;
        Assert.True(Green(99, 99));
        Assert.False(Green(100, 0));
        Assert.False(Green(0, 100));
    }
}

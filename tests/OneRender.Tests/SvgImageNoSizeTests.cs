using System.Text;
using OneRender.Image;
using Xunit;

namespace OneRender.Tests;

/// <summary>SVG images that state no size.</summary>
public class SvgImageNoSizeTests
{
    private const string Zero = "<svg xmlns='http://www.w3.org/2000/svg' width='0' height='0'><rect width='50' height='50' fill='#f00'/></svg>";

    [Fact]
    public void ADrawingOfZeroByZeroLoads()
    {
        var store = new ImageStore(_ => Encoding.UTF8.GetBytes(Zero));
        Assert.True(store.TryGetImage("z.svg", out var info));
        Assert.Equal((0d, 0d), ((double)info.Width, (double)info.Height));
    }

    // Chrome 148: the img is 0 by 0 until styled, and a styled size shows what the drawing holds.
    [Theory]
    [InlineData("<img src=z.svg style='display:block;width:100px;height:60px'>")]
    [InlineData("<div style='width:100px;height:60px;background:url(z.svg);background-size:100px 60px'></div>")]
    public void AStyledSizeShowsTheDrawing(string box)
    {
        RgbaImage drawn = HtmlRender.ToImage("<!DOCTYPE html><body style='margin:0'>" + box, new HtmlRenderOptions { Width = 120, Height = 80, BaseUrl = "http://a/", Resources = _ => Encoding.UTF8.GetBytes(Zero) });
        int at = ((20 * drawn.Width) + 20) * 4;
        Assert.True(drawn.Pixels[at] > 192 && drawn.Pixels[at + 1] < 64);
    }
}

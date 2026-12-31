using OneRender.Image;
using OneRender.Layout;
using OneRender.Painting;
using Xunit;

namespace OneRender.Tests;

/// <summary>Content that reaches into the gutter at the start of the viewport is not seen there; the canvas is (CSS Overflow 4 §4).</summary>
public class RootGutterClipTests
{
    [Theory]
    [InlineData(":root{scrollbar-gutter:stable both-edges}")]
    public void ContentIsClippedAtTheStartGutter(string root)
    {
        var options = new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 200, ViewportHeight = 100, Scrollbars = ScrollbarMode.Classic };
        HtmlPage page = HtmlPage.Create("<!DOCTYPE html><style>" + root + "html{background:blue}body{margin:0}"
            + "div{position:absolute;left:-20px;top:20px;width:60px;height:40px;background:green;transform:translateZ(0)}</style><div></div>", options);
        var list = new DisplayList();
        page.Paint(list);
        RgbaImage image = DisplayListRasterizer.Render(list, 200, 100, new RasterOptions { Background = PaintColor.White });
        (int, int, int) Pixel(int x) => (image.Pixels[((40 * 200) + x) * 4], image.Pixels[(((40 * 200) + x) * 4) + 1], image.Pixels[(((40 * 200) + x) * 4) + 2]);

        Assert.Equal((0, 0, 255), Pixel(5));
        Assert.Equal((0, 128, 0), Pixel(25));
    }
}

using OneRender.Image;
using OneRender.Layout;
using OneRender.Painting;
using Xunit;

namespace OneRender.Tests;

/// <summary>The root element's view transition name leaves the page's painting as it is (CSS View Transitions 1 section 2.1).</summary>
public class RootViewTransitionNameTests
{
    [Theory]
    [InlineData("")]
    [InlineData(":root{view-transition-name:root}")]
    public void ABackdropFilterStillReadsTheCanvasUnderTheRoot(string rootRule)
    {
        string html = "<!DOCTYPE html><style>" + rootRule + "body{margin:0}div{width:20px;height:20px;backdrop-filter:invert(1)}</style><div></div>";
        var options = new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 40, ViewportHeight = 40 };
        var list = new DisplayList();
        HtmlPage.Create(html, options).Paint(list, null);

        RgbaImage image = DisplayListRasterizer.Render(list, 40, 40, new RasterOptions { Background = PaintColor.White });

        int at = ((10 * image.Width) + 10) * 4;
        Assert.Equal((0, 0, 0), ((int)image.Pixels[at], (int)image.Pixels[at + 1], (int)image.Pixels[at + 2]));
    }
}

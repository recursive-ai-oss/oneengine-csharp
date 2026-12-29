using System.Text;
using OneRender.Image;
using OneRender.Painting;
using Xunit;

namespace OneRender.Tests;

/// <summary>An SVG used as an image draws the HTML of its foreignObject elements (SVG 2 §13.5) and runs no scripts.</summary>
public class SvgImageForeignObjectTests
{
    [Fact]
    public void ForeignObjectContentOfAnSvgImageIsDrawn()
    {
        const string Svg = "<svg xmlns='http://www.w3.org/2000/svg' width='40' height='40'><foreignObject width='40' height='40'>"
            + "<div xmlns='http://www.w3.org/1999/xhtml' style='width:40px;height:40px;background:#008000'></div></foreignObject></svg>";
        var images = new ImageStore(static _ => null);
        string src = "data:image/svg+xml;base64," + System.Convert.ToBase64String(Encoding.UTF8.GetBytes(Svg));
        HtmlPage page = HtmlPage.Create($"<body style='margin:0'><img src='{src}' style='display:block'>",
            new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 60, ViewportHeight = 60, Images = images, Replaced = images });
        var list = new DisplayList();
        page.Paint(list, null);
        RgbaImage pixels = DisplayListRasterizer.Render(list, 60, 60, new RasterOptions { Images = images });
        Assert.Equal(0, pixels.Pixels[((20 * 60) + 20) * 4]);
        Assert.Equal(128, pixels.Pixels[(((20 * 60) + 20) * 4) + 1]);
    }
}

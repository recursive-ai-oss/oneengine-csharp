using System.Text;
using OneRender.Image;
using OneRender.Painting;
using Xunit;

namespace OneRender.Tests;

/// <summary>SVG 2 section 5.6.1: what a use copies from another file is styled by that file's style sheets, in which the element the fragment
/// names matches :target (Selectors 4 section 9.5).</summary>
public class SvgUseExternalStyleTests
{
    [Theory]
    [InlineData(":target { fill: lime }", true)]
    [InlineData("#other:target { fill: lime }", false)]
    [InlineData("rect { fill: lime }", true)]
    public void TheReferencedFilesSheetStylesTheCopy(string rule, bool lime)
    {
        byte[] file = Encoding.UTF8.GetBytes($"<svg xmlns='http://www.w3.org/2000/svg'><style>{rule}</style><rect id='r' width='100' height='100'/></svg>");
        var images = new ImageStore(address => address.EndsWith("s.svg", System.StringComparison.Ordinal) ? file : null);
        HtmlPage page = HtmlPage.Create(
            "<body style='margin:0'><svg width='100' height='100' style='display:block'><use href='s.svg#r'/></svg>",
            new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 100, ViewportHeight = 100, Images = images, Replaced = images, Scrollbars = OneRender.Layout.ScrollbarMode.Hidden });
        var list = new DisplayList();
        page.Paint(list, null);
        byte[] pixels = DisplayListRasterizer.Render(list, 100, 100, new RasterOptions { Background = PaintColor.White, Images = images }).Pixels;
        int at = ((50 * 100) + 50) * 4;
        Assert.Equal(lime ? (0, 255, 0) : (0, 0, 0), (pixels[at], pixels[at + 1], pixels[at + 2]));
    }
}

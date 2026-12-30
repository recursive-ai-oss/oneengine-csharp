using OneRender.Image;
using Xunit;

namespace OneRender.Tests;

/// <summary>Presentation attributes of an inline svg and the natural size of an svg image.</summary>
public class InlineSvgAttributeTests
{
    private static (int R, int G, int B) Pixel(string body, int x, int y)
    {
        RgbaImage img = HtmlRender.ToImage("<!DOCTYPE html><style>circle{--radius:18}</style><body style='margin:0'>" + body,
            new HtmlRenderOptions { Width = 40, Height = 40 });
        int o = ((y * img.Width) + x) * 4;
        return (img.Pixels[o], img.Pixels[o + 1], img.Pixels[o + 2]);
    }

    // SVG 2 section 6.1: a presentation attribute is a declaration of its property, so var() reads the element's custom properties.
    [Theory]
    [InlineData("var(--radius)")]
    [InlineData("var(--missing, 18px)")]
    public void VarInAGeometryAttributeIsSubstituted(string r) =>
        Assert.Equal((0, 128, 0), Pixel("<svg width=40 height=40><circle cx=20 cy=20 r='" + r + "' fill=green /></svg>", 5, 20));

    [Theory]
    [InlineData("width='0' height='0'", 255)]
    [InlineData("width='40' height='40'", 0)]
    public void AnSvgImageOfNoSizeShowsNothing(string size, int red)
    {
        string image = "data:image/svg+xml,<svg xmlns='http://www.w3.org/2000/svg' " + size + "><rect width='300' height='150'/></svg>";
        Assert.Equal(red, Pixel("<div style=\"width:40px;height:40px;background:url(&quot;" + image.Replace("'", "&#39;") + "&quot;) no-repeat\"></div>", 20, 20).R);
    }
}

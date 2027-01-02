using OneRender.Image;
using OneRender.Layout;
using Xunit;

namespace OneRender.Tests;

/// <summary>A foreignObject's mask-origin: view-box is its svg's viewport (SVG 2 section 13.5), not its own box.</summary>
public class MaskForeignViewBoxTests
{
    [Fact]
    public void TheMaskStartsAtTheViewportsCorner()
    {
        const string html = "<!DOCTYPE html><style>body{margin:0;background:#fff}svg{display:block}"
            + "foreignObject{mask-image:linear-gradient(blue,blue);mask-size:100px 100px;mask-repeat:no-repeat;mask-origin:view-box;mask-clip:no-clip;overflow:visible}"
            + "div{background:green;position:absolute;left:-50px;top:-20px;width:150px;height:150px}</style>"
            + "<svg width=200 height=200><foreignObject x=50 y=20 width=50 height=100><div></div></foreignObject></svg>";
        RgbaImage img = HtmlRender.ToImage(html, new HtmlRenderOptions { Width = 200, Height = 200 });
        Assert.Equal(0, img.Pixels[(((5 * img.Width) + 5) * 4) + 0]);
        Assert.Equal(255, img.Pixels[(((110 * img.Width) + 110) * 4) + 0]);
        Assert.Equal(0, img.Pixels[(((95 * img.Width) + 95) * 4) + 0]);
    }

    // CSS Masking 1 section 5: the clip-path of a group holds for the HTML in it, in the group's user space.
    [Theory]
    [InlineData("10,10 60,10 60,60 10,60", 40, true)]
    [InlineData("10,10 60,10 60,60 10,60", 140, false)]
    [InlineData("10,10 60,60", 40, false)]
    public void AGroupsClipPathHoldsForTheObjectInIt(string points, int at, bool shown)
    {
        string html = "<!DOCTYPE html><style>body{margin:0;background:#fff}svg{display:block}div{background:green;width:100px;height:100px}</style>"
            + "<svg width=200 height=200><clipPath id=c><polygon points='" + points + "'/></clipPath>"
            + "<g clip-path='url(#c)' transform='scale(2)'><foreignObject width=100 height=100><div></div></foreignObject></g></svg>";
        RgbaImage img = HtmlRender.ToImage(html, new HtmlRenderOptions { Width = 200, Height = 200 });
        Assert.Equal(shown ? 0 : 255, img.Pixels[(((at * img.Width) + at) * 4) + 0]);
    }
}

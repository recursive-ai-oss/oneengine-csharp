using OneRender.Image;
using Xunit;

namespace OneRender.Tests;

/// <summary>A shaped clip applies to what its element draws as a whole, and a background clipped to text keeps the glyphs' edges.</summary>
public class ClipEdgeGroupTests
{
    private static byte[] Pixels(string style, string body) => HtmlRender.ToImage(
        "<!DOCTYPE html><style>body{margin:8px;background:#fff}" + style + "</style>" + body,
        new HtmlRenderOptions { Width = 240, Height = 160 }).Pixels[..];

    [Fact]
    public void ABorderUnderTheContentDoesNotShowThroughTheClipEdge()
    {
        const string Body = "<div id=a><div></div></div>";
        const string Child = "#a div{width:116px;height:116px;margin:-8px;background:green}#a{width:100px;height:100px;clip-path:padding-box;border-radius:58px;";

        // The child covers the red border, so nothing of it may show along the curve.
        Assert.Equal(Pixels(Child + "border:8px solid green}", Body), Pixels(Child + "border:8px solid red}", Body));
    }

    [Fact]
    public void ABackgroundClippedToTextKeepsGlyphsThatReachPastTheBox()
    {
        const string Div = "div{font:100px sans-serif;line-height:1;width:max-content;letter-spacing:-1.5px;";

        // The negative spacing ends the box before the last glyph does.
        byte[] clipped = Pixels(Div + "background:linear-gradient(green,green);background-clip:text;color:transparent}", "<div>WW</div>");
        byte[] text = Pixels(Div + "color:green}", "<div>WW</div>");
        Assert.Equal(Ink(text), Ink(clipped));
    }

    // The rightmost column with anything drawn in it.
    private static int Ink(byte[] pixels)
    {
        int right = -1;
        for (int i = 0; i < pixels.Length; i += 4)
        {
            if (pixels[i] < 250)
            {
                right = Math.Max(right, i / 4 % 240);
            }
        }

        return right;
    }
}

using OneRender.Image;
using Xunit;

namespace OneRender.Tests;

/// <summary>Break 3 section 5.4: a sliced box has no rounded corners where a column break cut it, in its clip as in its background.</summary>
public class ColumnsClipRadiusTests
{
    [Theory]
    [InlineData("horizontal-tb", 132, 2, 188, 117)]
    [InlineData("vertical-lr", 2, 132, 117, 188)]
    [InlineData("vertical-rl", 2, 132, 117, 188)]
    public void TheClipOfAMiddlePieceIsSquare(string mode, int x, int y, int x2, int y2)
    {
        bool upright = mode != "horizontal-tb";
        RgbaImage drawn = HtmlRender.ToImage(
            "<!DOCTYPE html><html><body style='margin:0'><div style='columns:3;column-fill:auto;column-gap:10px;inline-size:320px;block-size:120px;writing-mode:" + mode
            + "'><div style='block-size:300px;border:20px solid blue;border-radius:50px;overflow:clip;background:red'><div style='block-size:300px;background:#ff0'></div></div></div></body></html>",
            new HtmlRenderOptions { Width = upright ? 120 : 320, Height = upright ? 320 : 120 });
        byte[] yellow = [255, 255, 0, 255];
        Assert.Equal(yellow, drawn.Pixels.AsSpan(((y * drawn.Width) + x) * 4, 4).ToArray());
        Assert.Equal(yellow, drawn.Pixels.AsSpan(((y2 * drawn.Width) + x2) * 4, 4).ToArray());
    }
}

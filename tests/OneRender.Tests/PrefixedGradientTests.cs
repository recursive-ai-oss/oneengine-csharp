using OneRender.Image;
using Xunit;

namespace OneRender.Tests;

/// <summary>-webkit-linear-gradient() (Compatibility Standard): the direction names the start side, and angles turn counterclockwise from "right".</summary>
public class PrefixedGradientTests
{
    private static (int R, int B) At(string image, int x, int y)
    {
        RgbaImage img = HtmlRender.ToImage(
            "<!DOCTYPE html><html><body style='margin:0'><div style='width:40px;height:40px;background-image:" + image + "'></div>",
            new HtmlRenderOptions { Width = 64, Height = 64 });
        int o = ((y * img.Width) + x) * 4;
        return (img.Pixels[o], img.Pixels[o + 2]);
    }

    [Theory]
    [InlineData("-webkit-linear-gradient(left, red, blue)", 1, 20, 38, 20)]
    [InlineData("-webkit-linear-gradient(0deg, red, blue)", 1, 20, 38, 20)]
    [InlineData("-webkit-linear-gradient(90deg, red, blue)", 20, 38, 20, 1)]
    [InlineData("-webkit-linear-gradient(top left, red, blue)", 1, 1, 38, 38)]
    [InlineData("-webkit-linear-gradient(red, blue)", 20, 1, 20, 38)]
    [InlineData("-webkit-repeating-linear-gradient(bottom, red, blue 40px)", 20, 38, 20, 1)]
    public void RunsFromRedToBlue(string image, int redX, int redY, int blueX, int blueY)
    {
        (int r, int b) = At(image, redX, redY);
        Assert.True(r > 220 && b < 35, "start is " + r + "," + b);
        (r, b) = At(image, blueX, blueY);
        Assert.True(b > 220 && r < 35, "end is " + r + "," + b);
    }

    [Theory]
    [InlineData("-webkit-linear-gradient(to right, red, blue)")]
    [InlineData("-webkit-linear-gradient(left left left, red, blue)")]
    public void UnprefixedSyntaxIsInvalid(string image) => Assert.Equal((255, 255), At(image, 1, 20));
}

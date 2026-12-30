using OneRender.Image;
using Xunit;

namespace OneRender.Tests;

/// <summary>A repeating gradient whose stops all coincide paints the last color (css-images normalization reftests).</summary>
public class GradientCoincidingStopsTests
{
    [Theory]
    [InlineData("repeating-linear-gradient(red 50%, blue 50%)")]
    [InlineData("repeating-radial-gradient(red 50%, blue 50%)")]
    [InlineData("repeating-radial-gradient(50px, red 1000%, blue 1000%)")]
    [InlineData("repeating-conic-gradient(red 50%, blue 50%)")]
    public void PaintsTheLastColor(string image)
    {
        RgbaImage img = HtmlRender.ToImage(
            "<!DOCTYPE html><html><body style='margin:0'><div style='width:40px;height:40px;background-image:" + image + "'></div>",
            new HtmlRenderOptions { Width = 64, Height = 64 });
        foreach ((int x, int y) in new[] { (1, 1), (20, 20), (38, 38) })
        {
            int o = ((y * img.Width) + x) * 4;
            Assert.Equal((0, 0, 255), ((int)img.Pixels[o], (int)img.Pixels[o + 1], (int)img.Pixels[o + 2]));
        }
    }
}

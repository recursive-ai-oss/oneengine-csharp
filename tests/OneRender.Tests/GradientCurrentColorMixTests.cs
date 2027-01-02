using OneRender.Image;
using Xunit;

namespace OneRender.Tests;

/// <summary>A gradient stop mixed with <c>currentcolor</c> paints like the same mix written out.</summary>
public class GradientCurrentColorMixTests
{
    [Theory]
    [InlineData("color-mix(in srgb, currentColor, blue)", "color-mix(in srgb, green, blue)")]
    [InlineData("rgb(from currentColor r g b)", "rgb(from green r g b)")]
    public void InterpolatesInTheSameSpace(string current, string written) => Assert.Equal(Pixels(written), Pixels(current));

    private static byte[] Pixels(string stop) => HtmlRender.ToImage(
        "<!DOCTYPE html><html><body style='margin:0;color:green'><div style='height:100px;background:linear-gradient(white," + stop + ")'></div>",
        new HtmlRenderOptions { Width = 20, Height = 100 }).Pixels[..];
}

using RecursiveAI.OneHtml.Css;
using Xunit;

namespace OneHtml.Tests;

// CSS Color 5: a relative rgb(), hsl() or hwb() keeps what its origin has outside the sRGB gamut.
public class RelativeColorGamutTests
{
    [Theory]
    [InlineData("rgb(from color(display-p3 0 1 0) r g b)")]
    [InlineData("hsl(from color(display-p3 0 1 0) h s l)")]
    [InlineData("hwb(from color(display-p3 0 1 0) h w b)")]
    public void AnOutOfGamutOriginIsKept(string text)
    {
        Assert.True(CssColor.TryParse(text, out CssColor color));
        Assert.Equal("color(srgb -0.511605 1.01827 -0.310675)", color.ToCss());
    }
}

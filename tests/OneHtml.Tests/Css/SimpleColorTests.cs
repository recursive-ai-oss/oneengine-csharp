using System;
using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Css;

/// <summary>A color read from a string is the color read from its parsed component values, whichever way the string is read.</summary>
public class SimpleColorTests
{
    // CSS Color 4 section 13.2: a lightness of one is white whatever the chroma, and one short of it only by rounding looks the same.
    [Theory]
    [InlineData("oklch(1 0.2 45)")]
    [InlineData("oklch(99.9999% 0.2 45)")]
    public void AnOutOfGamutColorOfFullLightnessIsWhite(string text)
    {
        Assert.True(CssColor.TryParse(text, out CssColor color));
        (double r, double g, double b, _) = color.ToSrgb();
        Assert.Equal((1.0, 1.0, 1.0), (r, g, b));
    }

    [Theory]
    [InlineData("#abc")]
    [InlineData("#ABCD")]
    [InlineData("#a1b2c3")]
    [InlineData(" #A1B2C3D4\n")]
    [InlineData("#123")]
    [InlineData("#12345")]
    [InlineData("#")]
    [InlineData("#ggg")]
    [InlineData("#ab c")]
    [InlineData("#\\61 bc")]
    [InlineData("red")]
    [InlineData("  ReBeCcaPurple ")]
    [InlineData("transparent")]
    [InlineData("currentColor")]
    [InlineData("CanvasText")]
    [InlineData("highlight")]
    [InlineData("inherit")]
    [InlineData("reddish")]
    [InlineData("")]
    [InlineData("rgb(1,2,3)")]
    [InlineData("RGB( 255 , 99 , 132 )")]
    [InlineData("rgba(54, 162, 235, 0.5)")]
    [InlineData("rgb(54, 162, 235, 50%)")]
    [InlineData("rgba(1,2,3)")]
    [InlineData("rgb(12.5%, 50%, 100%)")]
    [InlineData("rgb(12.5%, 50, 100%)")]
    [InlineData("rgb(12.5% 50 100% / .25)")]
    [InlineData("rgb(1 2 3)")]
    [InlineData("rgb(1 2 3/4)")]
    [InlineData("rgb(300 0.4999 1000000000000000000000000000000000 / 7)")]
    [InlineData("rgb(1, 2 3)")]
    [InlineData("rgb(1 2, 3)")]
    [InlineData("rgb(1,2,3 / 4)")]
    [InlineData("rgb(1 2 3, 4)")]
    [InlineData("rgb(1,2,3,)")]
    [InlineData("rgb(1,2)")]
    [InlineData("rgb(1.,2,3)")]
    [InlineData("rgb(1.5.5,2,3)")]
    [InlineData("rgb(50%50% 50%)")]
    [InlineData("rgb(1e2, 2, 3)")]
    [InlineData("rgb(-1, +2, 3)")]
    [InlineData("rgb(none 2 3)")]
    [InlineData("rgb(calc(1) 2 3)")]
    [InlineData("rgb(1px 2 3)")]
    [InlineData("rgb(/**/1 2 3)")]
    [InlineData("rgb(1 2 3")]
    [InlineData("rgb(1 2 3) x")]
    [InlineData("rgb (1 2 3)")]
    [InlineData("hsl(120, 50%, 50%)")]
    public void StringAndValuesAgree(string text)
    {
        foreach (ColorParseOptions? options in new[] { null, new ColorParseOptions { DarkScheme = true } })
        {
            bool expected = CssColor.TryParse(CssTree.ParseComponentValueList(text).Values, out CssColor full, options);
            bool actual = CssColor.TryParse(text, out CssColor read, options);

            Assert.Equal(expected, actual);
            Assert.Equal(
                (full.Space, full.C1, full.C2, full.C3, full.Alpha, full.MissingMask, full.IsLegacy, full.Kind, full.SystemName, full.ToCss()),
                (read.Space, read.C1, read.C2, read.C3, read.Alpha, read.MissingMask, read.IsLegacy, read.Kind, read.SystemName, read.ToCss()));
        }
    }

    [Fact]
    public void PlainColorsAllocateNothing()
    {
        string[] texts = ["rgba(54, 162, 235, 0.5)", "#36a2eb", "red", "rgb(1 2 3 / 50%)"];
        foreach (string text in texts)
        {
            Assert.True(CssColor.TryParse(text, out _));
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        foreach (string text in texts)
        {
            Assert.True(CssColor.TryParse(text, out _));
        }

        Assert.Equal(before, GC.GetAllocatedBytesForCurrentThread());
    }
}

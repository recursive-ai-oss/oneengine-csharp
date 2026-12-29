using OneRender.Image;
using Xunit;

namespace OneRender.Tests;

/// <summary>Combined text squeezed into its cell draws the same pixels wherever its run starts (CSS Writing Modes 4 section 9.1).</summary>
public class CombinedTextSqueezeTests
{
    private static RgbaImage Draw(string span, string text) => HtmlRender.ToImage(
        "<!DOCTYPE html><style>body{margin:16px} div{writing-mode:vertical-rl;font:32px serif;padding:.25em;border:1px solid gray} span{text-combine-upright:all;"
        + span + "}</style><div><p>foo<span>" + text + "</span>bar</p></div>",
        new HtmlRenderOptions { Width = 200, Height = 300 });

    [Theory]
    [InlineData("123", "321")]
    [InlineData("1234", "4321")]
    public void ARightToLeftOverrideDrawsTheSamePixelsAsTheSameDigitsLeftToRight(string ltr, string rtl)
    {
        RgbaImage expected = Draw(string.Empty, ltr);
        RgbaImage actual = Draw("unicode-bidi:bidi-override;direction:rtl", rtl);
        Assert.True(expected.Pixels.SequenceEqual(actual.Pixels));
    }
}

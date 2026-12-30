using Xunit;

namespace OneRender.Tests;

/// <summary>CSS Fonts 5: font-size-adjust scales the used size of every face, so a normal line height follows it; 0 leaves no text height.</summary>
public class ZeroFontSizeAdjustTests
{
    private static double Height(string style, string text) =>
        TableLayoutTests.Run("<div id=t style='font:20px serif;" + style + "'>" + text + "</div>")["t"].Height;

    [Theory]
    [InlineData("Text")]
    [InlineData("<span>Text</span> more")]
    [InlineData("Text &#x3042; &#x5B57;")]
    public void AZeroAdjustLeavesNoLineHeight(string text) => Assert.Equal(0, Height("font-size-adjust:0", text));
}

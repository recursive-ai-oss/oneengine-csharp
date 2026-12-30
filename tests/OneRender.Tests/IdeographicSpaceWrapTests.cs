using Xunit;

namespace OneRender.Tests;

/// <summary>Ideographic spaces that follow a collapsible space and do not fit start the next line, where they hang (CSS Text 3 section 4.1.3).</summary>
public class IdeographicSpaceWrapTests
{
    private static double Height(string text) =>
        TableLayoutTests.Run("<div id=t style='font:20px monospace;width:6ch;line-height:20px'>" + text + "</div>")["t"].Height;

    [Fact]
    public void TheyTakeALineOfTheirOwnAfterAFullLine() =>
        Assert.Equal(60, Height("abcdef &#x3000;&#x3000;&#x3000;&#x3000;&#x3000;&#x3000; ghi"));

    [Fact]
    public void WithNoSpaceBeforeThemTheyHangAfterTheWord() => Assert.Equal(40, Height("abcdef&#x3000;&#x3000; ghi"));
}

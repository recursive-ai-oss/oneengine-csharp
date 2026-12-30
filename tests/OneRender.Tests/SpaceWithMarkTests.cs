using Xunit;

namespace OneRender.Tests;

/// <summary>A space carrying a combining mark is one character unit, not collapsible white space (CSS Text 3 section 1.3).</summary>
public class SpaceWithMarkTests
{
    [Fact]
    public void ItIsKeptAtTheEndOfALineAndTakesWordSpacing()
    {
        static double Width(string text, string style) => TableLayoutTests.Run("<div style='font:20px serif'><span id=t style='" + style + "'>" + text + "</span></div>")["t"].Width;
        double plain = Width("A &#x301;", string.Empty);
        Assert.True(plain > Width("A", string.Empty) + 1);
        Assert.Equal(plain + 30, Width("A &#x301;", "word-spacing:30px"), 0.5);
    }
}

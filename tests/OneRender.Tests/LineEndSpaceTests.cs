using Xunit;

namespace OneRender.Tests;

/// <summary>Collapsible spaces at the end of a line are removed also when an inline box with a border follows them (CSS Text 3 section 4.1.2).</summary>
public class LineEndSpaceTests
{
    [Fact]
    public void ASpaceBeforeABorderedBoxOfSpacesDoesNotWidenTheLine()
    {
        TableLayoutTests.Lay spaced = TableLayoutTests.Run("<div style='font:20px/1 monospace'><span id=t>A <span style='border-left:30px solid'>  </span> </span></div>");
        TableLayoutTests.Lay tight = TableLayoutTests.Run("<div style='font:20px/1 monospace'><span id=t>A<span style='border-left:30px solid'></span></span></div>");
        Assert.Equal(tight["t"].Width, spaced["t"].Width);
    }
}

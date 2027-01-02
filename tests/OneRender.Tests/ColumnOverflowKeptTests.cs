using Xunit;

namespace OneRender.Tests;

public class ColumnOverflowKeptTests
{
    // CSS Break 3 sections 3.3 and 5.1: content that overflows a box of a set height is fragmented too, and break-inside: avoid holds there.
    [Fact]
    public void AKeptBoxOverflowingAShortBlockMovesWholeToTheNextFilledColumn()
    {
        TableLayoutTests.Lay lay = TableLayoutTests.Run("<div style='columns:2;column-gap:0;column-fill:auto;width:100px;height:100px'><div style='height:70px'></div>"
            + "<div style='height:10px'><div style='height:10px'></div><div id=k style='break-inside:avoid;width:50px;height:50px'></div></div></div>");

        Assert.Equal(50, lay["k"].Height);
        Assert.Equal(50, lay["k"].X);
    }
}

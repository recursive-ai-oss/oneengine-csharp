namespace OneRender.Tests;

/// <summary>Columns over content that overflows its box, and table rows cut between columns (CSS Break 3 sections 4 and 5.1).</summary>
public class FragmentationOverflowTests
{
    [Fact]
    public void BalancedColumnsTakeInUnbreakableContentThatOverflowsABoxOfASetHeight()
    {
        PositioningTests.Lay l = PositioningTests.Run(
            "<div id='c' style='columns:2;column-gap:0;width:100px'><div style='height:10px'>"
            + "<div style='contain:size;height:50px'></div><div id='b' style='contain:size;height:100px'></div></div></div>");
        Assert.Equal(100, l["c"].Height, 2);
        Assert.Equal(50, l["b"].X, 2);
        Assert.Equal(0, l["b"].Y, 2);
    }

    [Fact]
    public void ATableRowIsCutBetweenItsLinesByColumns()
    {
        PositioningTests.Lay l = PositioningTests.Run(
            "<div style='columns:2;column-gap:0;column-fill:auto;height:100px;width:200px;font:16px/20px serif;orphans:1;widows:1'>"
            + "<div style='display:table;width:100%;border-spacing:0'><div style='display:table-row'>1<br>2<br>3</div>"
            + "<div id='r' style='display:table-row'>4<br>5<br>6<br>7</div></div></div>");
        // The second row starts in the first column, below the first row, instead of moving whole to the second one: it covers both.
        Assert.Equal(0, l["r"].X, 2);
        Assert.Equal(200, l["r"].Width, 2);
    }

    [Fact]
    public void ColumnsThreeDeepAreCutByTheOutermostColumns()
    {
        PositioningTests.Lay l = PositioningTests.Run(
            "<div style='columns:5;column-gap:0;column-fill:auto;width:100px;height:100px'>"
            + "<div style='columns:2;column-gap:0;column-fill:auto'><div style='columns:2;column-gap:0;column-fill:auto'>"
            + "<div id='a' style='height:2000px'></div></div></div></div>");
        // Twenty columns of 5 px by 100 px, instead of one column as tall as the content.
        Assert.Equal(100, l["a"].Height, 2);
        Assert.Equal(100, l["a"].Width, 2);
    }

    [Fact]
    public void WrappedFlexLinesOfOneItemBreakInsideAColumnSetAsBlocksDo()
    {
        // The first item has columns of its own that run on into the second outer column; the items after it follow them there.
        PositioningTests.Lay l = PositioningTests.Run(
            "<div style='columns:2;column-gap:0;column-fill:auto;width:100px;height:100px'><div style='display:flex;flex-wrap:wrap'>"
            + "<div style='width:50px;columns:2;column-gap:0;column-fill:auto'><div style='height:160px'></div>"
            + "<div style='column-span:all;height:30px;break-inside:avoid'></div></div>"
            + "<div style='height:50px;width:50px'></div><div id='c' style='height:20px;width:50px'></div></div></div>");
        Assert.Equal(50, l["c"].X, 2);
        Assert.Equal(80, l["c"].Y, 2);
    }
}

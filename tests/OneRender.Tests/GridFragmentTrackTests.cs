using Xunit;

namespace OneRender.Tests;

/// <summary>Grids and subgrids cut by fragmentainer breaks: tracks with nothing in them and gutters (CSS Grid 2 sections 9 and 12).</summary>
public class GridFragmentTrackTests
{
    private static string Columns(double height) => "#m{column-count:2;column-gap:0;column-fill:auto;width:280px;height:" + height + "px}div{display:block}";

    private static MulticolTests.Lay Grid(double columnHeight, string gridStyle, string items) =>
        MulticolTests.Run("<div id=m><div id=g style='display:grid;grid-template-columns:repeat(2,50px);" + gridStyle + "'>" + items + "</div></div>", Columns(columnHeight));

    private static string Item(string id, string style) => "<div id=" + id + " style='" + style + "'></div>";

    [Fact]
    public void EmptyRowsBetweenItemsAreCutWhereTheColumnEnds()
    {
        var l = Grid(70, "grid-template-rows:repeat(5,20px);row-gap:10px;height:140px", Item("a", "grid-row:1;height:20px") + Item("b", "grid-row:5"));
        Assert.Equal(70, l.Pieces("g")[0].Height, 2);
        Assert.Equal(50, l.Pieces("b")[0].Y, 2); // 120 in the strip
    }

    [Fact]
    public void AForcedBreakBeforeARowUsesUpTheEmptyRowsAboveIt()
    {
        var l = Grid(100, "grid-template-rows:repeat(13,10px);row-gap:10px", Item("a", "grid-row:1") + Item("b", "grid-row:12;break-before:column"));
        Assert.Equal(100, l.Pieces("g")[0].Height, 2);
        Assert.Equal(0, l["b"].Y, 2);
        Assert.Equal(3, l.PieceColumns("b")[0]);
    }

    [Fact]
    public void AGutterAtABreakIsCutFromAGridOfAutomaticHeight()
    {
        var l = Grid(80, "grid-template-rows:repeat(5,20px);gap:10px", Item("a", "grid-row:4;grid-column:1") + Item("b", "grid-row:5;grid-column:2"));
        Assert.Equal(0, l["a"].Y, 2);
        Assert.Equal(30, l["b"].Y, 2);
        Assert.Equal(50, l.Pieces("g")[1].Height, 2);
    }

    [Fact]
    public void AForcedBreakBeforeARowRunsTheGridToTheEndOfTheColumn()
    {
        var l = Grid(72, "grid-template-rows:repeat(3,20px);row-gap:10px", Item("a", "grid-row:1") + Item("b", "grid-row:2;break-before:column"));
        Assert.Equal(72, l.Pieces("g")[0].Height, 2);
    }

    [Fact]
    public void AGutterThatAnItemSpansIsKeptInAGridOfAutomaticHeight()
    {
        var l = Grid(80, "grid-template-rows:repeat(3,70px);row-gap:10px", Item("a", "grid-row:1/4;grid-column:1") + Item("b", "grid-row:1;grid-column:2") + Item("c", "grid-row:3;grid-column:2"));
        double total = 0;
        foreach (var piece in l.Pieces("g"))
        {
            total += piece.Height;
        }

        Assert.Equal(230, total, 2);
    }

    private const string Sub = "display:grid;grid-template-rows:subgrid;grid-template-columns:subgrid;grid-column:1/-1;grid-row:2/-2;";

    private static MulticolTests.Lay Subgrid(double columnHeight, string subStyle, string items) =>
        Grid(columnHeight, "grid-template-rows:repeat(5,20px);gap:10px;height:140px", "<div id=s style='" + Sub + subStyle + "'>" + items + "</div>");

    [Fact]
    public void ASubgridRunsToTheBreakThroughItsEmptyRows()
    {
        var l = Subgrid(72, "", Item("a", "grid-row:1") + Item("b", "grid-row:3;grid-column:2"));
        Assert.Equal(42, l.Pieces("s")[0].Height, 2);
        Assert.Equal(38, l.Pieces("s")[1].Height, 2);
        Assert.Equal(18, l["b"].Y, 2); // 90 in the strip
    }

    [Theory]
    [InlineData("row-gap:5px", 30)] // the break is above the subgrid's own narrower gutter: nothing of the subgrid is cut
    [InlineData("row-gap:20px", 15)] // the break is inside its wider gutter, 75 to 95: the rest of that gutter goes
    public void ASubgridLosesOnlyWhatABreakCutsOfItsOwnGutter(string gap, double second)
    {
        string items = "";
        for (int i = 0; i < 6; i++)
        {
            items += Item("i" + i, "");
        }

        var l = Subgrid(80, gap, items);
        Assert.Equal(second, l.Pieces("s")[1].Height, 2);
    }

    [Fact]
    public void ASubgridAcrossACutGutterHoldsItForTheGridAroundItButCutsItsOwnRows()
    {
        // The break at 80 cuts the gutter from 80 to 90, which the subgrid (30 to 110) lies across.
        var l = Grid(80, "grid-template-rows:repeat(5,20px);gap:10px;height:140px",
            "<div id=s style='display:grid;grid-template-rows:subgrid;grid-column:2;grid-row:2/5'>" + Item("i", "grid-row:3") + "</div>"
            + Item("o", "grid-column:1;grid-row:4") + Item("last", "grid-column:1;grid-row:5"));
        Assert.Equal(0, l["o"].Y, 2);
        Assert.Equal(30, l["o"].Height, 2);
        Assert.Equal(20, l["i"].Height, 2);
        Assert.Equal(20, l.Pieces("s")[1].Height, 2);
        Assert.Equal(40, l["last"].Y, 2);
    }
}

using Xunit;

namespace OneRender.Tests;

/// <summary>Flex containers cut by fragmentainer breaks (CSS Flexbox 1 section 12, CSS Fragmentation 3), checked on fragment geometry.</summary>
public class FlexFragmentationTests
{
    private const string Columns = "#m{column-count:2;column-gap:0;column-fill:auto;height:100px;width:200px;position:relative}";

    private static string Box(string id, double h, string extra = "") => "<div id=" + id + " style='height:" + h + "px;" + extra + "'></div>";

    [Fact]
    public void AnItemThatDoesNotFitMovesToTheNextColumnAndTheContainerGrows()
    {
        // Flexbox 1 section 12: items break (or move) on their own; the container ends where its last item ends.
        MulticolTests.Lay l = MulticolTests.Run("<div id=m><div id=f style='display:flex;flex-direction:column'>" + Box("a", 60) + Box("b", 60, "break-inside:avoid") + "</div></div>", Columns);
        Assert.Equal(0, l["a"].X, 2);
        Assert.Equal(100, l["b"].X, 2);
        Assert.Equal(0, l["b"].Y, 2);
        Assert.Equal(2, l.Pieces("f").Length);
    }

    [Fact]
    public void AnItemPushedPastTheStartOfARowContainerMovesToTheNextColumn()
    {
        // The space before the only item (an auto margin) holds no content, so the break falls in front of the item.
        MulticolTests.Lay l = MulticolTests.Run("<div id=m><div id=f style='display:flex;width:100px;height:200px'>" + Box("c", 100, "width:100px;margin-top:auto") + "</div></div>", Columns);
        Assert.Equal(100, l["c"].X, 2);
        Assert.Equal(0, l["c"].Y, 2);
    }

    [Fact]
    public void AnAbsolutelyPositionedBoxWithAnOffsetIsCutInsideAFlexContainer()
    {
        // Break 3 section 5.1: the box is fragmented with the container it is positioned against.
        string body = "<div id=m><div style='display:flex;flex-direction:column;position:relative;height:300px'>" + Box("a", 300, "width:20px")
            + "<div id=abs style='position:absolute;top:50px;left:0;width:10px;height:150px'></div></div></div>";
        MulticolTests.Lay l = MulticolTests.Run(body, "#m{column-count:3;column-gap:0;column-fill:auto;height:100px;width:300px}");
        Assert.Equal(2, l.Pieces("abs").Length);
    }

    [Fact]
    public void AGapThatFillsAColumnIsCutOffAndTheContainerShrinks()
    {
        // Flexbox 1 section 12.1: a gap that falls at a break is truncated.
        string body = "<div id=m><div id=f style='display:flex;flex-direction:column;row-gap:100px'>" + Box("a", 100) + Box("b", 100) + Box("c", 100) + "</div></div>";
        MulticolTests.Lay l = MulticolTests.Run(body, "#m{column-count:3;column-gap:0;column-fill:auto;height:100px;width:300px}");
        Assert.Equal(0, l["a"].X, 2);
        Assert.Equal(100, l["b"].X, 2);
        Assert.Equal(200, l["c"].X, 2);
        Assert.Equal(3, l.Pieces("f").Length);
    }

    [Fact]
    public void EachColumnOfAGridLanesContainerBreaksOnItsOwn()
    {
        // Grid 3, grid lanes, with Fragmentation 3 section 4: one lane's unbreakable item moving down leaves the other lane alone.
        string body = "<div id=m><div style='display:grid-lanes;grid-template-columns:repeat(2,50px)'>" + Box("a", 60, "grid-column:1")
            + Box("b", 30, "grid-column:2") + Box("c", 60, "grid-column:1;break-inside:avoid") + Box("d", 30, "grid-column:2") + "</div></div>";
        MulticolTests.Lay l = MulticolTests.Run(body, Columns);
        Assert.Equal(100, l["c"].X, 2);
        Assert.Equal(0, l["c"].Y, 2);
        Assert.Equal(50, l["d"].X, 2);
        Assert.Equal(30, l["d"].Y, 2);
    }

    // Two columns of 100 by 100, the first half of the first one taken, with two columns of 25 inside: the inner columns are 50 tall in
    // the first outer column and 100 in the second.
    private static MulticolTests.Lay Nested(string container) => MulticolTests.Run(
        "<div id=m>" + Box("lead", 50) + "<div style='columns:2;column-fill:auto;column-gap:0'>" + container + "</div></div>",
        "#m{columns:2;column-gap:0;column-fill:auto;height:100px;width:100px}");

    [Fact]
    public void ARowKeptWithTheNextOneWaitsForATallerNestedColumn()
    {
        // Fragmentation 3 section 4.4: the second line asks for no break after it, and the later columns have room for it and the third.
        MulticolTests.Lay l = Nested("<div style='display:flex;flex-wrap:wrap'>" + Box("a", 50, "width:100%")
            + Box("b", 50, "width:100%;break-after:avoid") + Box("c", 150, "width:100%") + "</div>");
        Assert.Equal(0, l["a"].X, 2);
        Assert.Equal(50, l["a"].Y, 2);
        Assert.Equal(50, l["b"].X, 2);
        Assert.Equal(0, l["b"].Y, 2);
    }

    [Fact]
    public void AnUnbreakableItemLeavesAShortNestedColumnEmpty()
    {
        MulticolTests.Lay l = Nested("<div style='display:flex;flex-direction:column;flex-wrap:wrap;height:250px'>" + Box("a", 50, "width:100%;flex:none")
            + Box("b", 200, "width:100%;flex:none;break-inside:avoid") + "</div>");
        Assert.Equal(50, l["b"].X, 2);
        Assert.Equal(0, l["b"].Y, 2);
    }

    [Fact]
    public void AnItemStretchedToAFixedRowDoesNotGrowWithWhatABreakPushedDown()
    {
        string lines = "<div id=i style='line-height:0'><div style='display:inline-block;width:100px;height:50px'></div>"
            + "<div style='display:inline-block;width:100px;height:100px'></div><div style='display:inline-block;width:100px;height:100px'></div></div>";
        MulticolTests.Lay l = MulticolTests.Run("<div id=m><div id=g style='display:grid;grid-template-rows:200px'>" + lines + "</div></div>", Columns);
        Assert.Equal(2, l.Pieces("i").Length);
    }

    [Fact]
    public void TheMarginCutAfterAFieldsetsLastChildDoesNotCarryOn()
    {
        string body = "<div id=m><fieldset id=f style='margin:0;border:none;padding:0'>" + Box("a", 70, "margin-bottom:50px") + "</fieldset>"
            + Box("b", 100, "break-before:column") + "</div>";
        MulticolTests.Lay l = MulticolTests.Run(body, "#m{column-count:2;column-gap:0;column-fill:auto;height:100px;width:200px}");
        Assert.Equal(100, l["b"].X, 2);
    }

    [Fact]
    public void ABreakInsideARowItemsTopMarginDoesNotPullTheItemUp()
    {
        string body = "<div id=m><div style='display:flex'>" + Box("a", 250, "width:10px;margin-top:250px") + Box("b", 100, "width:10px;margin-top:100px") + "</div></div>";
        MulticolTests.Lay l = MulticolTests.Run(body, "#m{column-count:5;column-gap:0;column-fill:auto;height:100px;width:100px}");
        Assert.Equal(40, l.Pieces("a")[0].X, 2);
        Assert.Equal(50, l.Pieces("a")[0].Y, 2);
    }

    [Fact]
    public void ALinePushedWholeToTheNextColumnLosesItsItemsTopMargins()
    {
        // Break 3 section 5.2: margins at an unforced break are cut off.
        string body = "<div id=m><div style='display:flex;flex-wrap:wrap;width:100px'>" + Box("a", 60, "width:100px")
            + "<div id=b style='width:100px;margin-top:10px'><div style='height:80px;contain:size'></div></div></div></div>";
        MulticolTests.Lay l = MulticolTests.Run(body, Columns);
        Assert.Equal(100, l["b"].X, 2);
        Assert.Equal(0, l["b"].Y, 2);
    }

    [Fact]
    public void AnUnbreakableItemTooTallForAShortNestedColumnGoesOnToATallerOne()
    {
        // Flexbox 1 section 12: the items of a line are parallel flows; this one moves past the inner columns that are too short for it.
        string body = "<div id=m>" + Box("a", 50) + "<div style='columns:5;column-gap:0;column-fill:auto'><div style='display:flex;flex-wrap:wrap'>"
            + Box("b", 50, "width:100%") + Box("c", 100, "width:50%;break-inside:avoid") + Box("d", 300, "width:50%") + "</div></div></div>";
        MulticolTests.Lay l = MulticolTests.Run(body, "#m{columns:2;column-gap:0;column-fill:auto;height:100px;width:100px}");
        Assert.Single(l.Pieces("c"));
        Assert.Equal(50, l["c"].X, 2);
        Assert.Equal(100, l["c"].Height, 2);
    }
}

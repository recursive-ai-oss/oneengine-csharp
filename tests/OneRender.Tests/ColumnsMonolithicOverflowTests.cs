using OneRender.Layout;
using Xunit;

namespace OneRender.Tests;

/// <summary>Unbreakable content that overflows a box into the columns a multi-column container adds for it (CSS Fragmentation 3 section 4.1).</summary>
public class ColumnsMonolithicOverflowTests
{
    [Fact]
    public void AnOverflowColumnReachesToTheEndOfTheUnbreakableBoxInIt()
    {
        // The 25px box holds two unbreakable boxes: the first starts it, so it overflows the first column whole, and the second
        // moves to the next column and overflows that one.
        MulticolTests.Lay l = MulticolTests.Run(
            "<div style='columns:2;column-gap:0;column-fill:auto;height:75px;width:100px'><div style='height:50px'></div>"
            + "<div style='height:25px'><div id=c style='contain:size;height:50px'></div><div id=d style='contain:size;height:100px'></div></div></div>");
        Rect c = Assert.Single(l.Pieces("c"));
        Assert.Equal(50, c.Height, 2);
        Rect d = Assert.Single(l.Pieces("d"));
        Assert.Equal(c.X + 50, d.X, 2);
        Assert.Equal(100, d.Height, 2);
    }

    [Fact]
    public void ASiblingPulledBackOverABreakByANegativeMarginStaysAfterIt()
    {
        // Break 3 section 3: the break falls between the two siblings, so the later one is in the second column, above its top edge.
        MulticolTests.Lay l = MulticolTests.Run(
            "<div style='columns:2;column-gap:0;column-fill:auto;height:70px;width:100px'><div id=a style='height:80px'></div>"
            + "<div id=c style='margin-top:-40px;height:30px'></div></div>");
        Rect c = Assert.Single(l.Pieces("c"));
        Assert.Equal(l.Pieces("a")[1].X, c.X, 2);
        Assert.Equal(l.Pieces("a")[1].Y - 30, c.Y, 2);
    }

    [Fact]
    public void WhatOverflowsABlockBeforeASpannerIsCutAtTheFullColumnHeight()
    {
        // Break 3 section 5.1: the overflow is a flow of its own beside the sibling that follows the block, so the four columns are
        // balanced to its 200px, not broken where the sibling starts.
        MulticolTests.Lay l = MulticolTests.Run(
            "<div style='columns:4;column-gap:0;width:100px'><div style='height:20px'><div style='height:40px'></div><div style='height:160px'></div></div>"
            + "<div style='height:20px'></div><div id=s style='column-span:all;height:50px'></div></div>");
        Assert.Equal(50, Assert.Single(l.Pieces("s")).Y, 2);
    }

    [Fact]
    public void ColumnFlexItemsTallerThanTheColumnEachOverflowTheirOwn()
    {
        // The first column grows to the end of the item that starts it, so the second item starts the second column at its top.
        MulticolTests.Lay l = MulticolTests.Run(
            "<div style='columns:2;column-gap:0;column-fill:auto;height:60px;width:100px'><div style='display:flex;flex-direction:column;height:200px'>"
            + "<div id=b style='contain:size;height:100px'></div><div id=c style='contain:size;height:100px'></div></div></div>");
        Rect b = Assert.Single(l.Pieces("b"));
        Rect c = Assert.Single(l.Pieces("c"));
        Assert.Equal(b.Y, c.Y, 2);
        Assert.Equal(b.X + 50, c.X, 2);
    }

    [Fact]
    public void ABoxPulledUpOverASpannerStillStartsItsColumnsBelowIt()
    {
        // The 130px box is pulled 70px up: the 60px of it below the spanner are shared by the two columns, the rest lies above them.
        MulticolTests.Lay l = MulticolTests.Run(
            "<div style='columns:2;column-gap:0;width:100px'><div style='height:60px'></div><div><div id=s style='column-span:all;height:40px'></div></div>"
            + "<div id=b style='margin-top:-70px;height:130px'></div></div>");
        Rect s = Assert.Single(l.Pieces("s"));
        Rect[] b = l.Pieces("b");
        Assert.Equal(2, b.Length);
        Assert.Equal(s.Bottom + 30, b[0].Bottom, 2);
        Assert.Equal(s.Bottom, b[1].Y, 2);
    }

    [Fact]
    public void TheBlockAroundAnUnbreakableBoxThatStartsAColumnReachesItsEnd()
    {
        MulticolTests.Lay l = MulticolTests.Run(
            "<div style='columns:2;column-gap:0;column-fill:auto;height:60px;width:100px'><div id=b style='height:150px'>"
            + "<div style='contain:size;height:100px'></div><div style='height:60px'></div></div></div>");
        Rect[] b = l.Pieces("b");
        Assert.Equal(2, b.Length);
        Assert.Equal(100, b[0].Height, 2);
        Assert.Equal(50, b[1].Height, 2);
    }

    [Fact]
    public void AFixedBoxInsideAColumnedPositionedBoxIsNotCut()
    {
        // CSS Position 3 section 2.1: the viewport holds the fixed box, so the columns are no fragmentation context of it.
        MulticolTests.Lay l = MulticolTests.Run(
            "<div style='columns:2;column-gap:0;column-fill:auto;height:100px;width:100px'><div style='position:relative'>"
            + "<div style='position:absolute;height:150px;width:10px'><div id=f style='position:fixed;height:150px;width:30px'></div></div></div></div>");
        Assert.Equal(150, Assert.Single(l.Pieces("f")).Height, 2);
    }

    [Theory]
    [InlineData("", 100)]
    [InlineData("<div style='height:10px'></div>", 80)]
    public void BalancingDoesNotSliceASliverOffABoxThatAsksForNoBreakBeforeIt(string tail, double height)
    {
        MulticolTests.Lay l = MulticolTests.Run(
            "<div id=m style='columns:2;column-gap:0;width:100px'><div style='height:25px'></div><div style='height:50px'></div>"
            + "<div style='height:25px;break-before:avoid'></div><div style='height:50px'></div>" + tail + "</div>");
        Assert.Equal(height, Assert.Single(l.Pieces("m")).Height, 2);
    }

    [Fact]
    public void WhenWidowsCannotBeMetTheBreakKeepsTheOrphansAndLeavesTheMostLines()
    {
        // Nine lines in columns of four, three orphans and widows: the second column takes three, not all four of its lines.
        MulticolTests.Lay l = MulticolTests.Run(
            "<div style='columns:4;column-gap:0;column-fill:auto;height:80px;width:400px;font:16px/20px monospace;orphans:3;widows:3'>"
            + "<div id=b>1<br>2<br>3<br>4<br>5<br>6<br>7<br>8<br>9</div></div>");
        Rect[] b = l.Pieces("b");
        Assert.Equal(3, b.Length);
        Assert.Equal(40, b[2].Height, 2);
    }

    [Fact]
    public void AFloatPastItsBlockStillReachesTheNextColumnWhenAnotherContainerFollows()
    {
        const string Columns = "<div style='columns:2;column-gap:0;column-fill:auto;height:50px;width:100px'>";
        MulticolTests.Lay l = MulticolTests.Run(
            Columns + "<div><div id=f style='float:left;width:30px'><div style='height:100px'></div></div></div></div>" + Columns + "<div style='height:100px'></div></div>");
        Assert.Equal(2, l.Pieces("f").Length);
    }

    [Fact]
    public void AnEmptyContainedBoxTallerThanAColumnMovesToTheNextOneWhole()
    {
        MulticolTests.Lay l = MulticolTests.Run(
            "<div style='columns:3;column-fill:auto;column-gap:0;width:300px;height:100px'><div style='contain:size;height:250px'></div>"
            + "<div style='contain:size;height:50px'></div><div id=m style='contain:size;height:250px'></div></div>");
        Rect piece = Assert.Single(l.Pieces("m"));
        Assert.Equal(250, piece.Height, 2);
    }
}

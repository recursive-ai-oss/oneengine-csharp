using OneRender.Interaction;
using OneRender.Layout;
using Xunit;

namespace OneRender.Tests;

/// <summary>Where columns break around nested containers, floats after lines and content that overflows inside a positioned box.</summary>
public class ColumnsOverflowBreakTests
{
    [Fact]
    public void AnAutoHeightColumnContainerInABalancingOneBalancesToo()
    {
        // Multicol 1 section 7: nothing constrains the inner columns' length, so column-fill: auto does not apply to them.
        MulticolTests.Lay l = MulticolTests.Run(
            "<div id=o style='columns:5;column-gap:0;width:100px'><div style='columns:2;column-gap:0;column-fill:auto'>"
            + "<div style='height:1000px'></div></div></div>");
        Assert.Equal(100, Assert.Single(l.Pieces("o")).Height, 2);
    }

    [Fact]
    public void APercentageFloatThatDoesNotFitBesideTheLineGoesBelowIt()
    {
        InteractivePage p = Ix.Page("<!DOCTYPE html><style>body{margin:0}</style>"
            + "<div style='width:100px;line-height:20px'>x <div id=f style='float:left;width:100%;height:20px'></div></div>", 800, 600);
        Assert.Equal(20, p.Layout.GetBoundingClientRect(Ix.Id(p, "f")).Y, 2);
    }

    [Fact]
    public void AContainedFloatAfterALineMovesToTheNextColumnWithItsMargins()
    {
        InteractivePage p = Ix.Page("<!DOCTYPE html><style>body{margin:0}</style>"
            + "<div id=m style='columns:2;column-gap:0;width:100px;line-height:20px;orphans:1;widows:1'>x "
            + "<div style='float:left;width:100%;contain:size;height:20px;margin:40px 0'></div></div>", 800, 600);
        Assert.Equal(100, p.Layout.GetBoundingClientRect(Ix.Id(p, "m")).Height, 2);
    }

    [Fact]
    public void AnUnbreakableBoxOverflowingInsideAPositionedBoxStartsTheNextColumn()
    {
        MulticolTests.Lay l = MulticolTests.Run(
            "<div style='columns:2;column-gap:0;column-fill:auto;width:100px;height:100px'>"
            + "<div style='position:relative;height:100%'><div style='position:absolute;top:70px;width:20px'>"
            + "<div style='height:10px'><div><div style='height:10px'></div><div id=g style='break-inside:avoid;height:50px'></div></div></div>"
            + "</div></div></div>");
        Assert.Equal(50, Assert.Single(l.Pieces("g")).Height, 2);
    }

    [Fact]
    public void ClearanceDoesNotPassAFloatThatOverflowsIntoALaterColumn()
    {
        // Break 3 section 5.1: the second float is in the overflow of the set-height box, a flow of its own in the second column.
        MulticolTests.Lay l = MulticolTests.Run("<div style='columns:2;column-gap:0;column-fill:auto;width:100px;height:100px'>"
            + "<div style='height:70px'><div style='height:70px'></div><div style='float:left;width:100%;height:10px'></div>"
            + "<div style='height:50px'></div><div style='float:left;width:100%;height:20px'></div></div>"
            + "<div id=c style='clear:left;height:20px'></div></div>");
        var piece = l.Pieces("c")[0];
        Assert.Equal(0, piece.X, 2);
        Assert.Equal(80, piece.Y, 2);
    }

    [Fact]
    public void AnUnbreakableFloatTallerThanAColumnStartsOneAndCarriesOn()
    {
        // Break 3 section 4.4: avoid gives way once the float is at the top of a column and still does not fit.
        MulticolTests.Lay l = MulticolTests.Run("<div style='columns:4;column-gap:0;column-fill:auto;width:100px;height:150px'><div style='height:100px'></div>"
            + "<div id=f style='float:right;break-inside:avoid;width:60%;height:400px'></div></div>");
        var pieces = l.Pieces("f");
        Assert.Equal(3, pieces.Length);
        Assert.Equal(25 + 10, pieces[0].X, 2);
        Assert.Equal(100, pieces[2].Height, 2);
    }
}

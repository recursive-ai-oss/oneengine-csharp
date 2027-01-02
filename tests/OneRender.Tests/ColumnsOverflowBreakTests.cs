using OneRender.Interaction;
using OneRender.Layout;
using Xunit;

namespace OneRender.Tests;

/// <summary>Where columns break around nested containers, floats after lines and content that overflows a box of a set height.</summary>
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

    [Theory]
    [InlineData("<div style='height:70px'></div>", "")]
    [InlineData("<div style='position:relative;height:100%'><div style='position:absolute;top:70px;width:20px'>", "</div></div>")]
    public void AnUnbreakableBoxInOverflowStartsTheNextColumn(string before, string after)
    {
        MulticolTests.Lay l = MulticolTests.Run(
            "<div style='columns:2;column-gap:0;column-fill:auto;width:100px;height:100px'>" + before
            + "<div style='height:10px'><div><div style='height:10px'></div><div id=g style='break-inside:avoid;height:50px'></div></div></div>"
            + after + "</div>");
        Assert.Equal(50, Assert.Single(l.Pieces("g")).Height, 2);
    }
}

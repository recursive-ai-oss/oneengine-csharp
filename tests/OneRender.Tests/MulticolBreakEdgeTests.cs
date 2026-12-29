using OneRender.Image;
using OneRender.Interaction;
using OneRender.Tests.Support;
using Xunit;

namespace OneRender.Tests;

/// <summary>Where a column break falls around empty boxes, unbreakable content and positioned boxes (CSS Break 3 sections 4 and 5).</summary>
public class MulticolBreakEdgeTests
{
    private const string Columns = "<div style='columns:2;gap:0;column-fill:auto;width:100px;";

    [Fact]
    public void AColumnCanEndBetweenAFloatAndTheFirstLineItHoldsDown()
    {
        var p = Page(Columns + "height:100px;orphans:2;widows:1'><div style='height:20px'></div>"
            + "<div id=f style='float:left;width:100%;height:80px'></div>x</div>");

        var at = p.Layout.GetBoundingClientRect(Ix.Id(p, "f"));
        Assert.Equal(0, at.X);
        Assert.Equal(20, at.Y);
    }

    [Fact]
    public void AnAbsoluteBoxInARelativeInlineThatABlockSplitsStartsAtItsShiftedFirstPiece()
    {
        var p = Page("<div style='width:100px'><span style='position:relative;top:100px;left:50px'><div style='height:200px'></div>"
            + "<div id=a style='position:absolute;top:0;width:10px;height:50px'></div></span></div>");

        var at = p.Layout.GetBoundingClientRect(Ix.Id(p, "a"));
        Assert.Equal(100, at.Y);
    }

    [Fact]
    public void AMulticolInAPositionedBoxHasTheColumnsAroundItAsItsOuterFragmentainers()
    {
        var p = Page(Columns + "height:100px'><div style='position:relative'><div style='position:absolute'>"
            + "<div style='columns:2;gap:0;column-fill:auto;width:50px'><div id=a style='width:25px;height:400px'></div></div></div></div></div>");

        var at = p.Layout.GetBoundingClientRect(Ix.Id(p, "a"));
        Assert.Equal(0, at.X);
        Assert.Equal(100, at.Width);
        Assert.Equal(100, at.Height);
    }

    [Fact]
    public void NoBreakBetweenTheEmptyBoxBeforeABlockInAnInlineAndTheBlock()
    {
        var l = MulticolTests.Run(Columns + "height:200px'><div style='height:110px;break-inside:avoid'></div>"
            + "<div id=b style='border-top:40px solid'><span><div style='contain:size;height:60px'></div></span></div></div>");

        var piece = Assert.Single(l.Pieces("b"));
        Assert.Equal(50, piece.X);
        Assert.Equal(100, piece.Height);
    }

    [Fact]
    public void AnEmptyUnbreakableBoxWithOverflowStaysAtTheEndOfTheColumn()
    {
        var l = MulticolTests.Run(Columns + "height:50px'><div style='height:50px'></div><div id=e style='contain:size;height:0'>"
            + "<div style='height:50px'></div></div><div id=n style='contain:size;height:100px'></div></div>");

        Assert.Equal(0, l["e"].X);
        Assert.Equal(50, l["n"].X);
    }

    [Fact]
    public void TheColumnAfterOverflowingUnbreakableContentOfAPositionedBoxStartsWhereItEnds()
    {
        var l = MulticolTests.Run(Columns + "height:75px'><div style='height:50px'></div><div style='position:relative'>"
            + "<div style='position:absolute;height:25px;width:100%'><div style='contain:size;height:50px'></div>"
            + "<div id=second style='contain:size;height:100px'></div></div></div></div>");

        var piece = l.Pieces("second")[0];
        Assert.Equal(50, piece.X);
        Assert.Equal(l["second"].Y, piece.Y);
        Assert.Equal(0, piece.Y);
    }

    [Fact]
    public void TheRenderedLegendIsNotCut()
    {
        var l = MulticolTests.Run(Columns + "height:100px'><div style='height:50px'></div><fieldset style='border:none;margin:0;padding:0'>"
            + "<legend id=g style='padding:0;height:100px;width:50px'></legend></fieldset></div>");

        var piece = Assert.Single(l.Pieces("g"));
        Assert.Equal(100, piece.Height);
    }

    [Fact]
    public void ABottomAnchoredBoxBelowShortBalancedColumnsHangsUnderTheFirst()
    {
        var l = MulticolTests.Run("<div id=m style='columns:2;gap:0;width:100px;height:100px;position:relative'>"
            + "<div style='height:50px;break-after:column'></div><div style='height:50px'></div>"
            + "<div id=a style='position:absolute;bottom:0;left:0;width:50px;height:50px'></div></div>");

        Assert.Equal(0, l["a"].X);
        Assert.Equal(50, l["a"].Y - l["m"].Y);
    }

    [Fact]
    public void ARelativeOffsetBelowTheContainingBlockMovesWhereAStaticPositionedBoxIsCut()
    {
        var p = Page(Columns + "height:100px'><div style='transform:translateX(0)'><div style='height:10px'></div><div style='position:relative;top:90px'>"
            + "<div id=a style='position:fixed;width:50px;height:100px'></div></div></div></div>");

        var at = p.Layout.GetBoundingClientRect(Ix.Id(p, "a"));
        Assert.Equal(50, at.X);
        Assert.Equal(0, at.Y);
    }

    [Fact]
    public void AFilterOnASplitInlineBoxHoldsTheFixedBoxesInItsBlocks()
    {
        var p = Page(Columns + "height:100px'><div style='height:100px'></div><span style='filter:blur(0px)'><div>"
            + "<div id=f style='position:fixed;top:0;left:0;width:50px;height:100px'></div></div></span></div>");

        Assert.Equal(50, p.Layout.GetBoundingClientRect(Ix.Id(p, "f")).X);
    }

    internal static InteractivePage Page(string body) => InteractivePage.Create(
        "<!DOCTYPE html><body style='margin:0'>" + body, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 800, ViewportHeight = 600 });

    [Fact]
    public void ABoxWithInsetsIsNotCutByColumnsBetweenItAndItsContainingBlock()
    {
        var l = MulticolTests.Run(Columns + "height:100px'><div style='height:200px'></div><div style='transform:translateX(0)'>"
            + "<div style='columns:2;gap:0;column-fill:auto;height:300px'><div style='position:relative;height:10px'></div>"
            + "<div><div id=f style='position:fixed;top:0;left:0;width:50px;height:200px'></div></div></div></div></div>");

        var pieces = l.Pieces("f");
        Assert.Equal(2, pieces.Length);
        Assert.Equal(100, pieces[0].X);
        Assert.Equal(150, pieces[1].X);
    }
}

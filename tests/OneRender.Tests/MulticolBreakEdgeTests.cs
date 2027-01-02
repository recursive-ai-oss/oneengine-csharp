using OneRender.Image;
using OneRender.Interaction;
using OneRender.TestSupport;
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

    [Fact]
    public void TheTopPaddingOfAGridContainerIsCutWhereItStarts()
    {
        // Break 3 section 4.4: 10px of the 20px padding stay in the first column, so the first row starts 10px down the second.
        InteractivePage p = Ix.Page("<!DOCTYPE html><body style='margin:0'><div style='columns:3;column-fill:auto;column-gap:10px;width:320px;height:100px'><div style='height:90px'></div>"
            + "<div style='display:grid;grid-template-rows:80px 80px;padding-top:20px'><div id=a></div><div></div></div></div>", 800, 600);
        OneRender.Layout.Rect a = p.Layout.GetBoundingClientRect(Ix.Id(p, "a"));
        Assert.Equal(110, a.X, 2);
        Assert.Equal(10, a.Y, 2);
    }

    [Fact]
    public void WhatStartsAfterASpannedGutterAtABreakReachesUpToTheBreak()
    {
        // The first row gap is 100 to 110, where the column ends, and an item spans it: the item in the second row starts at the top
        // of the second column and still ends where its row does.
        InteractivePage p = Ix.Page("<!DOCTYPE html><body style='margin:0'><div style='columns:2;column-fill:auto;column-gap:10px;width:410px;height:100px'>"
            + "<div style='display:grid;grid-template:100px 80px/1fr 1fr;row-gap:10px;height:190px'><div style='grid-row:1/3'></div><div></div><div id=a></div></div></div>", 800, 600);
        OneRender.Layout.Rect a = p.Layout.GetBoundingClientRect(Ix.Id(p, "a"));
        Assert.Equal(0, a.Y, 2);
        Assert.Equal(90, a.Height, 2);
    }

    [Fact]
    public void APositionedBoxInAnOffsetInlineBoxIsCutWhereTheFlowPutIt()
    {
        // Break 3 section 5.3: the inline box's offset moves each piece after the cut; it does not move where the cut falls.
        InteractivePage p = Ix.Page("<!DOCTYPE html><body style='margin:0'><div style='column-count:2;column-fill:auto;column-gap:0;width:100px;height:100px'>"
            + "<span style='position:relative;top:50px;left:50px'><div style='height:200px;width:50px'></div><div id=a style='position:absolute;top:0;width:50px;height:200px'></div></span></div>", 800, 600);
        OneRender.Layout.Rect a = p.Layout.GetBoundingClientRect(Ix.Id(p, "a"));
        Assert.Equal(50, a.X, 2);
        Assert.Equal(100, a.Width, 2);
        Assert.Equal(50, a.Y, 2);
        Assert.Equal(100, a.Height, 2);
    }

    [Theory]
    [InlineData("fixed")]
    [InlineData("absolute")]
    public void APositionedBoxHeldByAWillChangeTransformIsCutByTheColumns(string position)
    {
        // CSS Will Change 1 section 2: the property makes the box a containing block, so what it holds is fragmented with it.
        var img = OneRender.Image.HtmlRender.ToImage("<!DOCTYPE html><body style='margin:0'><div style='columns:3;width:100px;gap:20px;column-fill:auto;height:100px'>"
            + $"<div style='will-change:transform;height:300px'><div style='position:{position};width:100%;height:300px;background:blue'></div></div></div>",
            new OneRender.Image.HtmlRenderOptions { Width = 100, Height = 100 });
        Assert.Equal(255, img.Pixels[(((50 * img.Width) + 90) * 4) + 2]);
        Assert.Equal(0, img.Pixels[((50 * img.Width) + 90) * 4]);
    }

    [Fact]
    public void AGridWithNestedSubgridsOfEmptyBoxesLosesTheCutGutterAsAnEmptyOneDoes()
    {
        // Grid 2 section 12 with Break 3 section 5.1: the subgrid starts right after the first gutter, which the column end cuts, so
        // it starts at the top of the second column.
        InteractivePage p = Ix.Page("<!DOCTYPE html><body style='margin:0'><div style='columns:2;column-fill:auto;column-gap:0;width:200px;height:20px'>"
            + "<div style='display:grid;grid-template-rows:repeat(3,20px);row-gap:10px;height:80px'><div id=a style='display:grid;grid-template-rows:subgrid;grid-row:2/4'>"
            + "<div style='display:grid;grid-template-rows:subgrid;grid-row:1/-1'></div></div></div></div>", 800, 600);
        OneRender.Layout.Rect a = p.Layout.GetBoundingClientRect(Ix.Id(p, "a"));
        Assert.Equal(0, a.Y, 2);
    }

    [Fact]
    public void ARelativeOffsetInVerticalColumnsMovesThePiecesAfterTheyAreCut()
    {
        // Break 3 section 5.3: the offset moves each fragment and does not change where the box breaks, in a vertical writing mode too.
        MulticolTests.Lay l = MulticolTests.Run("<div id=m><div style='width:50px'></div><div id=r style='position:relative;left:-60px;width:100px'></div></div>",
            "#m{writing-mode:vertical-lr;height:100px;width:100px;columns:4;column-fill:auto;column-gap:0}");
        Assert.Equal(2, l.Pieces("r").Length);
        Assert.Equal(-10, l.Pieces("r")[0].X, 2);
        Assert.Equal(-60, l.Pieces("r")[1].X, 2);
    }

    [Fact]
    public void ARelativeBoxInsideAPositionedBoxIsCutWhereTheFlowPutIt()
    {
        MulticolTests.Lay l = MulticolTests.Run("<div id=m><div style='position:relative;height:100px'><div style='position:absolute;top:0;width:10px'>"
            + "<div id=r style='position:relative;top:40px;height:100px'></div></div></div></div>",
            "#m{columns:2;column-gap:0;column-fill:auto;height:100px;width:200px}");
        Assert.Single(l.Pieces("r"));
        Assert.Equal(40, l["r"].Y, 2);
        Assert.Equal(100, l["r"].Height, 2);
    }

    [Fact]
    public void ABreakCanFallBetweenAFloatAndTheFormattingContextRootBelowIt()
    {
        // Break 3 section 4.1 class C: the root does not fit beside the float, so the room above it is a place to break.
        MulticolTests.Lay l = MulticolTests.Run("<div id=m><div style='height:90px'></div><div id=c><div id=f style='float:left;width:100%;height:5px'></div>"
            + "<div id=r style='display:flow-root;break-inside:avoid;width:50px;height:100px'></div></div></div>", "#m{columns:2;column-gap:0;column-fill:auto;height:100px;width:200px}");
        Assert.Equal(0, l["f"].X, 2);
        Assert.Equal(100, l["r"].X, 2);
        Assert.Equal(2, l.Pieces("c").Length);
    }

    [Fact]
    public void ABreakBeforeAClearingBoxDoesNotCutOffTheFloatsPushedToTheNextColumn()
    {
        // Break 3 section 5.2: what is cut at a break is empty room, and the floats moved to the next column are content.
        MulticolTests.Lay l = MulticolTests.Run("<div id=m><div style='height:100px'></div><div id=a style='float:right;width:10px;height:100px;contain:size'></div>"
            + "<div id=b style='float:left;width:40px;height:60px;contain:size'></div><div id=c style='clear:left;height:40px'></div></div>",
            "#m{columns:3;column-gap:0;column-fill:auto;height:120px;width:150px}");
        Assert.Equal(0, l["a"].Y, 2);
        Assert.Equal(0, l["b"].Y, 2);
        Assert.Equal(60, l["c"].Y, 2);
    }

    [Fact]
    public void ContentBelowAFloatPushedToTheNextColumnFollowsItThere()
    {
        // Break 3 section 4.1: the block after the float does not fit beside or below it, so it starts the column after the float's.
        MulticolTests.Lay l = MulticolTests.Run("<div id=m><div style='height:50px'></div><div style='float:left;width:100px;height:100px;break-inside:avoid'></div>"
            + "<div><div id=a style='display:flow-root;width:100%;height:50px'></div><div id=b style='display:flow-root;width:100%;height:50px'></div></div></div>",
            "#m{columns:4;column-gap:0;column-fill:auto;height:100px;width:400px;line-height:50px;orphans:1;widows:1}");
        Assert.Equal(0, l["a"].X, 2);
        Assert.Equal(200, l["b"].X, 2);
        Assert.Equal(0, l["b"].Y, 2);
    }

    [Fact]
    public void AnUnbreakableFloatBelowTopPaddingCanLeaveThatRoomBehind()
    {
        // Break 3 section 4.1 class C: the padding above the float ends the first column, and the float starts the next one.
        MulticolTests.Lay l = MulticolTests.Run("<div id=m><div style='padding-top:100px'><div id=f style='float:left;break-inside:avoid;width:100%;height:75px'></div><div style='display:flow-root;width:100%;height:10px'></div></div></div>",
            "#m{columns:2;column-gap:0;column-fill:auto;height:101px;width:200px}");
        Assert.Equal(100, l["f"].X, 2);
        Assert.Equal(0, l["f"].Y, 2);
    }

    [Fact]
    public void AFloatThatReachesPastAnEmptyHeightBlockIsCutIntoTheNextColumn()
    {
        // Break 3 section 5.1: the float overflows its block and fragments, whatever other columns the same document has.
        string columns = "#m,#n{columns:2;column-gap:0;column-fill:auto;height:50px;width:150px}";
        MulticolTests.Lay l = MulticolTests.Run("<div id=m><div id=o><div id=f style='float:left;width:50px'><div style='height:50px;contain:size'></div><div style='height:50px;contain:size'></div></div></div></div>"
            + "<div id=n><div style='height:100px'></div></div>", columns);
        Assert.Equal(2, l.Pieces("f").Length);
    }

    [Fact]
    public void AnUnbreakablePositionedBoxPulledAboveItsContainingBlockLiesInTheColumnWhereItStarts()
    {
        // Break 3 section 5.1: the containing block starts in the second column; the positioned box starts in the first.
        var l = MulticolTests.Run(Columns + "height:100px'><div style='height:120px'></div><div style='position:relative;overflow-y:clip;height:50px'>"
            + "<div style='position:absolute;contain:size;top:-50px;width:100%;height:10000px'>"
            + "<div id=g style='margin-left:100%;width:100%;height:30px'></div></div></div></div>");

        var piece = l.Pieces("g")[0];
        Assert.Equal(50, piece.X);
        Assert.Equal(70, piece.Y);
    }
}

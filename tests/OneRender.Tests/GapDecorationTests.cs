using OneRender.Image;
using OneRender.Style;
using OneRender.Tests.Support;

namespace OneRender.Tests;

/// <summary>Gap decorations (CSS Gaps 1): where the rules of grid, flex and multi-column containers are drawn, and how a hostile list is bounded.</summary>
public class GapDecorationTests
{
    private const string Reset = "<!DOCTYPE html><html><body style='margin:0'>";

    private static RgbaImage Render(string body, int size = 64) =>
        HtmlRender.ToImage(Reset + body, new HtmlRenderOptions { Width = size, Height = size });

    private static (byte, byte, byte) Px(RgbaImage img, int x, int y)
    {
        int o = ((y * img.Width) + x) * 4;
        return (img.Pixels[o], img.Pixels[o + 1], img.Pixels[o + 2]);
    }

    private static (byte, byte, byte) Red => (255, 0, 0);
    private static (byte, byte, byte) Blue => (0, 0, 255);
    private static (byte, byte, byte) White => (255, 255, 255);

    private const string Rules = "column-rule:4px solid red;row-rule:4px solid blue;";

    [Fact]
    public void AColumnRuleInAContinuedPieceWithItsOwnPaddingStartsBelowThePadding()
    {
        // Break 3 section 5.4 with Gaps 1 section 3: the inner container's second piece repeats its 10px padding, above its columns and rule.
        RgbaImage img = Render("<div style='width:210px;height:100px;columns:2;column-fill:auto;column-gap:10px'>"
            + "<div style='columns:2;column-gap:10px;padding:10px;box-decoration-break:clone;column-rule:2px solid blue'><div style='height:250px'></div></div></div>", 256);
        Assert.Equal(White, Px(img, 159, 4));
        Assert.Equal(Blue, Px(img, 159, 20));
    }

    [Fact]
    public void SubgridRowRulesFollowItsRowsAcrossAColumnBreak()
    {
        // The break cuts the gap after the first row, so the rows below move up and their rules with them: in the second column the
        // second row ends at 50 and the rule of the 20px gap after it is centred on 60 (Gaps 1 section 3 with Break 3 section 5.1).
        RgbaImage img = Render("<div style='width:320px;height:100px;columns:3;column-fill:auto;column-gap:10px'>"
            + "<div style='display:grid;grid-template-rows:90px 50px 50px;row-gap:20px'>"
            + "<div style='display:grid;grid-template-rows:subgrid;grid-row:1/-1;row-rule:10px solid blue'><div></div><div></div><div></div></div></div></div>", 320);
        Assert.Equal(Blue, Px(img, 160, 57));
        Assert.NotEqual(Blue, Px(img, 160, 67));
    }

    [Fact]
    public void AFixedHeightFlexContainerKeepsItsRuleLengthAcrossAColumnBreak()
    {
        // A break in the middle of the 20px row gap trims 10px and moves the items up, but the container's fixed height is still used
        // up in full, so the rule between the two lines runs 100px in each column (Gaps 1 section 3 with Break 3 section 5.1).
        RgbaImage img = Render("<div style='columns:2;column-width:100px;width:330px;height:150px'>"
            + "<div style='display:flex;flex-wrap:wrap;flex-direction:column;align-items:center;justify-content:center;border:2px solid #888;"
            + "column-gap:10px;row-gap:20px;width:90px;height:200px;column-rule:10px solid blue;row-rule:20px solid gold'>"
            + "<div style='width:30px;height:30px'></div><div style='width:30px;height:30px'></div><div style='width:30px;height:30px'></div><div style='width:30px;height:30px'></div><div style='width:30px;height:30px'></div><div style='width:30px;height:30px'></div><div style='width:30px;height:30px'></div><div style='width:30px;height:30px'></div></div></div>", 400);
        Assert.Equal(Blue, Px(img, 220, 95));
        Assert.Equal(White, Px(img, 220, 105));
        Assert.Equal(Blue, Px(img, 47, 90));
    }

    [Fact]
    public void ARowGapCutByAColumnBreakIsTruncatedInAGridWithNoItems()
    {
        // The first column ends inside the gap after the fifth row, so the second starts at the sixth row and the gap after that row is
        // centred 15px down (Break 3 section 5.1).
        RgbaImage img = Render("<div style='width:320px;height:92px;columns:3;column-fill:auto;column-gap:10px'>"
            + "<div style='display:grid;grid-template:repeat(13,10px)/1fr 1fr;row-gap:10px;row-rule:4px solid blue'></div></div>", 320);
        Assert.Equal(Blue, Px(img, 160, 15));
        Assert.Equal(White, Px(img, 160, 23));
    }

    [Fact]
    public void ASubgridInAGridOfSetHeightLosesTheGapAColumnBreakCuts()
    {
        // The break falls where the third row gap starts, so the fourth row starts the second column and the subgrid ends 20px down it.
        RgbaImage img = Render("<div style='width:200px;height:80px;columns:2;column-fill:auto;column-gap:0'>"
            + "<div style='display:grid;grid-template-rows:repeat(5,20px);row-gap:10px;height:140px'>"
            + "<div style='display:grid;grid-template-rows:subgrid;grid-row:2/5;background:red'></div></div></div>", 200);
        Assert.Equal(Red, Px(img, 150, 15));
        Assert.Equal(White, Px(img, 150, 25));
    }

    [Fact]
    public void AnOverlapJoinRuleEndingAtACutGapLeavesNothingInTheNextColumn()
    {
        // The rule of the row above the break reaches into the cut gap; drawn again in the second column, its translucent colour would
        // darken the top of the rule that belongs there.
        RgbaImage img = Render("<div style='width:690px;height:220px;columns:2;column-fill:auto;column-gap:0'>"
            + "<div style='display:grid;grid-template:repeat(3,100px)/repeat(3,100px);gap:20px;column-rule:6px solid rgba(128,0,0,.5);"
            + "row-rule:6px solid rgba(0,0,128,.5);rule-break:intersection;rule-inset:overlap-join;rule-visibility-items:between'>"
            + "<div style='grid-area:1/1/4/1'></div><div style='grid-area:1/2/1/4'></div><div></div><div></div><div></div><div></div></div></div>", 690);
        Assert.NotEqual(White, Px(img, 455, 60));
        Assert.Equal(Px(img, 455, 60), Px(img, 455, 8));
    }

    [Fact]
    public void AGridWithRowRulesStillMovesAnUnbreakableItemToTheNextColumn()
    {
        RgbaImage img = Render("<div style='width:200px;height:100px;columns:2;column-fill:auto;column-gap:0'>"
            + "<div style='display:grid;row-gap:10px;row-rule:4px solid blue'><div style='height:60px'></div>"
            + "<div style='height:60px;break-inside:avoid;background:red'></div></div></div>", 200);
        Assert.Equal(White, Px(img, 50, 85));
        Assert.Equal(Red, Px(img, 150, 30));
        Assert.Equal(Red, Px(img, 150, 55));
    }

    [Fact]
    public void GridRulesAreCenteredInTheGapsAndRowRulesPaintOverColumnRules()
    {
        RgbaImage img = Render("<div style='display:grid;grid-template:10px 10px/10px 10px;gap:10px;" + Rules + "'><div></div><div></div><div></div><div></div></div>");
        Assert.Equal(Red, Px(img, 15, 5));
        Assert.Equal(Blue, Px(img, 5, 15));
        Assert.Equal(Blue, Px(img, 15, 15)); // rule-overlap: row-over-column
        Assert.Equal(White, Px(img, 5, 5));
        Assert.Equal(White, Px(img, 11, 5)); // the rule is 4px wide in a 10px gap
    }

    [Fact]
    public void AnItemSpanningAGapInterruptsItsColumnRule()
    {
        RgbaImage img = Render("<div style='display:grid;grid-template:10px 10px 10px/10px 10px;gap:10px;column-rule:4px solid red'>"
            + "<div></div><div></div><div style='grid-row:2;grid-column:1/3'></div><div></div><div></div></div>", 64);
        Assert.Equal(Red, Px(img, 15, 5));
        Assert.Equal(White, Px(img, 15, 25));
        Assert.Equal(Red, Px(img, 15, 45));
    }

    [Fact]
    public void BetweenVisibilityLeavesGapsNextToEmptyCellsBare()
    {
        string grid = "<div style='display:grid;grid-template:10px 10px/10px 10px;gap:10px;column-rule:4px solid red;rule-visibility-items:";
        RgbaImage between = Render(grid + "between'><div></div></div>");
        Assert.Equal(White, Px(between, 15, 5));
        RgbaImage all = Render(grid + "all'><div></div></div>");
        Assert.Equal(Red, Px(all, 15, 5));
    }

    [Fact]
    public void InsetsShortenARuleAtItsEnds()
    {
        RgbaImage img = Render("<div style='display:grid;grid-template:10px 10px/10px 10px;gap:10px;column-rule:4px solid red;column-rule-inset:3px'><div></div><div></div><div></div><div></div></div>");
        Assert.Equal(White, Px(img, 15, 1));
        Assert.Equal(Red, Px(img, 15, 5));
    }

    [Fact]
    public void FlexColumnRulesFollowEachLineAndRowRulesRunTheFullWidth()
    {
        string item = "<div style='width:10px;height:10px'></div>";
        RgbaImage img = Render("<div style='display:flex;flex-wrap:wrap;width:30px;gap:10px;" + Rules + "'>" + item + item + item + "</div>");
        Assert.Equal(Red, Px(img, 15, 5));
        Assert.Equal(Blue, Px(img, 5, 15));
        Assert.Equal(Blue, Px(img, 25, 15)); // flex row rules do not break at the column gaps by default
        Assert.Equal(White, Px(img, 15, 25)); // the second line has one item and so no column gap
    }

    [Fact]
    public void ASubgridPaintsItsOwnRulesOverTheTracksItShares()
    {
        // The parent has no rules; the subgrid takes the two columns of the parent and brings its own column rule (Gaps 1 §3, Grid 2 §9).
        RgbaImage img = Render("<div style='display:grid;grid-template:10px/10px 10px 10px;gap:10px'>"
            + "<div style='display:grid;grid-column:2/4;grid-template-columns:subgrid;column-rule:4px solid red'><div></div><div></div></div></div>", 64);
        Assert.Equal(Red, Px(img, 35, 5));
        Assert.Equal(White, Px(img, 15, 5));
    }

    [Fact]
    public void RuleValuesStayInLogicalOrderRightToLeft()
    {
        RgbaImage img = Render("<div style='display:grid;grid-template:10px/10px 10px 10px;gap:10px;direction:rtl;width:50px;column-rule:4px solid;column-rule-color:red,blue'>"
            + "<div></div><div></div><div></div></div>", 64);
        // The first gap (red) is the one nearest the inline start, which is on the right.
        Assert.Equal(Red, Px(img, 35, 5));
        Assert.Equal(Blue, Px(img, 15, 5));
    }

    [Fact]
    public void AColumnRuleOfAVerticalFlexContainerIsHorizontalOnThePage()
    {
        // In vertical-lr the inline axis runs down, so the gap between two items of a line is a horizontal gap (Writing Modes 4 §7.1).
        RgbaImage img = Render("<div style='display:flex;writing-mode:vertical-lr;gap:10px;column-rule:4px solid red;width:64px'>"
            + "<div style='width:10px;height:10px'></div><div style='width:10px;height:10px'></div></div>", 64);
        Assert.Equal(Red, Px(img, 5, 15));
        Assert.Equal(White, Px(img, 15, 5));
    }

    [Fact]
    public void ARuleInAScrollContainerScrollsWithItsContent()
    {
        RgbaImage img = Render("<div style='overflow:hidden;width:20px;height:50px'><div style='display:grid;grid-template:10px/10px 10px;gap:10px;column-rule:4px solid red;width:30px;height:40px'><div></div><div></div></div></div>");
        Assert.Equal(Red, Px(img, 15, 5));
    }

    [Fact]
    public void ZIndexAppliesToGridItemsThatAreNotPositioned()
    {
        RgbaImage img = Render("<div style='display:grid;width:20px;height:20px'><div style='grid-area:1/1;z-index:2;background:blue'></div>"
            + "<div style='grid-area:1/1;background:red'></div></div>");
        Assert.Equal(Blue, Px(img, 5, 5));
    }

    [Fact]
    public void HostileValueListsAreRejectedWithoutHarm()
    {
        // A repeat() count past the bound makes the declaration invalid, so the color stays currentcolor (black).
        RgbaImage img = Render("<div style='display:grid;grid-template:10px/10px 10px;gap:10px;column-rule-style:solid;column-rule-width:4px;column-rule-color:repeat(99999999, red)'><div></div><div></div></div>");
        Assert.Equal(((byte)0, (byte)0, (byte)0), Px(img, 15, 5));
        // A long literal list is fine and the first gap takes its first value.
        RgbaImage ok = Render("<div style='display:grid;grid-template:10px/10px 10px;gap:10px;column-rule-style:solid;column-rule-width:4px;column-rule-color:red,blue,red'><div></div><div></div></div>");
        Assert.Equal(Red, Px(ok, 15, 5));
    }

    [Fact]
    public void ColumnRuleValuesAreAssignedToGapsInFlowOrder()
    {
        RgbaImage img = Render("<div style='display:grid;grid-template:10px/10px 10px 10px;gap:10px;column-rule-style:solid;column-rule-width:4px;column-rule-color:red,blue'><div></div><div></div><div></div></div>", 64);
        Assert.Equal(Red, Px(img, 15, 5));
        Assert.Equal(Blue, Px(img, 35, 5));
    }

    [Fact]
    public void MulticolRulesBreakBetweenRowsOfColumnsOnlyWhereTheContainerWraps()
    {
        RgbaImage img = Render("<div style='column-count:2;column-gap:20px;column-rule:4px solid red;width:60px'>"
            + "<div style='height:20px;background:white;break-after:column;break-inside:avoid'></div>"
            + "<div style='height:20px;break-inside:avoid'></div></div>");
        Assert.Equal(Red, Px(img, 30, 10));
        Assert.Equal(White, Px(img, 30, 30));
    }

    [Fact]
    public void AColumnRuleThatEndsAtARowGapABreakCutsRunsToTheBreak()
    {
        // Gaps 1 section 3 with Break 3 section 5.1: the row gap from 220 to 240 has no decoration of its own and the second column
        // ends inside it, so the rule beside the second row runs to the bottom of the column.
        RgbaImage img = Render("<div style='width:660px;height:115px;columns:3;column-fill:auto;column-gap:0'>"
            + "<div style='display:grid;grid-template:repeat(3,100px)/repeat(3,40px);gap:20px;column-rule:6px solid blue;rule-visibility-items:between'>"
            + "<div></div><div></div><div></div><div></div><div></div></div></div>", 320);
        Assert.Equal(Blue, Px(img, 270, 112));
    }

    [Fact]
    public void AContinuedFlexLineDoesNotDecorateTheGapBeforeAnItemThatEnded()
    {
        // Only the second and fourth items reach the second column: the gap left of the second is the one decorated there, in its color.
        RgbaImage img = Render("<div style='columns:2;column-gap:10px;column-fill:auto;height:50px;width:390px'>"
            + "<div style='display:flex;flex-direction:row-reverse;width:190px;column-gap:10px;column-rule:10px solid;column-rule-color:red,blue,red'>"
            + "<div style='width:40px;height:40px'></div><div style='width:40px;height:80px'></div>"
            + "<div style='width:40px;height:40px'></div><div style='width:40px;height:80px'></div></div></div>", 400);
        Assert.Equal(Blue, Px(img, 295, 10));
        Assert.Equal(White, Px(img, 245, 10));
        Assert.Equal(White, Px(img, 345, 10));
    }
}

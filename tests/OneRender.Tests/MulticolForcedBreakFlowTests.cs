using OneImage;
using OneRender.Image;
using OneRender.Interaction;
using OneRender.Painting;
using Xunit;

namespace OneRender.Tests;

/// <summary>Forced breaks use up their column, and what overflows a box of a set height is a flow of its own.</summary>
public sealed class MulticolForcedBreakFlowTests
{
    private const uint Lime = 0x00FF00, White = 0xFFFFFF;

    private const string Outer = "<div style='columns:2;column-gap:0;column-fill:auto;width:100px;height:100px;background:white'>";

    private static uint PixelAt(string body, int x, int y)
    {
        var fonts = FontProviders.CreateDefault();
        InteractivePage page = InteractivePage.Create("<!DOCTYPE html><style>body{margin:0;background:white}</style>" + body,
            new HtmlPageOptions(fonts) { ViewportWidth = 200, ViewportHeight = 200 });
        var list = new RetainedDisplayList();
        page.Repaint(new Painter(), list, new PaintOptions(200, 200) { Fonts = fonts });
        RgbaImage image = DisplayListRasterizer.Render(list.Current, 200, 200);
        int at = ((y * image.Width) + x) * 4;
        return (uint)((image.Pixels[at] << 16) | (image.Pixels[at + 1] << 8) | image.Pixels[at + 2]);
    }

    // CSS Break 3 section 2.1: the box keeps its height, so what follows it stays in the first column although a child broke to the second.
    [Fact]
    public void AForcedBreakInTheOverflowOfAFixedHeightDoesNotMoveWhatFollowsTheBox()
    {
        const string body = Outer + "<div style='height:40px'><div style='height:20px'></div><div style='break-before:column;height:10px;background:lime'></div></div>"
            + "<div style='height:20px;background:lime'></div></div>";
        Assert.Equal(Lime, PixelAt(body, 25, 50));
        Assert.Equal(Lime, PixelAt(body, 75, 5));
        Assert.Equal(White, PixelAt(body, 75, 50));
    }

    // CSS Break 3 section 5.2: the margin after a forced break is kept, a negative one too, and the box stays in the column after the break.
    [Fact]
    public void ANegativeMarginAfterAForcedBreakReachesAboveItsColumn()
    {
        const string body = "<div style='height:50px'></div>" + Outer
            + "<div style='display:flex;flex-direction:column'><div style='flex:none;height:150px'></div>"
            + "<div style='flex:none;break-before:column;margin-top:-40px;height:60px;background:lime'></div></div></div>";
        // The second column is used up by the break, so there is a third one, and the box starts 40px above it.
        Assert.Equal(Lime, PixelAt(body, 125, 20));
        Assert.Equal(Lime, PixelAt(body, 125, 60));
        Assert.Equal(White, PixelAt(body, 75, 60));
    }

    // CSS Flexbox 1 section 12: the lines of a column container lie side by side, so a break in one uses up its column without moving the other.
    [Fact]
    public void TheLinesOfAColumnFlexContainerBreakOnTheirOwn()
    {
        const string body = Outer + "<div style='display:flex;flex-direction:column;flex-wrap:wrap;align-content:flex-start;height:200px'>"
            + "<div style='width:10px;height:40px;background:lime'></div><div style='break-before:column;width:10px;height:100px;background:lime'></div>"
            + "<div style='width:10px;height:100px;background:lime'></div><div style='width:10px;height:100px;background:lime'></div></div></div>";
        Assert.Equal(White, PixelAt(body, 5, 60));
        Assert.Equal(Lime, PixelAt(body, 55, 60));
        Assert.Equal(Lime, PixelAt(body, 15, 60));
    }

    // Multicol 1 section 6.1 with CSS2 section 8.3: a spanner's negative margin overlaps the columns before it.
    [Fact]
    public void ASpannerWithANegativeMarginOverlapsTheColumnsBeforeIt()
    {
        const string body = "<div style='columns:2;column-gap:0;width:100px'><div style='height:100px'></div>"
            + "<div style='column-span:all;margin-top:-30px;height:20px;background:lime'></div></div>";
        Assert.Equal(Lime, PixelAt(body, 75, 25));
        Assert.Equal(White, PixelAt(body, 75, 45));
    }

    // CSS Break 3 section 4: the break uses up the first column, so a positioned box that lies in the room left of it stays there.
    [Fact]
    public void APositionedBoxInTheRoomAForcedBreakLeavesStaysInThatColumn()
    {
        const string body = Outer + "<div style='position:relative'><div style='position:absolute;top:50px;left:0;width:10px;height:30px;background:lime'></div>"
            + "<div style='break-after:column;height:50px'></div><div style='height:40px'></div></div></div>";
        Assert.Equal(Lime, PixelAt(body, 5, 65));
        Assert.Equal(White, PixelAt(body, 55, 65));
    }

    // A flex item is laid out on trial to size it; what the trial's breaks moved must not be remembered for the real layout.
    [Theory]
    [InlineData("<div style='display:flex'><div>", "</div></div>")]
    [InlineData("<div style='display:inline-block'>", "</div>")]
    [InlineData("<table style='border-spacing:0'><td style='padding:0'>", "</td></table>")]
    public void ColumnsLaidOutOnTrialBreakAsTheyDoAlone(string open, string close)
    {
        string body = open + Outer + "<div style='height:40px'><div style='height:20px'></div><div style='break-before:column;height:10px;background:lime'></div></div>"
            + "<div style='height:20px;background:lime'></div></div>" + close;
        Assert.Equal(Lime, PixelAt(body, 25, 50));
        Assert.Equal(Lime, PixelAt(body, 75, 5));
        Assert.Equal(White, PixelAt(body, 75, 50));
    }

    // The reshaping costs more than linearly in depth, so past a bound the columns are cut without it: the strip is cut at the break,
    // and what follows the box of a set height goes to the second column with it.
    [Theory]
    [InlineData(40, Lime)]
    [InlineData(80, White)]
    public void DeeplyNestedContentIsNotReshaped(int depth, uint underTheBox)
    {
        var open = new System.Text.StringBuilder();
        var close = new System.Text.StringBuilder();
        for (int i = 0; i < depth; i++)
        {
            open.Append("<div>");
            close.Append("</div>");
        }

        string body = Outer + "<div style='height:40px'>" + open + "<div style='height:20px'></div><div style='break-before:column;height:10px'></div>"
            + close + "</div><div style='height:20px;background:lime'></div></div>";
        Assert.Equal(underTheBox, PixelAt(body, 25, 50));
    }

    // Multicol 1 section 6.1: what overflows a box of a set height ahead of a spanner inside it is in the columns before the spanner.
    [Fact]
    public void ContentOverflowingAFixedHeightAheadOfASpannerIsBalancedAboveIt()
    {
        const string body = "<div style='columns:2;column-gap:0;width:100px'><div style='height:10px'><div style='break-inside:avoid;height:60px'></div>"
            + "<div style='break-inside:avoid;height:20px'></div><div style='break-before:avoid;break-inside:avoid;height:40px'></div>"
            + "<div style='break-inside:avoid;width:200%;margin-left:-100%;height:20px;background:lime'></div>"
            + "<div style='column-span:all;height:10px'></div></div><div style='height:20px;background:lime'></div></div>";
        Assert.Equal(Lime, PixelAt(body, 25, 70));
        Assert.Equal(Lime, PixelAt(body, 75, 70));
        Assert.Equal(White, PixelAt(body, 25, 85));
        Assert.Equal(Lime, PixelAt(body, 75, 95));
    }

    // Multicol 1 section 7.1: a positioned box whose static position is at the very end of the row before a spanner is balanced with that row.
    [Fact]
    public void APositionedBoxAtTheEndOfARowBeforeASpannerIsBalancedWithIt()
    {
        const string body = "<div style='columns:2;column-gap:0;width:100px'><div style='position:relative'><div style='height:100px'></div>"
            + "<div style='position:absolute;width:30px;height:100px;background:lime'></div></div><div style='column-span:all;height:5px'></div>"
            + "<div style='height:40px'></div></div>";
        Assert.Equal(Lime, PixelAt(body, 65, 10));
        Assert.Equal(White, PixelAt(body, 15, 150));
    }

    // CSS Break 3 section 5.2: the margin a flex item keeps past the column is dropped at the break, and a positioned box after the
    // container has its static position in the column the item ends in.
    [Fact]
    public void TheMarginOfAFlexItemIsDroppedAtAColumnBreak()
    {
        const string body = Outer + "<div style='display:flex'><div style='margin-bottom:80px'><div style='height:50px'></div></div></div>"
            + "<div style='position:absolute;top:50px;width:20px;height:20px;background:lime'></div><div style='height:30px;width:30px;background:lime'></div></div>";
        Assert.Equal(Lime, PixelAt(body, 55, 5));
        Assert.Equal(Lime, PixelAt(body, 5, 55));
        Assert.Equal(White, PixelAt(body, 55, 55));
    }

    // CSS Tables 3 section 6.2: a repeated footer takes its room from the rows, not from a positioned box, which the column alone cuts.
    [Fact]
    public void APositionedBoxIsNotCutByTheRoomARepeatedFooterTakes()
    {
        const string body = "<div style='columns:4;column-gap:0;column-fill:auto;width:100px;height:100px'><div style='position:relative;display:table;width:100%'>"
            + "<div style='position:absolute;top:70px;left:25px;width:25px;height:30px;background:lime'></div>"
            + "<div style='display:table-row;break-after:column'><div style='height:130px'></div></div><div style='height:160px'></div>"
            + "<div style='display:table-footer-group;break-inside:avoid'><div style='height:20px'></div></div></div></div>";
        Assert.Equal(Lime, PixelAt(body, 37, 90));
    }

    // CSS Break 3 section 5.1: a positioned box placed by its static position in a flex container is cut where the column ends.
    [Fact]
    public void APositionedBoxAtItsStaticPositionInAFlexContainerIsCutByTheColumns()
    {
        const string body = Outer + "<div style='position:relative;display:flex;flex-direction:column;justify-content:center;height:200px'>"
            + "<div style='position:absolute;width:30px;height:100px;background:lime'></div></div></div>";
        Assert.Equal(Lime, PixelAt(body, 15, 75));
        Assert.Equal(Lime, PixelAt(body, 65, 25));
        Assert.Equal(White, PixelAt(body, 15, 125));
    }
}

using OneRender.Image;
using OneRender.Interaction;
using OneRender.TestSupport;
using Xunit;

namespace OneRender.Tests;

/// <summary>Ratios carried across axes in flex and grid items, single-axis scroll containers and reversed vertical scrolling.</summary>
public class FlexRatioAndScrollAxisTests
{
    private static InteractivePage Page(string html) => Ix.Page("<style>body{margin:0}</style>" + html, 800, 600);

    private static (double, double) SizeOf(InteractivePage p, string id)
    {
        var r = p.Layout.GetBoundingClientRect(Ix.Id(p, id));
        return (r.Width, r.Height);
    }

    // Flexbox section 9.4 step 7: the flexed main size of a replaced item reaches its auto cross size through the natural ratio, inside min and max.
    [Theory]
    [InlineData("column", "", 40, 40)]
    [InlineData("column", "max-height:30px", 30, 30)]
    [InlineData("row", "", 40, 40)]
    [InlineData("row", "max-height:10px", 40, 10)]
    [InlineData("row", "width:10px;min-height:30px", 40, 40)]
    public void AFlexedReplacedItemTakesItsCrossSizeFromItsMainSize(string direction, string css, double width, double height)
    {
        InteractivePage p = Page("<div style='display:flex;width:40px;height:40px;align-items:flex-start;flex-direction:" + direction
            + "'><canvas id=i width=10 height=10 style='flex:1;min-width:0;min-height:0;" + css + "'></canvas></div>");
        Assert.Equal((width, height), SizeOf(p, "i"));
    }

    // Grid 2 section 6.2: the percentage height of an orthogonal item is cyclic while auto rows are sized, ratio or not.
    [Fact]
    public void AnOrthogonalItemWithARatioDoesNotSizeItsRowFromTheViewport()
    {
        InteractivePage p = Page("<div style='display:inline-grid;width:24px;height:32px'><div id=a style='writing-mode:vertical-rl;height:100%;aspect-ratio:1/2;justify-self:start'></div></div>");
        Assert.Equal((16.0, 32.0), SizeOf(p, "a"));
    }

    // Flexbox section 4.5 and CSS Overflow 4 section 3.1: the automatic minimum is zero only on an axis that scrolls.
    [Theory]
    [InlineData("overflow-x:hidden;overflow-y:clip", 0)]
    [InlineData("overflow-x:clip;overflow-y:hidden", 100)]
    public void ASingleAxisScrollContainerKeepsItsMinimumOnTheClippedAxis(string overflow, double width)
    {
        InteractivePage p = Page("<div style='display:flex;width:0;align-items:flex-start'><div id=a style='" + overflow + "'><div style='width:100px;height:10px'></div></div></div>");
        Assert.Equal(width, SizeOf(p, "a").Item1);
    }

    // CSSOM View section 6: overflow toward the side of a vertical frame's scrollbar is measured from where the content stands.
    [Theory]
    [InlineData("vertical-rl", "column-reverse", 250, 130)]
    [InlineData("sideways-lr", "row", 130, 250)]
    [InlineData("sideways-lr", "row-reverse", 130, 250)]
    public void AReversedVerticalScrollerCountsItsScrollbarOnce(string mode, string direction, int width, int height)
    {
        InteractivePage p = Page("<div id=c style='display:flex;width:100px;height:100px;padding:10px;gap:10px;align-items:flex-start;overflow:scroll;writing-mode:" + mode
            + ";flex-direction:" + direction + "'><div style='min-width:110px;min-height:110px'></div><div style='min-width:110px;min-height:110px'></div></div>");
        Assert.Equal((width, height), (p.Layout.ScrollWidth(Ix.Id(p, "c")), p.Layout.ScrollHeight(Ix.Id(p, "c"))));
    }

    // Grid 2 section 7.2.3.2 and CSS2 section 10.7: a min-height above the max-height or the height is the space the rows repeat over.
    [Theory]
    [InlineData("")]
    [InlineData("height:100px")]
    [InlineData("height:min-content")]
    public void AutoRepeatedRowsCoverAMinimumHeightThatWins(string height)
    {
        InteractivePage p = Page("<div style='display:grid;grid-template-rows:repeat(auto-fill,50px);max-height:50px;min-height:125px;width:100px;" + height
            + "'><div id=a style='grid-row:-2'></div></div>");
        Assert.Equal(50, p.Layout.GetBoundingClientRect(Ix.Id(p, "a")).Y);
    }

    // Box Alignment 3 section 9.3: a spanning box shares baselines in the column its own block flow starts in.
    [Theory]
    [InlineData("baseline", 100)]
    [InlineData("last baseline", 10)]
    public void ASpanningOrthogonalItemSharesTheBaselineOfItsStartColumn(string align, double x)
    {
        string margin = align == "baseline" ? "margin-right:10px" : "margin-left:10px";
        InteractivePage p = Page("<div style='display:grid;grid-template:50px 50px/50px 50px 50px;width:200px;line-height:20px'>"
            + "<div style='writing-mode:vertical-rl;justify-self:" + align + ";grid-row:1;grid-column:" + (align == "baseline" ? 3 : 1) + ";" + margin + "'>a<br>b</div>"
            + "<div id=a style='writing-mode:vertical-rl;justify-self:" + align + ";grid-row:2;grid-column:span 3'>a<br>b</div></div>");
        Assert.Equal(x, p.Layout.GetBoundingClientRect(Ix.Id(p, "a")).X);
    }
}

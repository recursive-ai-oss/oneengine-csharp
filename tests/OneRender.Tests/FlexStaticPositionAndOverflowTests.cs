using OneRender.Image;
using OneRender.Interaction;
using OneRender.TestSupport;
using OneRender.Tests.Support;
using Xunit;

namespace OneRender.Tests;

/// <summary>Static positions, scroll origins and definite sizes around flex and grid containers.</summary>
public class FlexStaticPositionAndOverflowTests
{
    private static InteractivePage Page(string html) => Ix.Page("<style>body{margin:0}</style>" + html, 800, 600);

    // CSS Position 3 section 4 and Box Alignment 3 section 9.2: inside an inline box the rectangle has no width and the height of the line.
    [Theory]
    [InlineData("end", -10, 18)]
    [InlineData("center", -5, 19)]
    public void APositionedBoxInAnInlineBoxAlignsAtItsStaticPosition(string align, double x, double y)
    {
        InteractivePage p = Page("<div style='line-height:20px'><span>x<div id=a style='position:absolute;width:10px;height:22px;justify-self:" + align + ";align-self:" + align + "'></div></span></div>");
        var r = p.Layout.GetBoundingClientRect(Ix.Id(p, "a"));
        Assert.Equal((x, y), (r.X, r.Y));
    }

    // Box Alignment 3 section 9.1: baseline and last baseline have nothing to share at a static position and fall back to start and end.
    [Theory]
    [InlineData("baseline", 0)]
    [InlineData("last baseline", 40)]
    public void ABaselineAlignedStaticPositionFallsBack(string align, double y)
    {
        InteractivePage p = Page("<div style='display:flex;flex-wrap:wrap-reverse;position:relative;width:50px;height:50px'><div id=a style='position:absolute;width:10px;height:10px;align-self:" + align + "'></div></div>");
        Assert.Equal(y, p.Layout.GetBoundingClientRect(Ix.Id(p, "a")).Y);
    }

    // CSSOM View section 6: the padding at the end of the scrollable area follows the start edge of each reversed axis.
    [Theory]
    [InlineData("flex-wrap:wrap-reverse", 130, 250)]
    [InlineData("writing-mode:vertical-rl;flex-direction:row-reverse", 130, 250)]
    [InlineData("writing-mode:sideways-lr", 130, 250)]
    [InlineData("writing-mode:vertical-lr;flex-wrap:wrap-reverse", 250, 130)]
    public void AReversedFlexContainerScrollsTowardItsStart(string css, int width, int height)
    {
        InteractivePage p = Page("<div id=c style='display:flex;width:100px;height:100px;padding:10px;gap:10px;align-items:flex-start;overflow:hidden;" + css + "'>"
            + "<div style='min-width:110px;min-height:110px'></div><div style='min-width:110px;min-height:110px'></div></div>");
        Assert.Equal((width, height), (p.Layout.ScrollWidth(Ix.Id(p, "c")), p.Layout.ScrollHeight(Ix.Id(p, "c"))));
    }

    [Fact]
    public void AWrappedColumnItemIsFittedToItsLine()
    {
        InteractivePage p = Page("<div style='display:flex;flex-flow:column wrap;width:100px'><div id=a style='align-self:start'><div style='float:left;width:100px;height:10px'></div><div style='float:left;width:100px;height:10px'></div></div><div style='width:200px'></div></div>");
        Assert.Equal(200, p.Layout.GetBoundingClientRect(Ix.Id(p, "a")).Width);
    }

    [Fact]
    public void AWrappingRowIsAsWideAsItsWidestItem()
    {
        InteractivePage p = Page("<div id=c style='display:flex;flex-wrap:wrap;width:max-content'><div style='width:100px'></div><div style='margin-left:-10px'></div></div>");
        Assert.Equal(100, p.Layout.GetBoundingClientRect(Ix.Id(p, "c")).Width);
    }

    [Fact]
    public void AGridItemClampsACalcPercentageHeight()
    {
        InteractivePage p = Page("<div style='display:grid;grid-template-rows:7px;justify-items:start;align-items:start'><div id=a style='min-height:calc(2px + 100%);max-height:calc(2px + 100%)'><div style='height:30px'></div></div></div>");
        Assert.Equal(9, p.Layout.GetBoundingClientRect(Ix.Id(p, "a")).Height);
    }

    // Flexbox section 9.8: the stretched or flexed height of an item is definite for a relative offset inside its inline content.
    [Theory]
    [InlineData("flex-wrap:wrap", "")]
    [InlineData("flex-direction:column;height:300px", "flex:1")]
    public void ARelativeInlineBoxUsesTheSettledHeightOfAFlexItem(string container, string item)
    {
        InteractivePage p = Page("<div style='display:flex;" + container + "'><div style='" + item + "'><span id=a style='position:relative;top:50%'>x</span></div><div style='height:300px;width:10px;flex:none'></div></div>");
        double y = p.Layout.GetBoundingClientRect(Ix.Id(p, "a")).Y;
        Assert.InRange(y, item.Length == 0 ? 149 : -1, item.Length == 0 ? 152 : 152);
    }

    [Fact]
    public void AStretchedQuirksFlexItemIsThePercentageBasisOfWhatIsInside()
    {
        InteractivePage p = InteractivePage.Create("<div style='height:100px'><div style='display:flex'><div><div id=a style='height:100%;min-height:10px;width:50px;display:inline-block;vertical-align:top'></div><div style='height:50px;width:50px;display:inline-block;vertical-align:top'></div></div></div></div>",
            new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 800, ViewportHeight = 600 });
        Assert.Equal(50, p.Layout.GetBoundingClientRect(Ix.Id(p, "a")).Height);
    }

    // HTML section 15.3.13: the overflow, the minimum height and the padding of a fieldset are shared with its anonymous content box.
    [Theory]
    [InlineData("<div style='display:flex;flex-direction:column;height:100px;width:100px'><fieldset id=a style='margin:0;border:0;padding:0;overflow:hidden;flex-grow:1'><div style='height:200px'></div></fieldset></div>", 100, 100)]
    [InlineData("<fieldset id=a style='margin:0;border:0;padding:10px;height:80px;width:fit-content'><div style='display:inline-block;height:100%;aspect-ratio:1'></div></fieldset>", 100, 100)]
    [InlineData("<fieldset id=a style='margin:0;border:0;padding:0;width:200px;aspect-ratio:20/1'><div style='height:60px'></div></fieldset>", 200, 60)]
    public void AFieldsetSharesItsSizesWithItsContentBox(string html, double width, double height)
    {
        InteractivePage p = Page(html);
        var r = p.Layout.GetBoundingClientRect(Ix.Id(p, "a"));
        Assert.Equal((width, height), (r.Width, r.Height));
    }

    [Fact]
    public void AFieldsetMinimumHeightDoesNotCentreAColumn()
    {
        InteractivePage p = Page("<fieldset style='display:flex;flex-direction:column;justify-content:center;margin:0;border:0;padding:0;min-height:200px'><div id=a style='height:100px'></div></fieldset>");
        Assert.Equal(0, p.Layout.GetBoundingClientRect(Ix.Id(p, "a")).Y);
    }

    // CSSOM View section 6: an item's margin and the padding before it stay reachable past the start edge of a reversed column.
    [Fact]
    public void AReversedColumnReachesTheMarginAndPaddingBeforeItsItem()
    {
        InteractivePage p = Page("<div id=c style='display:flex;flex-direction:column-reverse;width:60px;height:60px;padding:10px;overflow:hidden'>"
            + "<div style='flex:none;margin:20px;width:30px;height:30px'></div></div>");
        Assert.Equal(90, p.Layout.ScrollHeight(Ix.Id(p, "c")));
    }

    // CSS Position 3 section 5.3: a table stretches between insets only when asked to, and never below its content.
    [Theory]
    [InlineData("align-self:stretch", 10, 30)]
    [InlineData("justify-self:stretch", 30, 20)]
    [InlineData("", 10, 20)]
    public void AnAbsoluteTableStretchesWhenItSaysSo(string css, double width, double height)
    {
        InteractivePage p = Page("<div style='position:relative;width:40px;height:40px'><div id=a style='display:table;position:absolute;inset:5px;" + css
            + "'><div style='width:10px;height:20px'></div></div></div>");
        Layout.Rect r = p.Layout.GetBoundingClientRect(Ix.Id(p, "a"));
        Assert.Equal((width, height), (r.Width, r.Height));
    }
}

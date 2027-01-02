using OneRender.Interaction;
using OneRender.TestSupport;
using Xunit;

namespace OneRender.Tests;

/// <summary>Multicol 1 section 6.1: a spanner is a formatting context of its own, and its margins stay apart from the column content's.</summary>
public class MulticolSpannerMarginTests
{
    private const string Head = "<!DOCTYPE html><style>body{margin:0;font:20px/1 monospace}.m{column-count:2;column-gap:0;width:200px}"
        + ".s{column-span:all;height:10px;margin:20px 0}.b{height:40px}</style>";

    private static Layout.Rect Box(InteractivePage p, string id) => p.Layout.GetBoundingClientRect(Ix.Id(p, id));

    [Fact]
    public void TheMarginOfWhatFollowsASpannerStaysInTheFirstColumn()
    {
        InteractivePage p = Ix.Page(Head + "<div class=m><div class=s></div><div class=b id=a style='margin-top:20px'></div><div class=b id=b></div>"
            + "<div class=b id=c style='height:20px'></div></div>", 800, 600);
        Assert.Equal(70, Box(p, "a").Y, 2);
        Assert.Equal(50, Box(p, "b").Y, 2);
        Assert.Equal(90, Box(p, "c").Y, 2);
    }

    [Fact]
    public void AdjoiningSpannersCollapseTheirMarginsAndABlockBetweenKeepsThemApart()
    {
        InteractivePage p = Ix.Page(Head + "<div class=m><div class=s></div><div class=s id=a></div><div><div class=s id=b></div></div></div>", 800, 600);
        Assert.Equal(50, Box(p, "a").Y, 2);
        Assert.Equal(100, Box(p, "b").Y, 2);
    }
}

/// <summary>Multicol 1 section 6: a spanner's containing block is the multi-column container.</summary>
public class MulticolSpannerContainingBlockTests
{
    [Fact]
    public void APositionedBoxInASpannerPassesOverThePositionedBoxAroundTheSpanner()
    {
        InteractivePage p = Ix.Page("<!DOCTYPE html><style>body{margin:0}</style><div style='height:40px'></div><div style='columns:3;width:300px'>"
            + "<div style='position:relative'><div style='column-span:all;height:50px'><div id=a style='position:absolute;top:0;left:0;width:10px;height:10px'></div></div></div></div>", 800, 600);
        Assert.Equal(0, p.Layout.GetBoundingClientRect(Ix.Id(p, "a")).Y, 1);
    }
}

/// <summary>Fragmentation 3 section 5.1: a positioned box that escapes a scroll container with no block size is fragmented.</summary>
public class MulticolEscapingPositionedTests
{
    [Fact]
    public void ABoxThatEscapesAnEmptyScrollerIsSplitAcrossTheColumns()
    {
        InteractivePage p = Ix.Page("<!DOCTYPE html><style>body{margin:0}</style><div style='columns:2;column-gap:0;width:100px'><div style='position:relative;height:200px'>"
            + "<div style='overflow:hidden'><div id=a style='position:absolute;width:100%;height:200px'></div></div></div></div>", 800, 600);
        var rects = new Layout.Rect[8];
        Assert.Equal(2, p.Layout.GetClientRects(Ix.Id(p, "a"), rects));
        Assert.Equal(100, rects[1].Height, 1);
    }
}

/// <summary>Multicol 1 section 6: a spanner interrupts the containing block of a positioned box, which runs on after it.</summary>
public class MulticolSplitContainingBlockTests
{
    [Fact]
    public void ABoxPlacedFromTheBottomOfABlockASpannerSplitIsCutByTheColumnsAfterTheSpanner()
    {
        InteractivePage p = Ix.Page("<!DOCTYPE html><style>body{margin:0}</style><div style='columns:4;column-gap:0;width:100px'><div style='position:relative'>"
            + "<div style='height:400px'></div><div id=a style='position:absolute;bottom:0;height:400px;width:25px'></div>"
            + "<div style='column-span:all;height:5px'></div><div style='height:400px'></div></div></div>", 800, 600);
        var rects = new Layout.Rect[8];
        Assert.Equal(4, p.Layout.GetClientRects(Ix.Id(p, "a"), rects));
        Assert.Equal(105, rects[0].Y, 1);
        Assert.Equal(75, rects[3].X, 1);
    }
}

using OneRender.Interaction;
using OneRender.TestSupport;
using Xunit;

namespace OneRender.Tests;

/// <summary>Fragmentation 3 section 5.1 with Multicol 1 section 7: balancing cuts floats that may break.</summary>
public class MulticolFloatBalanceTests
{
    private static double Height(string html)
    {
        InteractivePage p = Ix.Page("<!DOCTYPE html><style>body{margin:0}</style>" + html, 800, 600);
        return p.Layout.GetBoundingClientRect(Ix.Id(p, "m")).Height;
    }

    [Fact]
    public void ATallEmptyFloatIsSharedAmongTheColumns() =>
        Assert.Equal(100, Height("<div id=m style='columns:4;width:100px'><div style='float:left;width:10px;height:400px'></div><br clear=all></div>"), 2);

    [Fact]
    public void FloatsThatMayBreakMakeRoomForOneThatMayNot() =>
        Assert.Equal(100, Height("<div id=m style='columns:2'><span><div style='float:left;width:100%;height:60px'></div>"
            + "<div style='clear:left;float:left;width:100%;contain:size;height:40px'></div><div style='clear:left;float:left;width:100%;height:90px'></div></span></div>"), 1);
}

/// <summary>Multicol 2: content that cannot break overflows the columns of a zero-height row instead of being sliced.</summary>
public class MulticolZeroColumnHeightTests
{
    [Fact]
    public void EachZeroHeightColumnHoldsOneMonolithicBox()
    {
        InteractivePage p = Ix.Page("<!DOCTYPE html><style>body{margin:0}.b{contain:size;height:20px}</style><div style='columns:2 / 0;width:100px;gap:20px 0;column-fill:auto'>"
            + "<div class=b></div><div class=b></div><div class=b id=c></div></div>", 800, 600);
        var rects = new Layout.Rect[64];
        Assert.Equal(1, p.Layout.GetClientRects(Ix.Id(p, "c"), rects));
        Assert.Equal((0, 20), (rects[0].X, rects[0].Y));
    }
}

/// <summary>Multicol 2 section 4.2: each row of a wrapped, balanced container is balanced on its own.</summary>
public class MulticolWrappedRowExtentTests
{
    [Fact]
    public void ABoxCutByAForcedBreakFillsOnlyTheBalancedHeightOfItsRow()
    {
        InteractivePage p = Ix.Page("<!DOCTYPE html><style>body{margin:0}</style><div style='columns:2;column-height:40px;column-wrap:wrap;width:100px;gap:0'>"
            + "<div id=a><div style='height:10px'></div><div style='break-before:column;height:10px'></div><div style='break-before:column;height:10px'></div></div></div>", 800, 600);
        var rects = new Layout.Rect[64];
        Assert.True(p.Layout.GetClientRects(Ix.Id(p, "a"), rects) >= 3);
        Assert.Equal(10, rects[0].Height, 2);
    }
}

/// <summary>Fragmentation 3 section 4: an empty nested multi-column container after a float it clears is split by the outer columns.</summary>
public class NestedMulticolAfterFloatTests
{
    [Fact]
    public void TheClearingContainerContinuesInTheNextOuterColumn()
    {
        InteractivePage p = Ix.Page("<!DOCTYPE html><style>body{margin:0}</style><div style='columns:4;column-gap:0;column-fill:auto;width:100px;height:100px'>"
            + "<div style='float:left;width:100%;height:200px'></div><div id=i style='clear:left;columns:2;column-fill:auto;height:200px'></div></div>", 800, 600);
        var rects = new Layout.Rect[64];
        Assert.Equal(2, p.Layout.GetClientRects(Ix.Id(p, "i"), rects));
        Assert.Equal((50, 75), (rects[0].X, rects[1].X));
    }
}

/// <summary>Multicol 1 section 7 and Fragmentation 3 section 5.1: balanced columns hold what overflows a box of a set height.</summary>
public class MulticolOverflowBalanceTests
{
    [Fact]
    public void ContentOverflowingAFixedHeightBlockIsSharedAmongTheColumns()
    {
        InteractivePage p = Ix.Page("<!DOCTYPE html><style>body{margin:0}</style><div id=m style='columns:2;column-gap:0;width:100px'>"
            + "<div style='height:20px'><div id=c style='height:200px'></div></div></div>", 800, 600);
        Assert.Equal(100, p.Layout.GetBoundingClientRect(Ix.Id(p, "m")).Height, 1);
        var rects = new Layout.Rect[8];
        Assert.Equal(2, p.Layout.GetClientRects(Ix.Id(p, "c"), rects));
        Assert.Equal((50, 0, 100), (rects[1].X, rects[1].Y, rects[1].Height));
    }
}

/// <summary>Fragmentation 3 section 5.1: a float that must not break moves to the next column, and the root that holds it goes along.</summary>
public class MulticolPushedFloatTests
{
    [Fact]
    public void TheFlowRootEndingWithThePushedFloatContinuesInItsColumn()
    {
        InteractivePage p = Ix.Page("<!DOCTYPE html><style>body{margin:0;line-height:20px}</style><div style='columns:2;column-fill:auto;gap:0;width:100px;height:100px'>"
            + "<div style='height:20px'></div><div id=r style='display:flow-root'><div><div style='float:left;width:20px;height:20px'></div></div><br><br>"
            + "<div id=f style='float:left;break-inside:avoid;width:20px;height:100px'></div></div></div>", 800, 600);
        Assert.Equal((50, 0, 100), At(p, "f"));
        var rects = new Layout.Rect[8];
        Assert.Equal(2, p.Layout.GetClientRects(Ix.Id(p, "r"), rects));
        Assert.Equal((80, 100), (rects[0].Height, rects[1].Height));
    }

    private static (double, double, double) At(InteractivePage p, string id)
    {
        Layout.Rect r = p.Layout.GetBoundingClientRect(Ix.Id(p, id));
        return (r.X, r.Y, r.Height);
    }
}

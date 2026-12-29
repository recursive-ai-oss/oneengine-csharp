using OneRender.Interaction;
using OneRender.TestSupport;
using Xunit;

namespace OneRender.Tests;

/// <summary>Multicol 1 section 3.1: used column widths are at least 1px.</summary>
public class MulticolColumnWidthTests
{
    [Fact]
    public void AZeroColumnWidthIsOnePixel()
    {
        InteractivePage p = Ix.Page("<div style='width:50px;height:100px;column-width:0;column-gap:0'><div id=a style='height:5000px'></div></div>", 800, 600);
        var rects = new Layout.Rect[64];
        Assert.Equal(50, p.Layout.GetClientRects(Ix.Id(p, "a"), rects));
        Assert.Equal(1, rects[0].Width, 2);
    }
}

/// <summary>CSS Sizing: the intrinsic sizes of a multi-column container.</summary>
public class MulticolIntrinsicSizeTests
{
    private static float Width(string html)
    {
        InteractivePage p = Ix.Page("<!DOCTYPE html><style>body{margin:0}</style>" + html, 800, 600);
        return (float)p.Layout.GetBoundingClientRect(Ix.Id(p, "m")).Width;
    }

    [Fact]
    public void ASpannerDeepInBlocksCountsOnceForTheContainer() =>
        Assert.Equal(100, Width("<div id=m style='width:fit-content;columns:3;column-gap:0'><div><div><div style='column-span:all'>"
            + "<div style='width:100px;height:10px'></div></div></div></div></div>"));

    [Fact]
    public void AColumnWidthIsTheMaxContentWidthOfAColumnWhoseContentIsWider() =>
        Assert.Equal(80, Width("<div id=m style='width:max-content;column-width:80px'><div style='width:100px;height:10px'></div></div>"));
}

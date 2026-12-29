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

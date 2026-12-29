using OneRender.Interaction;
using OneRender.TestSupport;
using Xunit;

namespace OneRender.Tests;

/// <summary>Multicol 1 section 2: a table cell is a block container, so the column properties apply to it.</summary>
public class MulticolTableCellTests
{
    private const string Head = "<!DOCTYPE html><style>body{margin:0;font:20px/1 monospace}table{border-spacing:0}td{padding:0}"
        + ".c{column-count:2;column-gap:0;width:100px}.b{height:100px}</style>";

    private static Layout.Rect Box(InteractivePage p, string id) => p.Layout.GetBoundingClientRect(Ix.Id(p, id));

    [Fact]
    public void ACellsContentIsBalancedIntoColumnsWhateverItsHeight()
    {
        InteractivePage p = Ix.Page(Head + "<table><tr><td class=c id=c style='height:10px;max-height:10px'>"
            + "<div class=b id=a></div><div class=b id=b></div></td></tr></table>", 800, 600);
        Assert.Equal(100, Box(p, "c").Height, 2);
        Assert.Equal(0, Box(p, "a").Y, 2);
        Assert.Equal(0, Box(p, "b").Y, 2);
        Assert.Equal(50, Box(p, "b").X - Box(p, "a").X, 2);
    }

    [Fact]
    public void VerticalAlignMovesTheColumnsTogether()
    {
        InteractivePage p = Ix.Page(Head + "<table><tr><td class=c id=c style='height:300px;vertical-align:middle'>"
            + "<div class=b id=a></div><div class=b id=b></div></td></tr></table>", 800, 600);
        Assert.Equal(100, Box(p, "a").Y, 2);
        Assert.Equal(100, Box(p, "b").Y, 2);
        Assert.Equal(50, Box(p, "b").X - Box(p, "a").X, 2);
    }
}

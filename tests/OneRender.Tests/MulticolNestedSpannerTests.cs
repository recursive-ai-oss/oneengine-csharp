using OneRender.Interaction;
using OneRender.TestSupport;
using Xunit;

namespace OneRender.Tests;

/// <summary>
/// Multicol 1 section 8 with Fragmentation 3 section 4: in a multi-column container nested in another, the rows of columns between
/// spanners end where the outer columns do.
/// </summary>
public class MulticolNestedSpannerTests
{
    private const string Head = "<!DOCTYPE html><style>body{margin:0}.o{column-count:2;column-fill:auto;column-gap:0;width:400px;height:100px}"
        + ".i{column-count:2;column-gap:0}.s{column-span:all}</style>";

    private static Layout.Rect Box(InteractivePage p, string id) => p.Layout.GetBoundingClientRect(Ix.Id(p, id));

    [Fact]
    public void TheRowAfterASpannerIsBalancedInWhatIsLeftOfTheOuterColumnAndGoesOnInTheNext()
    {
        InteractivePage p = Ix.Page(Head + "<div class=o><div class=i><div class=s style='height:60px'></div><div id=a style='height:200px'></div></div></div>", 800, 600);
        // 40px are left in the first outer column: two columns of 40px there, then 120px balanced as two of 60px in the second.
        Layout.Rect a = Box(p, "a");
        Assert.Equal(0, a.X, 2);
        Assert.Equal(400, a.Width, 2);
        Assert.Equal(0, a.Y, 2);
        Assert.Equal(100, a.Height, 2);
    }

    [Fact]
    public void ASpannerOfPlainBlocksIsCutByTheOuterColumns()
    {
        InteractivePage p = Ix.Page(Head + "<div class=o><div class=i><div class=s style='height:40px'></div><div class=s><div id=a style='height:100px'></div></div></div></div>", 800, 600);
        Layout.Rect a = Box(p, "a");
        Assert.Equal(400, a.Width, 2);
        Assert.Equal(0, a.Y, 2);
        Assert.Equal(100, a.Height, 2);
    }

    [Fact]
    public void WrappedRowsAroundASpannerContinueInTheNextOuterColumn()
    {
        // Multicol 2 section 4.4: the rows of a wrapping container are cut by the outer columns between rows, spanners among them.
        InteractivePage p = Ix.Page(Head + "<div class=o><div class=i style='column-height:40px;column-wrap:wrap'><div style='height:60px'></div>"
            + "<div class=s style='height:20px'></div><div id=a style='height:160px'></div></div></div>", 800, 600);
        Assert.True(Box(p, "a").Right > 200);
    }
}

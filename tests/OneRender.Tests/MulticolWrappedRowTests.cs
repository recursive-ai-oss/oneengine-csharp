using OneRender.Image;
using OneRender.Interaction;
using Xunit;

namespace OneRender.Tests;

/// <summary>Rows of columns under <c>column-wrap: wrap</c> (CSS Multi-column 2 section 4.4).</summary>
public class MulticolWrappedRowTests
{
    [Fact]
    public void ForcedBreaksMakeRowsAsTallAsTheirColumnsWhenNoHeightIsSet()
    {
        InteractivePage p = InteractivePage.Create(
            "<!DOCTYPE html><style>body{margin:0}.m{columns:2;column-gap:0;row-gap:10px;column-wrap:wrap;width:100px}.m>div{break-after:column}</style>"
            + "<div class=m><div style='height:20px'></div><div id=b style='height:20px'></div><div id=c style='height:50px'></div>"
            + "<div style='height:40px'></div><div id=e style='height:10px'></div></div><div id=after style='height:1px'></div>",
            new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 800, ViewportHeight = 600 });
        p.Advance(0);
        Assert.Equal((50d, 0d), At(p, "b"));
        Assert.Equal((0d, 30d), At(p, "c"));
        Assert.Equal((0d, 90d), At(p, "e"));
        Assert.Equal((0d, 100d), At(p, "after"));
    }

    private static (double X, double Y) At(InteractivePage p, string id)
    {
        var rects = new OneRender.Layout.Rect[4];
        Assert.Equal(1, p.Layout.GetClientRects(Ix.Id(p, id), rects));
        return (rects[0].X, rects[0].Y);
    }
}

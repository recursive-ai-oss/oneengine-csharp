using OneRender.Image;
using OneRender.Interaction;
using Xunit;

namespace OneRender.Tests;

/// <summary>Which rule a nested multicol container gives up when its first row of columns is short (CSS Break 3 section 4.4).</summary>
public class NestedColumnBreakRankTests
{
    private const string Style = "<!DOCTYPE html><style>body{margin:0;font-size:0}.o{columns:2;column-fill:auto;column-gap:0;width:100px;height:100px;orphans:2;widows:2}"
        + ".i{break-before:avoid;columns:5;column-fill:auto;column-gap:0}.l{display:inline-block;width:100%;height:30px;vertical-align:top}</style>";

    private static (double X, double Y, double Height)[] Rects(string body, string id)
    {
        InteractivePage p = InteractivePage.Create(Style + body, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 800, ViewportHeight = 600 });
        p.Advance(0);
        var rects = new OneRender.Layout.Rect[8];
        int count = p.Layout.GetClientRects(Ix.Id(p, id), rects);
        return System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Select(rects[..count], r => (r.X, r.Y, r.Height)));
    }

    [Fact]
    public void LinesGoToATallerRowRatherThanBreakOrphansAndWidows()
    {
        var rects = Rects(
            "<div class=o><div style='contain:size;height:70px'></div><div class=i><div id=t><div style='height:60px'></div>"
            + "<div class=l></div><br><div class=l></div><br><div class=l></div><br><div style='height:10px'></div></div></div></div>",
            "t");
        // The three columns left empty in the first row still hold the block the lines are in; the lines start the second row.
        Assert.Equal((50d, 0d, 100d), rects[^1]);
        Assert.Equal(6, rects.Length);
    }

    [Fact]
    public void AnAvoidedBreakInsideIsGivenUpBeforeTheWholeFirstRowIsLeftEmpty()
    {
        const string body = "<div class=o><div style='contain:size;height:70px'></div><div class=i><div id=a style='break-inside:avoid;height:60px'></div>"
            + "<div class=l></div><br><div class=l></div><br><div id=z class=l></div><br></div><div style='height:100px'></div></div>";
        Assert.Equal([(0d, 70d, 30d), (10d, 70d, 30d)], Rects(body, "a"));
        Assert.Equal([(40d, 70d, 30d)], Rects(body, "z"));
    }

    [Fact]
    public void ASpannerInsideABlockSplitsANestedContainerToo()
    {
        const string body = "<div style='columns:2;column-gap:0;column-fill:auto;height:110px;width:100px;line-height:50px;font-size:16px'><div style='height:60px'></div>"
            + "<div style='columns:2;column-gap:0;column-fill:auto'><div style='height:40px'></div><div style='height:100px'>"
            + "<div id=s style='column-span:all;height:20px'></div><div id=a style='width:200%'><br></div><div id=z style='width:200%;height:50px'></div></div></div></div>";
        Assert.Equal([(0d, 80d, 20d)], Rects(body, "s"));
        Assert.Equal([(50d, 0d, 50d)], Rects(body, "a"));
        Assert.Equal([(50d, 50d, 50d)], Rects(body, "z"));
    }
}

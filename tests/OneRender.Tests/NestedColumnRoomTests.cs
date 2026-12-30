using OneRender.Image;
using OneRender.Interaction;
using Xunit;

namespace OneRender.Tests;

/// <summary>The room a nested multicol container's first row of columns has in the outer column (CSS Break 3 section 4).</summary>
public class NestedColumnRoomTests
{
    [Fact]
    public void AnAncestorsBorderAndPaddingAreTakenOnce()
    {
        InteractivePage p = InteractivePage.Create(
            "<!DOCTYPE html><style>body{margin:0}.c{columns:4;column-fill:auto;column-gap:10px;width:630px;height:100px}"
            + "#b{border-top:3px solid;padding-top:3px}#i{columns:2;column-gap:10px;width:130px;height:200px;column-fill:auto}#z{height:150px;width:20px}</style>"
            + "<div class=c><div id=b><div style='height:110px'></div><div id=i><div style='height:60px'></div><div id=z></div></div></div></div>",
            new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 800, ViewportHeight = 600 });
        p.Advance(0);
        var rects = new OneRender.Layout.Rect[4];
        int count = p.Layout.GetClientRects(Ix.Id(p, "z"), rects);
        Assert.Equal(
            [(160d, 76d, 24d), (230d, 16d, 84d), (320d, 0d, 42d)],
            System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Select(rects[..count], r => (r.X, r.Y, r.Height))));
    }
}

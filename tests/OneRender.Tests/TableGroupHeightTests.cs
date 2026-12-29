using OneRender.Image;
using OneRender.Interaction;
using OneRender.TestSupport;
using Xunit;

namespace OneRender.Tests;

/// <summary>How a height is shared among row groups and rows (CSS Tables 3 §3.10), and the sizes of tables whose width is narrower than their columns.</summary>
public class TableGroupHeightTests
{
    private static Layout.Rect Of(string body)
    {
        InteractivePage p = InteractivePage.Create("<!doctype html><style>body{margin:0}table{border-spacing:0}td{padding:0}</style>" + body,
            new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 800, ViewportHeight = 400, Scrollbars = OneRender.Layout.ScrollbarMode.Hidden });
        return p.Layout.GetBoundingClientRect(Ix.Id(p, "a"));
    }

    [Theory]
    [InlineData("<table><tbody style='height:100px'><tr style='height:10px'></tr><tr id=a><td></td></tr></tbody></table>", 90)]
    [InlineData("<table><tbody style='height:100px'><tr style='height:25%' id=a><td></td></tr><tr><td></td></tr></tbody></table>", 25)]
    [InlineData("<table style='height:100px'><tbody style='height:40%'><tr><td>x</td></tr></tbody><tbody id=a><tr><td>x</td></tr></tbody></table>", 60)]
    [InlineData("<table style='height:100px'><tbody style='height:40px' id=a><tr><td>x</td></tr></tbody><tbody><tr><td>x</td></tr></tbody></table>", 40)]
    [InlineData("<table style='height:100px'><tbody style='height:40%'><tr><td>x</td></tr></tbody><tbody id=a style='height:40px'><tr><td>x</td></tr></tbody></table>", 60)]
    public void TheHeightIsShared(string body, double height) => Assert.Equal(height, Of(body).Height, 1);

    [Fact]
    public void RowsOfATableWithoutColumnsSpanItsContentBox() =>
        Assert.Equal(60, Of("<table style='width:60px;height:60px;border-spacing:10px;box-sizing:border-box'><tr id=a></tr></table>").Width, 1);

    [Fact]
    public void APositionedTableIsNoNarrowerThanItsColumns()
    {
        Layout.Rect r = Of("<div style='position:relative;width:200px;height:200px'><table id=a style='position:absolute;width:50px;right:0'><td><div style='width:120px'></div></td></table></div>");
        Assert.Equal((80d, 120d), (r.X, r.Width));
    }
}

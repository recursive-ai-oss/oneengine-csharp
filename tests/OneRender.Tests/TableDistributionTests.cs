using OneRender.Image;
using OneRender.Interaction;
using OneRender.TestSupport;
using Xunit;

namespace OneRender.Tests;

/// <summary>How spare height and width are shared among rows and columns (CSS Tables 3 sections 3.3, 3.8 to 3.10).</summary>
public class TableDistributionTests
{
    private static Layout.Rect Of(string body)
    {
        InteractivePage p = InteractivePage.Create("<!doctype html><style>body{margin:0}table{border-spacing:0}td{padding:0}div{height:10px}</style>" + body,
            new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 800, ViewportHeight = 400, Scrollbars = OneRender.Layout.ScrollbarMode.Hidden });
        return p.Layout.GetBoundingClientRect(Ix.Id(p, "a"));
    }

    [Theory]
    // A row with a height stays; the row without one takes what a spanning cell needs.
    [InlineData("<table><tr style='height:30px'><td></td><td rowspan=2><div style='height:100px'></div></td></tr><tr id=a><td><div></div></td></tr></table>", 70)]
    // Empty rows: the last one past the first takes it all.
    [InlineData("<table><tr><td rowspan=3><div style='height:99px'></div></td></tr><tr></tr><tr id=a></tr></table>", 99)]
    // A row where only spanning cells start is sized before rows that have content.
    [InlineData("<table><tr><td rowspan=2><div style='height:100px'></div></td><td><div></div></td></tr><tr id=a><td rowspan=2></td></tr><tr><td></td></tr></table>", 90)]
    // Percentage groups are filled before the rows without a height take the rest.
    [InlineData("<table style='height:100px'><tbody style='height:40%'><tr></tr></tbody><tbody id=a><tr></tr></tbody></table>", 60)]
    // A table without rows gives its group the height.
    [InlineData("<table style='height:100px'><tbody id=a></tbody></table>", 100)]
    public void Heights(string body, double height) => Assert.Equal(height, Of(body).Height, 1);

    [Theory]
    // Spans are taken in order and each sees what the one before left: 100 and 100, then 250 more in proportion to 100 and 50.
    [InlineData("<table><tr><td colspan=2><div style='width:200px'></div></td><td><div style='width:50px'></div></td></tr><tr><td><div style='width:50px'></div></td><td colspan=2><div style='width:400px'></div></td></tr><tr><td><div style='width:50px'></div></td><td id=a><div style='width:50px'></div></td><td><div style='width:50px'></div></td></tr></table>", 266.67)]
    // Percentage columns end up in proportion to their percentages.
    [InlineData("<table><tr><td id=a style='width:20%'></td><td style='width:60%'></td><td><div style='width:20px'></div></td></tr><tr><td colspan=2><div style='width:400px'></div></td></tr></table>", 100)]
    // Columns no cell starts in take no room.
    [InlineData("<table id=a style='border-spacing:20px'><tr><td colspan=10><div style='width:50px'></div></td><td><div style='width:50px'></div></td></tr></table>", 160)]
    // Percentage columns filling the table leave others nothing to shrink to: a table in block flow takes the room there is.
    [InlineData("<div style='width:500px;height:auto'><table id=a><tr><td style='width:100%'></td><td><div style='width:100px'></div></td></tr></table></div>", 500)]
    // A fixed layout splits a spanning cell's length over its columns.
    [InlineData("<table style='table-layout:fixed;width:640px;border-spacing:8px'><tr><td colspan=2 style='width:108px'></td><td colspan=2 style='width:208px'></td></tr><tr><td id=a><div></div></td><td></td><td></td><td></td></tr></table>", 100)]
    public void Widths(string body, double width) => Assert.Equal(width, Of(body).Width, 0);

    [Fact]
    public void CellPercentagePaddingIsOfTheColumns() =>
        Assert.Equal(100, Of("<table style='border-spacing:10px'><td style='padding-left:100%'><div id=a style='width:100px'></div></td></table>").X - 10, 1);
}

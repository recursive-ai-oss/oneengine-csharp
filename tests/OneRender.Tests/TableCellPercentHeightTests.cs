using System.Linq;
using OneRender.Interaction;
using OneRender.Image;
using OneRender.TestSupport;
using Xunit;

namespace OneRender.Tests;

/// <summary>Percentage heights of a table cell's content are resolved once the rows have their heights (CSS Tables 3 §3.10.1).</summary>
public class TableCellPercentHeightTests
{
    private static InteractivePage Page(string body) =>
        InteractivePage.Create("<!doctype html><style>body{margin:0}table{border-spacing:0}td{padding:0}</style>" + body,
            new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 800, ViewportHeight = 400, Scrollbars = OneRender.Layout.ScrollbarMode.Hidden });

    private static double Height(InteractivePage p, string id) => p.Layout.GetBoundingClientRect(Ix.Id(p, id)).Height;

    [Theory]
    // A scroll container counts as 0 while the row is sized, so its minimum height sizes it; then it fills the row.
    // A percentage height of nothing definite leaves ordinary content alone.
    [InlineData("<div style='display:table;height:100%;width:100px'><div id=a style='height:50%'><div style='height:100px'></div></div></div>", 100)]
    [InlineData("<table style='height:100%'><td><div id=a style='width:100px;min-height:100px;height:100%;overflow:auto'><div style='height:200px'></div></div></td></table>", 100)]
    [InlineData("<div style='display:table;height:100px'><div style='height:100%;overflow:auto'><div id=a style='height:100%;overflow:auto'><div style='height:500px'></div></div></div></div>", 100)]
    // Another box counts as auto while the row is sized, then takes the row's height.
    [InlineData("<table style='height:90px'><td><div id=a style='height:100%'></div></td></table>", 90)]
    [InlineData("<table><td style='height:100px'>y<span id=a style='display:inline-block;height:100%;width:5px'></span></td></table>", 100)]
    // With no height on the cell or the table there is nothing to resolve against.
    [InlineData("<table><td><div id=a style='height:100%'><div style='height:30px'></div></div></td></table>", 30)]
    public void TheContentFillsTheRow(string body, double height) => Assert.Equal(height, Height(Page(body), "a"), 1);

    [Fact]
    public void NestedTablesResolveWithoutDoublingTheWorkAtEveryDepth()
    {
        const int depth = 40;
        string body = string.Concat(Enumerable.Repeat("<table style='height:50px'><td><div style='height:100%'>", depth)) + "<i id=a style='display:block;height:5px'></i>"
            + string.Concat(Enumerable.Repeat("</div></td></table>", depth));
        Assert.Equal(5, Height(Page(body), "a"), 1);
    }
}

using OneRender.Image;
using OneRender.Interaction;
using Xunit;

namespace OneRender.Tests;

/// <summary>Which line of an inline-level box sits on a vertical line (CSS Inline 3 section 5, CSS Tables 3 section 2.5).</summary>
public class VerticalBaselineSourceTests
{
    private const string Cells = "<tr><td style='font-size:10px'><span></span><br><span></span></td><td><span></span><br><span></span></td></tr>"
        + "<tr><td><span></span><br><span></span></td><td style='font-size:10px'><span></span><br><span></span></td></tr>";

    private static InteractivePage Page(string mode, string box) => InteractivePage.Create(
        "<!DOCTYPE html><style>.t{writing-mode:" + mode + ";inline-size:200px;line-height:0;font-size:20px;position:relative}.i{border:solid 5px;padding:10px;font-size:30px}"
        + "span{display:inline-block;width:1em;height:1em}table{border-spacing:0}tr{vertical-align:baseline}td{padding:0}caption{margin:10px;block-size:20px}</style>"
        + "<body style='margin:0'><div class=t><span id=m></span>" + box + "</div>",
        new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 800, ViewportHeight = 600 });

    private static int MarkerLeft(string mode, string box)
    {
        InteractivePage p = Page(mode, box);
        return p.Layout.OffsetLeft(Ix.Id(p, "m"));
    }

    [Theory]
    // The first line of a multi-column box is in its first column.
    [InlineData("<div class=i style='display:inline-block;columns:2;baseline-source:first'><div style='font-size:20px'><span></span></div><div style='font-size:20px'><span></span></div><div><span></span></div><div><span></span></div></div>", 15)]
    // A rendered legend is no part of the content that has the baseline.
    [InlineData("<fieldset class=i style='display:inline-block;baseline-source:first'><span></span><br><span></span><legend><span></span></legend></fieldset>", 45)]
    // A table has its rows' baselines, not its captions', and a row with baseline-aligned cells has theirs.
    [InlineData("<table class=i style='display:inline-table;baseline-source:first'><caption></caption>" + Cells + "</table>", 60)]
    [InlineData("<table class=i style='display:inline-table;baseline-source:last'><caption></caption>" + Cells + "</table>", 120)]
    [InlineData("<div class=i style='display:inline-block;baseline-source:first'><table><caption></caption>" + Cells + "</table></div>", 60)]
    public void VerticalLrTakesTheBaselineFromTheContent(string box, int markerLeft) => Assert.Equal(markerLeft, MarkerLeft("vertical-lr", box));

    [Theory]
    [InlineData("<table class=i style='display:inline-table;baseline-source:first'><caption></caption>" + Cells + "</table>", 110)]
    [InlineData("<table class=i style='display:inline-table;baseline-source:last'><caption></caption>" + Cells + "</table>", 50)]
    [InlineData("<div class=i style='display:inline-block;baseline-source:first'><table><caption></caption>" + Cells + "</table></div>", 110)]
    public void VerticalRlTakesTheBaselineFromTheRows(string box, int markerLeft) => Assert.Equal(markerLeft, MarkerLeft("vertical-rl", box));

    [Theory]
    // A table whose block flow runs against the line's keeps its rows' own size: the captions are not part of the table box's height.
    [InlineData("vertical-rl", "vertical-lr")]
    [InlineData("vertical-lr", "vertical-rl")]
    [InlineData("vertical-lr", "vertical-lr")]
    public void ACaptionDoesNotStretchTheRows(string outer, string table)
    {
        InteractivePage p = InteractivePage.Create(
            "<!DOCTYPE html><style>table{border-spacing:0}td{padding:0}caption{block-size:20px}i{display:inline-block;width:30px;height:30px}</style>"
            + "<body style='writing-mode:" + outer + "'><table style='writing-mode:" + table + "'><caption></caption><tr><td id=c><i></i></td></tr></table>",
            new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300 });
        Assert.Equal(30, p.Layout.GetBoundingClientRect(Ix.Id(p, "c")).Width);
    }
}

using OneRender.Image;
using OneRender.Interaction;
using Xunit;

namespace OneRender.Tests;

/// <summary>CSS Inline 3 section 5: baseline-source picks which baseline set of an inline-level box sits on the line.</summary>
public class BaselineSourceTests
{
    // The box's top beside a marker box on the same line.
    private static double Offset(string display, string source)
    {
        InteractivePage p = InteractivePage.Create(
            "<!DOCTYPE html><body style='margin:0;font:20px/20px Liberation Sans'><div style='line-height:0'><span id=m style='display:inline-block;width:10px;height:10px'></span>" +
            "<div id=t style='display:" + display + ";flex-direction:column;baseline-source:" + source + "'><div style='line-height:30px'>a</div><div style='line-height:30px'>b</div></div></div>",
            new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300 });
        return p.Layout.GetBoundingClientRect(Ix.Id(p, "t")).Y - p.Layout.GetBoundingClientRect(Ix.Id(p, "m")).Y;
    }

    [Theory]
    [InlineData("inline-block", "last")]
    [InlineData("inline-flex", "first")]
    [InlineData("inline-grid", "first")]
    public void AutoTakesTheUsualBaselineAndTheOtherSetIsALineAway(string display, string usual)
    {
        Assert.Equal(Offset(display, usual), Offset(display, "auto"), 3);
        Assert.Equal(30, Offset(display, "first") - Offset(display, "last"), 3);
    }

    [Fact]
    public void AScrollingInlineBlockThatAsksForItsFirstBaselineSitsOnItsFirstLine() =>
        Assert.Equal(Offset("inline-block", "first"), Offset("inline-block;overflow:hidden", "first"), 3);

    // The offsets of a marker box and the box beside it on one line, as CSS Inline 3 section 5 and Box Alignment 3 section 9.1 place them.
    private static int MarkerTop(string box)
    {
        InteractivePage p = InteractivePage.Create(
            "<!DOCTYPE html><style>.t{width:200px;line-height:0;font-size:20px;position:relative}.i{border:solid 5px;padding:10px;font-size:30px}" +
            "span{display:inline-block;width:20px;height:20px}table{border-spacing:0}td{padding:0}</style><body style='margin:0'><div class=t><span id=m></span>" + box + "</div>",
            new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300 });
        return p.Layout.OffsetTop(Ix.Id(p, "m"));
    }

    [Theory]
    // A scroll container inside the box gives its baseline like any other block.
    [InlineData("<div class=i style='display:inline-block;baseline-source:first'><div style='overflow:hidden'><div><span></span></div><div><span></span></div></div></div>", 15)]
    [InlineData("<div class=i style='display:inline-block;baseline-source:last'><div style='overflow:hidden'><div><span></span></div><div><span></span></div></div></div>", 35)]
    // A rendered legend is no part of the content that has the baseline.
    [InlineData("<fieldset class=i style='display:inline-block;baseline-source:first'><span></span><br><span></span><legend><span></span></legend></fieldset>", 30)]
    // A table inside the box gives it its own first baseline.
    [InlineData("<div class=i style='display:inline-block;baseline-source:first'><table><tr style='vertical-align:baseline'><td><span></span></td></tr></table></div>", 15)]
    // A textarea asks for its first row of text.
    [InlineData("<textarea class=i style='baseline-source:first;width:60px;height:60px;line-height:1;margin:0;font-family:Liberation Sans'></textarea>", 20)]
    // Of line-clamp and -webkit-line-clamp the later declaration stands, so the third line is shown without an ellipsis pushing its box down.
    [InlineData("<div class=i style='display:-webkit-inline-box;-webkit-box-orient:vertical;overflow:hidden;baseline-source:last;-webkit-line-clamp:3;line-clamp:3 no-ellipsis'><span></span><br><span></span><br><span></span><br><span></span></div>", 55)]
    public void TheAskedBaselineComesFromTheContent(string box, int markerTop) => Assert.Equal(markerTop, MarkerTop(box));
}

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
}

using OneRender.Image;
using OneRender.Interaction;
using OneRender.Tests.Support;
using Xunit;

namespace OneRender.Tests;

/// <summary>A minimum width calculated on a content keyword counts in the box's intrinsic contribution (CSS Values 5 calc-size()).</summary>
public class CalcSizeContributionTests
{
    [Theory]
    [InlineData("min-width:calc-size(min-content, size * 2)")]
    [InlineData("min-width:calc-size(max-content, size * 2)")]
    [InlineData("min-width:calc-size(calc-size(min-content, size), size * 2)")]
    public void TheShrinkToFitParentMakesRoomForIt(string style)
    {
        InteractivePage p = InteractivePage.Create("<!DOCTYPE html><div id=c style='display:inline-block'><div id=t style='" + style + "'><div style='width:7px;height:5px'></div></div></div>",
            new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300 });
        Assert.Equal(14, p.Layout.GetBoundingClientRect(Ix.Id(p, "c")).Width);
    }
}

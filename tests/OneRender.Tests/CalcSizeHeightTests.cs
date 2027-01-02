using OneRender.Image;
using OneRender.Interaction;
using OneRender.Tests.Support;
using Xunit;

namespace OneRender.Tests;

/// <summary><c>calc-size()</c> of a content keyword as a block's minimum or maximum height (CSS Values 5).</summary>
public class CalcSizeHeightTests
{
    [Theory]
    [InlineData("min-height:calc-size(min-content, size * 2)", 14)]
    [InlineData("min-height:calc-size(fit-content, size * 2)", 14)]
    [InlineData("height:200px;max-height:calc-size(min-content, size * 2)", 14)]
    [InlineData("min-height:calc-size(auto, size * 2)", 7)]
    // auto is zero as the minimum of a box that is no flex or grid item, whatever height it was given.
    [InlineData("height:23px;min-height:calc-size(auto, max(size, 24px))", 24)]
    public void TheKeywordIsTheContentHeight(string style, double height)
    {
        InteractivePage p = InteractivePage.Create("<!DOCTYPE html><div id=t style='" + style + "'><div style='height:7px'></div></div>",
            new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300 });
        Assert.Equal(height, p.Layout.GetBoundingClientRect(Ix.Id(p, "t")).Height);
    }
}

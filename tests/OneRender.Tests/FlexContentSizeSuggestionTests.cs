using OneRender.Image;
using OneRender.Interaction;
using OneRender.TestSupport;
using Xunit;

namespace OneRender.Tests;

/// <summary>Flexbox 1 §4.5 and §9.2: content sizes of column items that have no natural size, or a width that is not yet known.</summary>
public class FlexContentSizeSuggestionTests
{
    private static InteractivePage Page(string body)
    {
        var store = new ImageStore(_ => "<svg xmlns='http://www.w3.org/2000/svg'/>"u8.ToArray());
        return InteractivePage.Create("<!DOCTYPE html><style>body{margin:0}</style>" + body,
            new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 800, ViewportHeight = 600, Replaced = store });
    }

    [Fact]
    public void AnImageWithNoNaturalSizeShrinksToTheDefaultHeight()
    {
        InteractivePage p = Page("<div style='display:flex;flex-direction:column;height:0;width:150px'><img id=a src=a.svg style='height:200px'></div>");
        Assert.Equal(150, p.Layout.GetBoundingClientRect(Ix.Id(p, "a")).Height, 2);
    }

    [Fact]
    public void APercentageWidthRatioItemTakesItsHeightFromItsContentWidthWhenMeasured()
    {
        InteractivePage p = Page("<div id=c style='display:flex;flex-flow:column wrap;width:max-content;height:100px'>"
            + "<div style='width:10%;aspect-ratio:1/5;min-height:0;flex:0 0 auto'><div style='width:20px'></div></div>"
            + "<div style='width:80px;flex:0 0 1px;min-height:0'></div></div>");
        Assert.Equal(100, p.Layout.GetBoundingClientRect(Ix.Id(p, "c")).Width, 2);
    }

    // CSS Sizing 3 section 5.2.2: what is fixed in a text field's calc() percentage size holds its automatic minimum in a flex line.
    [Theory]
    [InlineData("row", "width:calc(140px + 100%)", 140)]
    [InlineData("row", "width:100%", 100)]
    [InlineData("column", "writing-mode:vertical-lr;height:calc(140px + 100%)", 140)]
    [InlineData("column", "writing-mode:vertical-lr;height:100%", 100)]
    public void TheFixedPartOfACalcPercentageHoldsACompressibleControl(string direction, string size, double expected)
    {
        bool row = direction == "row";
        InteractivePage p = Page("<div style='display:flex;flex-direction:" + direction + (row ? ";width:300px" : ";height:300px") + "'>"
            + "<div style='flex:0 0 200px'></div><input id=a style='appearance:none;border:0;padding:0;margin:0;" + size + "'></div>");
        var box = p.Layout.GetBoundingClientRect(Ix.Id(p, "a"));
        Assert.Equal(expected, row ? box.Width : box.Height, 2);
    }
}

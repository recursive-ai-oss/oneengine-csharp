using OneRender.Image;
using OneRender.Interaction;
using OneRender.Layout;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>
/// CSS Overflow 3 section 3.2: a scrollbar takes its room from the padding box. A box held shorter than its horizontal bar, by its height or
/// its maximum height, keeps that height and has no client height left.
/// </summary>
public class ScrollbarShortBoxTests
{
    [Theory]
    [InlineData("height:0;width:0;border:solid;border-width:0 40px 40px 0", 40, 0)]
    [InlineData("height:5px", 5, 0)]
    [InlineData("box-sizing:border-box;height:45px;border-bottom:40px solid", 45, 0)]
    [InlineData("max-height:3px", 3, 0)]
    [InlineData("height:5px;min-height:20px", 20, 5)]
    public void TheBarNeverMakesTheBoxTaller(string style, double height, double clientHeight)
    {
        var md = MutableDocument.Parse($"<!DOCTYPE html><div id=s style='overflow:scroll;{style}'><div style='height:20px'></div></div>");
        InteractivePage page = InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 400, Scrollbars = ScrollbarMode.Classic });
        MutableNode s = md.GetElementById("s");

        Assert.Equal((height, clientHeight), (page.Layout.GetBoundingClientRect(s).Height, page.Layout.ClientHeight(s)));
    }
}

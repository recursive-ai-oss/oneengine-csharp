using OneRender.Image;
using OneRender.Layout;
using OneRender.Interaction;
using RecursiveAI.OneHtml;
using Xunit;

namespace OneRender.Tests;

/// <summary>A math function as the count of a grid repeat() (CSS Grid 2 section 7.2.3 with CSS Values 4 section 10.9).</summary>
public class GridMathCountTests
{
    [Theory]
    [InlineData("repeat(calc(1 + 3 * sign(100em - 1px)), 150px)", "150px 150px 150px 150px")]
    [InlineData("repeat(calc(1.6), 10px)", "10px 10px")]
    [InlineData("repeat(calc(-4), 10px)", "10px")]
    public void TheCountIsRoundedAndAtLeastOne(string tracks, string expected)
    {
        InteractivePage p = InteractivePage.Create("<!DOCTYPE html><div id=t style='display:grid;grid-template-columns:" + tracks + "'></div>",
            new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 800, ViewportHeight = 600 });
        Assert.Equal(expected, p.GetResolvedValue(p.Page.Document.GetElementById("t")!, "grid-template-columns"));
    }
}

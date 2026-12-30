using OneRender.Image;
using OneRender.Interaction;
using OneRender.TestSupport;
using Xunit;

namespace OneRender.Tests;

/// <summary><c>baseline-source: first</c> finds the first line inside a scroll container child (CSS Align 3 section 9.1).</summary>
public class FirstBaselineSourceTests
{
    [Theory]
    [InlineData("visible")]
    [InlineData("hidden")]
    public void AVerticalInlineBlockTakesTheFirstLineOfAScrollContainerChild(string overflow)
    {
        InteractivePage p = InteractivePage.Create(
            "<!DOCTYPE html><style>body{margin:0}#t{writing-mode:vertical-rl;line-height:0;font-size:20px;width:200px}"
            + "#i{display:inline-block;baseline-source:first;font-size:30px}span{display:inline-block;width:1em;height:1em}</style>"
            + "<div id=t><span id=s></span><div id=i><div style='overflow:" + overflow + "'><div><span></span></div><div><span></span></div></div></div></div>",
            new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300 });
        double first = p.Layout.GetBoundingClientRect(Ix.Id(p, "i")).X + 45;
        double own = p.Layout.GetBoundingClientRect(Ix.Id(p, "s")).X + 10;
        Assert.Equal(first, own, 1.0);
    }
}

using OneRender.Image;
using OneRender.Interaction;
using Xunit;

namespace OneRender.Tests;

/// <summary>Flexbox 1 section 8.3: where a vertical column's baseline-aligned items, with no baseline to share, sit in their line.</summary>
public class VerticalColumnBaselineGroupTests
{
    [Theory]
    [InlineData("vertical-rl", "ltr", "wrap", 5)]
    [InlineData("vertical-rl", "ltr", "wrap-reverse", 20)]
    [InlineData("vertical-rl", "rtl", "wrap", 0)]
    [InlineData("vertical-rl", "rtl", "wrap-reverse", 15)]
    [InlineData("vertical-lr", "ltr", "wrap-reverse", 20)]
    public void TheGroupSitsAtTheSameSideWhicheverWayTheTextRuns(string mode, string direction, string wrap, int top)
    {
        InteractivePage p = InteractivePage.Create(
            "<!DOCTYPE html><style>#f{position:relative;display:flex;width:70px;height:30px;align-items:baseline;flex-flow:column " + wrap + ";writing-mode:" + mode
            + ";direction:" + direction + "}#f>div{width:10px;height:10px}</style><div id=f><div id=a></div><div style='margin-inline-start:5px'></div></div>",
            new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300 });
        Assert.Equal(top, p.Layout.OffsetTop(Ix.Id(p, "a")));
    }
}

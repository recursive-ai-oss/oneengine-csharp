using OneRender.TestSupport;
using Xunit;

namespace OneRender.Tests;

/// <summary>
/// CSS Overflow 3 section 2.2: a scroll container reaches the margin boxes of its in-flow children as specified, and a transformed child's
/// box where the transform draws it, also where the flow is vertical.
/// </summary>
public class EndMarginOverflowTests
{
    [Theory]
    // A vertical container with a horizontal child: the child's bottom margin is its inline-end margin, over-constrained in the flow.
    [InlineData("writing-mode:vertical-rl;width:100px;height:100px", "writing-mode:horizontal-tb;width:100px;height:100px;margin-bottom:200px", 100, 300)]
    // An empty block that a relative offset has moved out of reach still ends where its margin box ends.
    [InlineData("width:100px;height:100px;padding:10px 5px", "position:relative;width:200px;height:0;margin-right:50px;left:-1000px", 260, 100)]
    [InlineData("writing-mode:vertical-lr;width:100px;height:200px", "width:100px;height:200px;transform:translate(-3px,-6px) scale(1.1)", 102, 204)]
    public void TheScrollSizeCountsTheChild(string container, string child, int width, int height)
    {
        var p = Ix.Page($"<div id=c style='overflow:auto;{container}'><div style='{child}'></div></div>", 800, 600, string.Empty);
        var c = Ix.Id(p, "c");
        Assert.Equal((width, height), (p.Layout.ScrollWidth(c), p.Layout.ScrollHeight(c)));
    }

    [Fact]
    public void AClippedAxisOfARightToLeftScrollerStillHasItsWidth()
    {
        var p = Ix.Page("<div id=c style='direction:rtl;overflow-x:clip;overflow-y:auto;width:100px;height:100px'><div style='width:300px;height:10px'></div></div>", 800, 600, string.Empty);
        Assert.Equal(300, p.Layout.ScrollWidth(Ix.Id(p, "c")));
    }
}

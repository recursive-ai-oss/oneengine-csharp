using OneRender.Image;
using OneRender.Interaction;
using Xunit;

namespace OneRender.Tests;

/// <summary>A stretched block size in a box whose blocks run against its parent's (CSS Sizing 4 section 4.2).</summary>
public class OpposedFlowStretchTests
{
    [Theory]
    // Neither side of the vertical container has a border or padding, so both of the child's block margins are let through.
    [InlineData("border-top:5px solid", 50)]
    // A border on the block-start side keeps the margin there.
    [InlineData("border-right:5px solid", 47)]
    public void TheMarginsTheContainerLetsThroughAreNotSubtracted(string border, double width)
    {
        InteractivePage p = InteractivePage.Create(
            "<!DOCTYPE html><div style='writing-mode:vertical-rl'><div style='width:50px;height:50px;" + border + "'>"
            + "<div id=c style='writing-mode:vertical-lr;width:stretch;height:20px;margin:1px 3px 5px 7px'></div></div></div>",
            new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300 });
        Assert.Equal(width, p.Layout.GetBoundingClientRect(Ix.Id(p, "c")).Width);
    }
}

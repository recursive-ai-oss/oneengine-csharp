using OneRender.Image;
using OneRender.Interaction;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>A touch drag that starts well along one axis stays on it unless <c>scroll-axis-lock</c> says otherwise (CSS Overflow 5).</summary>
public sealed class ScrollAxisLockTests
{
    [Theory]
    [InlineData("auto", 0)]
    [InlineData("none", 2)]
    public void TheScrollContainerDecidesWhetherADragIsHeldToOneAxis(string value, int across)
    {
        var md = MutableDocument.Parse("<!DOCTYPE html><body style=margin:0><div id=s style='overflow:auto;width:300px;height:300px;scroll-axis-lock:" + value
            + "'><div style='width:900px;height:900px'></div></div>");
        InteractivePage p = InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 800, ViewportHeight = 600 });
        p.HandlePointer(Finger(PointerAction.Down, 200, 250, 1));
        p.HandlePointer(Finger(PointerAction.Move, 198, 100, 2));
        var s = md.Root.QuerySelector("#s");
        Assert.Equal(across, p.Layout.ScrollLeft(s));
        Assert.Equal(150, p.Layout.ScrollTop(s));
    }

    private static PointerInput Finger(PointerAction a, double x, double y, double t) =>
        new() { Action = a, X = x, Y = y, Time = t, PointerType = "touch", PointerId = 1, Button = 0, Buttons = MouseButtons.Primary };
}

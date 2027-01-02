using OneRender.Image;
using OneRender.Interaction;
using OneRender.Layout;
using OneRender.Tests.Support;
using Xunit;

namespace OneRender.Tests;

// scrollbar-gutter: stable both-edges on a vertical root keeps the room of a scrollbar at the top and the bottom of the viewport.
public class VerticalRootGutterTests
{
    [Fact]
    public void BothEdgesAreTakenFromTheViewportsHeight()
    {
        InteractivePage p = InteractivePage.Create(
            "<!DOCTYPE html><html style='overflow:auto;scrollbar-gutter:stable both-edges;writing-mode:vertical-rl'><body style='margin:0'>"
            + "<div id=a style='height:100vh;width:100px'></div><div id=b style='position:fixed;top:0;bottom:0;left:0;width:5px'></div>",
            new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 800, ViewportHeight = 600, Scrollbars = ScrollbarMode.Classic });

        var a = p.Layout.GetBoundingClientRect(Ix.Id(p, "a"));
        var b = p.Layout.GetBoundingClientRect(Ix.Id(p, "b"));
        Assert.Equal((15, 570), (a.Y, a.Height));
        Assert.Equal((15, 570), (b.Y, b.Height));
    }
}

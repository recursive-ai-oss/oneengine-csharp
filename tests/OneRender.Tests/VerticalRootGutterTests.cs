using OneRender.Image;
using OneRender.Interaction;
using OneRender.Layout;
using OneRender.Painting;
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

    // What scrolls into the gutter above the viewport's content is not seen there.
    [Fact]
    public void ContentScrolledIntoTheTopGutterIsNotPainted()
    {
        const string Head = "<!DOCTYPE html><style>:root{scrollbar-gutter:stable both-edges;writing-mode:vertical-lr;overflow:hidden}body{margin:0}"
            + "#t{width:100px;height:100px;position:absolute;left:0;background:green}#bg{width:1600px;height:2400px;background:khaki}</style><div id=bg></div>";
        var options = new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 200, ViewportHeight = 200, Scrollbars = ScrollbarMode.Classic };
        InteractivePage scrolled = InteractivePage.Create(Head + "<div id=t style='top:900px'></div>", options);
        scrolled.ScrollIntoView(Ix.Id(scrolled, "t"), new ScrollIntoViewOptions { Inline = ScrollLogicalPosition.Start });
        InteractivePage still = InteractivePage.Create(Head + "<div id=t style='top:0'></div>", options);
        Assert.Equal(Paint(still), Paint(scrolled));

        static byte[] Paint(InteractivePage page)
        {
            var list = new DisplayList();
            page.Page.Paint(list, null);
            return DisplayListRasterizer.Render(list, 200, 200, new RasterOptions { Background = PaintColor.White }).Pixels;
        }
    }
}

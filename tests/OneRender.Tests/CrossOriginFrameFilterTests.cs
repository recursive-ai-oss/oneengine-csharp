using OneRender.Image;
using OneRender.Interaction;
using OneRender.Painting;
using RecursiveAI.OneHtml;
using Xunit;

namespace OneRender.Tests;

/// <summary>A <c>url()</c> SVG filter is not run over a frame that shows another origin's document.</summary>
public class CrossOriginFrameFilterTests
{
    private sealed class Host : IFrameHost
    {
        public InteractivePage? Frame;
        public bool CrossOrigin;

        public bool ShowsCrossOriginContent(Node element) => CrossOrigin;

        public bool TryGetFrame(Node element, double width, double height, out InteractivePage page)
        {
            page = Frame!;
            page.Resize(width, height);
            return true;
        }
    }

    private const string Markup = "<!DOCTYPE html><iframe id=f style='filter:url(#blur)'></iframe>"
        + "<svg width=0 height=0><filter id=blur><feGaussianBlur stdDeviation=5 /></filter></svg>";

    private static int Filters(DisplayList list)
    {
        int n = 0;
        for (int i = 0; i < list.Count; i++)
        {
            n += list[i].Kind == ItemKind.PushFilter ? 1 : 0;
        }

        return n;
    }

    [Fact]
    public void TheFilterRunsOnlyOverThePagesOwnOrigin()
    {
        var fonts = FontProviders.CreateDefault();
        var host = new Host();
        var options = new HtmlPageOptions(fonts) { ViewportWidth = 400, ViewportHeight = 300, FrameHost = host };
        host.Frame = InteractivePage.Create("<!DOCTYPE html><p>inside</p>", options);
        InteractivePage page = InteractivePage.Create(Markup, options);
        var painter = new Painter();
        var list = new RetainedDisplayList();
        var painting = new PaintOptions(400, 300) { Fonts = fonts };

        page.Repaint(painter, list, painting);
        Assert.Equal(1, Filters(list.Current));

        host.CrossOrigin = true;
        page.InvalidateFrame(page.Page.Document.GetElementById("f"));
        page.Repaint(painter, list, painting);
        Assert.Equal(0, Filters(list.Current));

        host.CrossOrigin = false;
        page.InvalidateFrame(page.Page.Document.GetElementById("f"));
        page.Repaint(painter, list, painting);
        Assert.Equal(1, Filters(list.Current));
    }
}

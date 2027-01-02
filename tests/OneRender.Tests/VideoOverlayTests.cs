using System.Linq;
using OneRender.Image;
using OneRender.Interaction;
using OneRender.Painting;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Mutation;

namespace OneRender.Tests;

// A host's drawing over a video's picture, painted as items of the page's list.
public class VideoOverlayTests
{
    private const int Width = 200, Height = 150;

    private static HtmlPageOptions Options() =>
        new(FontProviders.CreateDefault()) { ViewportWidth = Width, ViewportHeight = Height, Scrollbars = OneRender.Layout.ScrollbarMode.Hidden };

    private static PaintOptions Painting() => new(Width, Height) { Fonts = FontProviders.CreateDefault() };

    private static InteractivePage Page(out MutableDocument document)
    {
        document = MutableDocument.Parse("<!doctype html><body style='margin:0'><video id=v width=100 height=50 style='display:block'></video><p id=p>text</p>");
        return InteractivePage.Create(document, Options());
    }

    private static DisplayList Overlay(string color)
    {
        using var page = InteractivePage.Create(MutableDocument.Parse(
            $"<!doctype html><body style='margin:0'><div style='width:300px;height:20px;background:{color}'></div>text"), Options());
        var list = new DisplayList();
        page.Page.Paint(list);
        return list;
    }

    private static byte[] Pixel(DisplayList list, int x, int y) =>
        DisplayListRasterizer.Render(list, Width, Height, new RasterOptions()).Pixels.AsSpan(((y * Width) + x) * 4, 3).ToArray();

    [Fact]
    public void TheOverlayBlendsWithThePageAndStaysInTheContentBox()
    {
        using InteractivePage page = Page(out _);
        Assert.Equal(InputOutcome.Relaid, page.SetVideoOverlay(page.Page.Document.GetElementById("v"), Overlay("rgba(0,128,0,.5)")));
        var list = new DisplayList();
        page.Page.Paint(list);
        var reference = new DisplayList();
        using InteractivePage same = InteractivePage.Create(MutableDocument.Parse(
            "<!doctype html><body style='margin:0'><div style='width:100px;height:20px;background:rgba(0,128,0,.5)'></div>"), Options());
        same.Page.Paint(reference);
        Assert.Equal(Pixel(reference, 5, 5), Pixel(list, 5, 5));
        Assert.Equal([255, 255, 255], Pixel(list, 150, 5));
    }

    [Fact]
    public void RepaintsMatchAFullPaintAsTheOverlayAndThePageChange()
    {
        using InteractivePage page = Page(out MutableDocument document);
        var painter = new Painter();
        var retained = new RetainedDisplayList();

        void Check()
        {
            page.Flush();
            page.Repaint(painter, retained, Painting());
            var fresh = new DisplayList();
            page.Page.Paint(fresh);
            Assert.Equal(DisplayListRasterizer.Render(fresh, Width, Height, new RasterOptions()).Pixels,
                DisplayListRasterizer.Render(retained.Current, Width, Height, new RasterOptions()).Pixels);
        }

        Check();
        Node video = page.Page.Document.GetElementById("v");
        page.SetVideoOverlay(video, Overlay("green"));
        Check();
        document.GetElementById("p")!.SetAttribute("style", "color:red");
        Check();
        document.GetElementById("v")!.SetAttribute("style", "display:block;background:red");
        Check();
        page.SetVideoOverlay(page.Page.Document.GetElementById("v"), Overlay("blue"));
        Check();
        Assert.Equal([0, 0, 255], Pixel(retained.Current, 5, 5));
        page.SetVideoOverlay(page.Page.Document.GetElementById("v"), null);
        Check();
        Assert.Equal([255, 0, 0], Pixel(retained.Current, 5, 5));
    }

    [Fact]
    public void AnElementThatIsNoVideoTakesNone()
    {
        using InteractivePage page = Page(out _);
        Assert.Equal(InputOutcome.None, page.SetVideoOverlay(page.Page.Document.GetElementById("p"), Overlay("red")));
    }
}

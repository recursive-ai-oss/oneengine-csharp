using OneRender.Image;
using OneRender.Interaction;
using OneRender.Layout;
using OneRender.Style;
using OneRender.Painting;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary><c>image-animation</c> (CSS Image Animation 1 §2): which frame of an animated image each element shows.</summary>
public class ImageAnimationTests
{
    private static readonly (int, int, int) Red = (255, 0, 0), Green = (0, 200, 0);

    private sealed class Harness
    {
        private readonly ImageStore _store;
        private readonly Painter _painter = new();
        private readonly RetainedDisplayList _list = new();
        private readonly PaintOptions _paint;

        public Harness(string body)
        {
            byte[] gif = AnimatedImageTests.Gif(4, 0, (0, 10), (1, 20), (2, 30));
            _store = new ImageStore(a => a.EndsWith("a.gif", StringComparison.Ordinal) ? gif : null);
            Document = MutableDocument.Parse("<!DOCTYPE html><style>body{margin:0;background-color:#fff}img{display:block}</style><body>" + body);
            Page = InteractivePage.Create(Document, new HtmlPageOptions(FontProviders.CreateDefault())
            {
                ViewportWidth = 40,
                ViewportHeight = 40,
                BaseUrl = "https://t.example/",
                Images = _store,
                Replaced = _store,
                Scrollbars = ScrollbarMode.Hidden,
            });
            _paint = new PaintOptions(40, 40) { Scroll = Page.Page.Scroll, Images = _store };
            Page.Repaint(_painter, _list, in _paint);
        }

        public MutableDocument Document { get; }

        public InteractivePage Page { get; }

        public (int R, int G, int B) At(double ms, int x, int y)
        {
            Page.Advance(ms);
            Page.Repaint(_painter, _list, in _paint);
            RgbaImage img = DisplayListRasterizer.Render(_list.Current, 40, 40, new RasterOptions { Images = _store });
            int at = ((y * img.Width) + x) * 4;
            return (img.Pixels[at], img.Pixels[at + 1], img.Pixels[at + 2]);
        }
    }

    [Theory]
    [InlineData("<img src='a.gif' style='image-animation:paused'>")]
    [InlineData("<img src='a.gif' style='image-animation:stopped'>")]
    [InlineData("<div style='image-animation:paused'><div style='width:4px;height:4px;background-image:url(a.gif)'></div></div>")]
    [InlineData("<style>html{image-animation:paused}body{background-image:url(a.gif)}</style>")]
    public void APictureThatMayNotRunShowsItsFirstFrame(string body)
    {
        var h = new Harness(body);
        Assert.Equal(Red, h.At(0, 1, 1));
        Assert.Equal(Red, h.At(150, 1, 1));
        Assert.False(h.Page.IsAnimating);
    }

    [Fact]
    public void PausingOneElementHoldsItsFrameWhileAnotherRunsOn()
    {
        var h = new Harness("<img id=a src='a.gif'><img src='a.gif'>");
        Assert.Equal(Red, h.At(0, 1, 1));
        Assert.Equal(Green, h.At(150, 1, 1));
        h.Document.GetElementById("a")!.SetAttribute("style", "image-animation:paused");
        Assert.Equal(Green, h.At(160, 1, 1));
        Assert.Equal(Green, h.At(350, 1, 1));
        Assert.Equal((0, 0, 255), h.At(360, 1, 5));
        h.Document.GetElementById("a")!.SetAttribute("style", "image-animation:stopped");
        Assert.Equal(Red, h.At(370, 1, 1));
    }

    [Fact]
    public void ABodyValueDoesNotReachTheCanvasBackground()
    {
        var h = new Harness("<style>html{background-image:url(a.gif)}body{image-animation:paused;background-color:transparent}</style>");
        Assert.Equal(Red, h.At(0, 1, 1));
        Assert.Equal(Green, h.At(150, 1, 1));
    }
}

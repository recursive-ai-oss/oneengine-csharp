using OneRender.Image;
using System.Linq;
using OneRender.Interaction;
using OneRender.Layout;
using OneRender.Painting;
using OneRender.Style;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>Cross-document view transitions (CSS View Transitions 2): the old state of one page shown in the next.</summary>
public class ViewTransitionNavigationTests
{
    private const string Paused = "::view-transition-group(*),::view-transition-image-pair(*),::view-transition-old(*),::view-transition-new(*){animation-play-state:paused}"
        + "::view-transition-new(*){animation:none;opacity:0}::view-transition-old(*){animation:none;opacity:1}";

    private sealed class Page
    {
        public readonly InteractivePage Live;
        public readonly ImageStore Images = new(_ => null);
        private readonly Painter _painter = new();
        private readonly RetainedDisplayList _list = new();

        public Page(string body, string css = "", string baseUrl = "https://example.test/a/page.html", int width = 200)
        {
            var document = MutableDocument.Parse("<!DOCTYPE html><style>html,body{margin:0;background:white}img{display:block}" + css + "</style><body>" + body);
            Live = InteractivePage.Create(document, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = width, ViewportHeight = 100, Scrollbars = ScrollbarMode.Hidden, Images = Images, BaseUrl = baseUrl });
        }

        public (int R, int G, int B) Pixel(int x, int y)
        {
            var options = new PaintOptions(200, 100) { Scroll = Live.Page.Scroll, Images = Images };
            Live.Repaint(_painter, _list, in options);
            RgbaImage image = DisplayListRasterizer.Render(_list.Current, 200, 100, new RasterOptions { Images = Images });
            int at = ((y * image.Width) + x) * 4;
            return (image.Pixels[at], image.Pixels[at + 1], image.Pixels[at + 2]);
        }

        public List<ViewTransitionEventKind> Events()
        {
            var events = new List<ViewTransitionEventKind>();
            while (Live.TryDequeueViewTransitionEvent(out ViewTransitionEvent e))
            {
                events.Add(e.Kind);
            }

            return events;
        }
    }

    private static RgbaImage Solid(byte r, byte g, byte b)
    {
        var pixels = new byte[4 * 4 * 4];
        for (int i = 0; i < pixels.Length; i += 4)
        {
            (pixels[i], pixels[i + 1], pixels[i + 2], pixels[i + 3]) = (r, g, b, 255);
        }

        return new RgbaImage(4, 4, pixels);
    }

    private const string Box = "<div style='view-transition-name:box;width:40px;height:40px;background:rgb(255,0,0)'></div>";
    private const string Moved = "<div style='view-transition-name:box;width:40px;height:40px;margin-left:100px;background:rgb(0,128,0)'></div>";

    [Fact]
    public void TheNextPageShowsTheOldStateAndAnimatesToItsOwn()
    {
        var old = new Page(Box);
        ViewTransition running = old.Live.StartViewTransition();
        ViewTransitionCaptureResult taken = old.Live.CaptureOutboundViewTransition(["slide"]);

        Assert.Equal(ViewTransitionCaptureFailure.None, taken.Failure);
        Assert.Equal(["slide"], taken.Snapshot!.Types);
        Assert.Equal(ViewTransitionError.Skipped, running.Error);
        Assert.Null(old.Live.ActiveViewTransition);

        // The snapshot serves the next page more than once, as a reload of the step would.
        for (int time = 0; time < 2; time++)
        {
            var next = new Page(Moved, Paused);
            ViewTransition inbound = next.Live.StartInboundViewTransition(taken.Snapshot);
            Assert.Equal(ViewTransitionPhase.UpdateCallbackCalled, inbound.Phase);
            Assert.Same(inbound, next.Live.ActiveViewTransition);
            Assert.Empty(next.Events());

            inbound.UpdateCallbackSettled(true);
            Assert.Equal([ViewTransitionEventKind.Ready], next.Events());
            next.Live.Advance(16);
            next.Live.RunViewTransitionSteps();
            Assert.Empty(inbound.UnresolvedImages);
            Assert.Equal("40px", next.Live.GetViewTransitionValue("::view-transition-group(box)", "width"));
        }
    }

    [Fact]
    public void PicturesAreFoundAgainByAddressAndAMissingOneIsNamed()
    {
        var old = new Page("<img src=red.png style='view-transition-name:a;width:20px;height:20px'><img src=gone.png style='view-transition-name:b;width:20px;height:20px'>");
        old.Images.Add("red.png", Solid(255, 0, 0));
        old.Images.Add("gone.png", Solid(0, 0, 255));
        ViewTransitionSnapshot snapshot = old.Live.CaptureOutboundViewTransition().Snapshot!;

        // The next page lives elsewhere and hands out its handles in another order.
        var next = new Page("", Paused, "https://example.test/b/page.html");
        next.Images.Add("other.png", Solid(0, 255, 255));
        next.Images.Add("https://example.test/a/red.png", Solid(255, 0, 0));
        ViewTransition inbound = next.Live.StartInboundViewTransition(snapshot);
        inbound.UpdateCallbackSettled(true);
        next.Live.Advance(16);
        next.Live.RunViewTransitionSteps();

        Assert.Equal(["https://example.test/a/gone.png"], inbound.UnresolvedImages);
        Assert.Equal((255, 0, 0), next.Pixel(10, 10));
        Assert.Equal((255, 255, 255), next.Pixel(10, 30));
    }

    [Fact]
    public void AnotherViewportSizeOrATransitionOfTheNewPageSkipsIt()
    {
        ViewTransitionSnapshot snapshot = new Page(Box).Live.CaptureOutboundViewTransition().Snapshot!;

        var narrow = new Page(Moved, width: 150);
        ViewTransition skipped = narrow.Live.StartInboundViewTransition(snapshot);
        Assert.Equal(ViewTransitionError.InvalidState, skipped.Error);
        Assert.Equal([ViewTransitionEventKind.ReadyRejected, ViewTransitionEventKind.Finished], narrow.Events());
        Assert.Null(narrow.Live.ActiveViewTransition);

        var busy = new Page(Moved);
        ViewTransition own = busy.Live.StartViewTransition();
        Assert.Equal(ViewTransitionError.Skipped, busy.Live.StartInboundViewTransition(snapshot).Error);
        Assert.Same(own, busy.Live.ActiveViewTransition);
    }

    [Fact]
    public void WhatCannotBeTakenIsSaid()
    {
        ViewTransitionCaptureResult twice = new Page(Box + Box).Live.CaptureOutboundViewTransition();
        Assert.Null(twice.Snapshot);
        Assert.Equal(ViewTransitionCaptureFailure.DuplicateName, twice.Failure);

        string many = string.Concat(Enumerable.Range(0, 1100).Select(i => "<i style='view-transition-name:n" + i + "'>x</i>"));
        Assert.Equal(ViewTransitionCaptureFailure.TooManyNames, new Page(many).Live.CaptureOutboundViewTransition().Failure);

        // Some 1.5 million glyphs, past what a snapshot holds.
        var page = new Page("<div style='font-size:2px;width:200px;word-break:break-all'>" + new string('a', 1_500_000));
        Assert.Equal(ViewTransitionCaptureFailure.TooLarge, page.Live.CaptureOutboundViewTransition().Failure);
        Assert.Null(page.Live.ActiveViewTransition);
    }
}

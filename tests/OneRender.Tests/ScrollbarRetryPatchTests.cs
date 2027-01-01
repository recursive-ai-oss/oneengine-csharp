using System.Linq;
using OneRender.Image;
using OneRender.Interaction;
using OneRender.Layout;
using OneRender.Painting;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

// A layout that runs again for a scroll bar still says what changed since the tree that was painted.
[Collection("ContainedLayoutSwitch")]
public class ScrollbarRetryPatchTests
{
    private const int W = 400, H = 300;

    // A square as wide as the box it is in fits the box's height only beside the scroll bar, so each layout of the box takes the bar
    // away, finds the content too tall and puts it back.
    private const string Flips = "<div style='overflow:auto;width:200px;height:190px;background:#eee'><div style='aspect-ratio:1;background:#cde'><span id=at>x</span></div></div>";

    [Theory]
    [InlineData("")]
    // With a bar of the page's own, the same before and after.
    [InlineData("<div style='height:600px'>long</div>")]
    public void TheRetriedLayoutIsComparedWithThePaintedTree(string rest)
    {
        bool wasContained = BlockLayoutEngine.ContainedLayoutEnabled;
        BlockLayoutEngine.ContainedLayoutEnabled = false;
        try
        {
            var fonts = FontProviders.CreateDefault();
            MutableDocument document = MutableDocument.Parse("<!DOCTYPE html><body style='margin:0;font:14px/20px sans-serif'><div>head</div>" + Flips + "<div id=tail>tail</div>" + rest);
            using InteractivePage page = InteractivePage.Create(document, new HtmlPageOptions(fonts) { ViewportWidth = W, ViewportHeight = H, Scrollbars = ScrollbarMode.Classic }, null);
            var painter = new Painter();
            var list = new RetainedDisplayList();
            var options = new PaintOptions(W, H) { Fonts = fonts, Scroll = page.Page.Scroll };
            byte[] Pixels() => DisplayListRasterizer.Render(list.Current, W, H, new RasterOptions()).Pixels;
            page.Repaint(painter, list, in options);
            foreach (int step in Enumerable.Range(0, 4))
            {
                int version = page.Page.Fragments.Version;
                document.GetElementById("at").SetInnerHtml(step % 2 == 0 ? "changed words" : "x");
                page.Flush();
                Assert.True(page.Page.Fragments.Version > version + 1, "the layout ran once at step " + step);
                Assert.True(page.Page.Updater!.LayoutDelta.SpansPasses);
                int patched = painter.PatchedPaints;
                page.Repaint(painter, list, in options);
                Assert.True(painter.PatchedPaints == patched + 1, $"step {step}: patch {painter.LastPatchDecline}, mapped {painter.LastMappedDecline}");
                byte[] shown = Pixels();
                painter.Paint(page.Page.Fragments, list, in options);
                Assert.True(shown.AsSpan().SequenceEqual(Pixels()), "a patched list differs from a painted one at step " + step);
            }
        }
        finally
        {
            BlockLayoutEngine.ContainedLayoutEnabled = wasContained;
        }
    }

    // A box that is new to the page and needs a bar runs the layout again, and nothing painted before has that bar.
    [Theory]
    [InlineData("visibility:hidden")]
    [InlineData("background:#eee")]
    public void ABarOfANewBoxIsNoChangeToWhatWasPainted(string style)
    {
        var fonts = FontProviders.CreateDefault();
        MutableDocument document = MutableDocument.Parse("<!DOCTYPE html><body style='margin:0;font:14px/20px sans-serif'><div>head</div><div id=at></div><div>tail</div>");
        using InteractivePage page = InteractivePage.Create(document, new HtmlPageOptions(fonts) { ViewportWidth = W, ViewportHeight = H, Scrollbars = ScrollbarMode.Classic }, null);
        var painter = new Painter();
        var list = new RetainedDisplayList();
        var options = new PaintOptions(W, H) { Fonts = fonts, Scroll = page.Page.Scroll };
        byte[] Pixels() => DisplayListRasterizer.Render(list.Current, W, H, new RasterOptions()).Pixels;
        page.Repaint(painter, list, in options);
        document.GetElementById("at").SetInnerHtml("<div style='overflow:auto;width:200px;height:40px;" + style + "'>a<br>b<br>c<br>d<br>e</div>");
        page.Flush();
        LayoutDelta delta = page.Page.Updater!.LayoutDelta;
        Assert.True(delta.SpansPasses && (delta.Mapped || delta.Aligned), $"spans {delta.SpansPasses}, why {delta.Why} map {delta.MapWhy}");
        page.Repaint(painter, list, in options);
        byte[] shown = Pixels();
        painter.Paint(page.Page.Fragments, list, in options);
        Assert.True(shown.AsSpan().SequenceEqual(Pixels()), "a patched list differs from a painted one");
    }

    // A bar that came is painted from the boxes, which no fragment shows: nothing is patched from such a layout.
    [Fact]
    public void ALayoutThatChangedTheBarsSaysNothing()
    {
        var fonts = FontProviders.CreateDefault();
        MutableDocument document = MutableDocument.Parse("<!DOCTYPE html><body style='margin:0;font:14px/20px sans-serif'><div id=at>x</div>");
        using InteractivePage page = InteractivePage.Create(document, new HtmlPageOptions(fonts) { ViewportWidth = W, ViewportHeight = H, Scrollbars = ScrollbarMode.Classic }, null);
        var painter = new Painter();
        var list = new RetainedDisplayList();
        var options = new PaintOptions(W, H) { Fonts = fonts, Scroll = page.Page.Scroll };
        page.Repaint(painter, list, in options);
        document.GetElementById("at").SetAttribute("style", "height:600px");
        page.Flush();
        LayoutDelta delta = page.Page.Updater!.LayoutDelta;
        Assert.False(delta.SpansPasses || delta.Aligned || delta.Mapped);
    }
}

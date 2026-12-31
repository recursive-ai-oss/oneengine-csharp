using System;
using System.Collections.Generic;
using System.Linq;
using OneRender.Image;
using OneRender.Interaction;
using OneRender.Painting;
using OneRender.Text;
using Xunit;

namespace OneRender.Tests;

// A layout that takes parts of the layout before puts every fragment at the index a layout that wrote it would have used, so that a resized
// image leaves a change set the painted list is patched from. A subtree's slots are not always in tree order: a line is added after the
// atomic inlines in it, and a positioned box's placeholder before the inline-block beside it.
public class ReusedSlotOrderTests
{
    private const int W = 300, H = 400;

    private static byte[] Png(int w, int h) =>
        new RgbaImage(w, h, Enumerable.Range(0, w * h).SelectMany(i => new byte[] { 40, 90, (byte)((i % w) * 255 / w), 255 }).ToArray()).ToPng();

    // What stands before and after the image that changes, which the next layout takes from the one before.
    [Theory]
    [InlineData("<div style='display:flow-root'><a style='display:block'><img src=kept.png width=20 height=10></a></div>")]
    [InlineData("<div style='display:flow-root'><p>words <span style='display:inline-block;width:20px;height:20px;background:red'></span> and more words</p></div>")]
    [InlineData("<div style='display:flow-root'><p><span style='position:absolute;width:1px;height:1px'>x</span><span style='display:inline-block;width:20px;height:20px;background:red'></span> words</p></div>")]
    public void AResizedImageIsPatchedBesideReusedContent(string kept)
    {
        var bytes = new Dictionary<string, byte[]>(StringComparer.Ordinal) { ["kept.png"] = Png(20, 10), ["a.png"] = Png(60, 10), ["b.png"] = Png(60, 10) };
        var store = new ImageStore(a => bytes.GetValueOrDefault(a));
        var fonts = FontProviders.CreateDefault();
        string html = "<!DOCTYPE html><style>body{margin:0;height:300px;font-size:10px}p{margin:2px 0}a.i{display:block}</style><body>"
            // Enough besides, which no image moves, that what an arrival changes is a small part of the page.
            + "<div style='position:absolute;left:200px;top:0;width:80px'>" + string.Concat(Enumerable.Repeat("<p>more</p>", 100)) + "</div>"
            + kept + "<div><a class=i><img src=a.png style='width:60px'></a></div>" + kept + "<div><a class=i><img src=b.png style='width:60px'></a></div>" + kept;
        InteractivePage page = InteractivePage.Create(html, new HtmlPageOptions(fonts) { Images = store, Replaced = store, ViewportWidth = W, ViewportHeight = H, Scrollbars = Layout.ScrollbarMode.Hidden });
        var painter = new Painter();
        var list = new RetainedDisplayList();
        var options = new PaintOptions(W, H) { Fonts = fonts, Images = store, Scroll = page.Page.Scroll };
        byte[] Pixels() => DisplayListRasterizer.Render(list.Current, W, H, new RasterOptions { Images = store }).Pixels;
        page.Repaint(painter, list, in options);

        // Each arrival lays out again what the one before had copied.
        foreach ((string name, int height) in new[] { ("a.png", 30), ("b.png", 45) })
        {
            int patched = painter.PatchedPaints;
            bytes[name] = Png(60, height);
            store.Forget(name);
            page.ImageAvailable();
            page.Repaint(painter, list, in options);

            Assert.True(painter.PatchedPaints == patched + 1, $"{name} was not patched: {painter.LastPatchDecline}, layout {page.Page.Updater!.LayoutDelta.Why} at {page.Page.Updater.LayoutDelta.WhyAt}, contained {page.Page.Updater.ContainedLayouts}");
            byte[] shown = Pixels();
            painter.Paint(page.Page.Fragments, list, in options);
            Assert.True(shown.AsSpan().SequenceEqual(Pixels()), "a patched list differs from a painted one after " + name);
        }
    }
}

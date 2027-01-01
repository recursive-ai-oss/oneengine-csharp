using System.Linq;
using OneRender.Image;
using OneRender.Interaction;
using OneRender.Layout;
using OneRender.Painting;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

// Two whole layouts that do not put their fragments at the same indices are still paired where content was laid out again inside a copy,
// moved to another line, or stands in columns.
[Collection("ContainedLayoutSwitch")]
public class LayoutPairingTests
{
    private const int W = 600, H = 400;

    [Theory]
    // Positioned against a box outside what the next layout copies: the copy is copied and what is positioned in it laid out again.
    [InlineData("<div style='position:relative'><div style='display:flow-root'>x<span style='position:absolute;top:50%'>tip words</span></div><div id=at></div></div>", "<b style='display:block'>new</b>")]
    [InlineData("<div style='position:relative'><ul><li><a style='display:inline-flex'><span style='display:inline-block'>b</span><span style='position:absolute;top:50%;width:80px'>tip words</span></a></li></ul><div id=at></div></div>", "<b style='display:block'>new</b>")]
    // A button, with a line of its own, goes to another line.
    [InlineData("<div style='width:150px'><span id=at>one </span><button>press me</button></div>", "two three four ")]
    // Columns are new fragments in every layout.
    [InlineData("<div style='columns:2;width:300px;height:60px'><p>a<br>b<br>c<br>d<br>e</p></div><div id=at></div>", "<b style='display:block'>new</b>")]
    public void TheTwoLayoutsArePaired(string body, string added)
    {
        bool wasContained = BlockLayoutEngine.ContainedLayoutEnabled;
        BlockLayoutEngine.ContainedLayoutEnabled = false;
        try
        {
            var fonts = FontProviders.CreateDefault();
            MutableDocument document = MutableDocument.Parse("<!DOCTYPE html><body style='margin:0;font:14px/20px sans-serif'>" + body + "<div>tail</div>");
            using InteractivePage page = InteractivePage.Create(document, new HtmlPageOptions(fonts) { ViewportWidth = W, ViewportHeight = H }, null);
            var painter = new Painter();
            var list = new RetainedDisplayList();
            var options = new PaintOptions(W, H) { Fonts = fonts, Scroll = page.Page.Scroll };
            byte[] Pixels() => DisplayListRasterizer.Render(list.Current, W, H, new RasterOptions()).Pixels;
            page.Repaint(painter, list, in options);

            // The first change lays out with nothing remembered; the second reuses it.
            foreach (int step in Enumerable.Range(0, 3))
            {
                MutableNode at = document.GetElementById("at");
                at.SetInnerHtml(string.Concat(Enumerable.Repeat(added, step + 1)));
                page.Flush();
                LayoutDelta delta = page.Page.Updater!.LayoutDelta;
                if (step > 0)
                {
                    Assert.True(delta.Mapped || delta.Aligned, $"step {step}: why {delta.Why} map {delta.MapWhy}");
                }

                page.Repaint(painter, list, in options);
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

    // A layout of part of a tree keeps the borders of the fragments it gave up: they are no difference to the next layout.
    [Fact]
    public void BordersOfAFragmentGivenUpDoNotKeepTwoTreesApart()
    {
        var fonts = FontProviders.CreateDefault();
        MutableDocument document = MutableDocument.Parse("<!DOCTYPE html><style>body{margin:0;font:14px/20px sans-serif}table{border-collapse:collapse}td{border:1px solid}</style>"
            + "<body><table><tr><td>a<td>b</table><div id=at></div><div>tail</div>");
        using InteractivePage page = InteractivePage.Create(document, new HtmlPageOptions(fonts) { ViewportWidth = W, ViewportHeight = H }, null);
        FragmentTree tree = page.Page.Fragments;
        int bordered = Enumerable.Range(0, tree.Count).First(i => tree.TryGetTableBorders(i, out _));
        Assert.True(tree.TryGetTableBorders(bordered, out TableBorderPaint paint));
        // What a slot that was given up leaves.
        tree.SetTableBorders(tree.Count, in paint);

        document.GetElementById("at").SetInnerHtml("<b style='display:block'>new</b>");
        page.Flush();

        LayoutDelta delta = page.Page.Updater!.LayoutDelta;
        Assert.True(delta.Mapped, $"why {delta.Why} map {delta.MapWhy}");
    }
}

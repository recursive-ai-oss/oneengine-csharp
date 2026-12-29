using OneRender.Image;
using OneRender.Interaction;
using OneRender.Layout;
using OneRender.Painting;
using OneRender.Tree;
using Xunit;

namespace OneRender.Tests;

/// <summary>Kept glyph coverage and filter results: nothing is worked out again for a picture drawn again, and the pixels are the same.</summary>
public class GlyphMaskTests
{
    private const int W = 500, H = 300;

    private static DisplayList Open(string body)
    {
        var fonts = FontProviders.CreateDefault();
        var page = InteractivePage.Create(ScrollCostTests.Doc(body), new HtmlPageOptions(fonts) { ViewportWidth = W, ViewportHeight = H });
        var list = new RetainedDisplayList();
        var options = new PaintOptions(W, H) { Fonts = fonts, Scroll = page.Page.Scroll };
        page.Repaint(new Painter(), list, in options);
        return list.Current;
    }

    private static byte[] Draw(DisplayList list)
    {
        var image = new RgbaImage(W, H, new byte[W * H * 4]);
        DisplayListRasterizer.RenderWindow(list, image, 0, 0);
        return image.Pixels;
    }

    [Fact]
    public void TextDrawnAgainIsNotRasterizedAgain()
    {
        DisplayList list = Open("<p style='font-size:17.3px;margin:3.4px'>The quick brown fox, <b>boldly</b> and <i>slanted</i>.</p><p style='color:rgba(10,20,200,.5)'>Half there</p>");
        GlyphMasks.Clear();
        int before = GlyphMasks.t_rasterized;
        byte[] first = Draw(list);
        Assert.True(GlyphMasks.t_rasterized > before);
        before = GlyphMasks.t_rasterized;
        Assert.Equal(first, Draw(list));
        Assert.Equal(before, GlyphMasks.t_rasterized);
    }

    [Fact]
    public void AFilteredLayerThatDidNotChangeIsNotFilteredAgain()
    {
        DisplayList list = Open("<div style='width:200px;height:80px;margin:20px;background:#c33;filter:blur(3px) drop-shadow(4px 4px 2px #000)'>blurred</div>");
        FilterResults.Clear();
        byte[] first = Draw(list);
        int before = FilterResults.t_hits;
        Assert.Equal(first, Draw(list));
        Assert.Equal(before + 1, FilterResults.t_hits);

        // Another input under the same filters is filtered.
        DisplayList other = Open("<div style='width:200px;height:80px;margin:20px;background:#3c3;filter:blur(3px) drop-shadow(4px 4px 2px #000)'>blurred</div>");
        Assert.NotEqual(first, Draw(other));
        Assert.Equal(before + 1, FilterResults.t_hits);
    }
}

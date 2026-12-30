using System.Linq;
using OneRender.Image;
using OneRender.Interaction;
using OneRender.Painting;
using OneRender.Tree;
using Xunit;

namespace OneRender.Tests;

/// <summary>
/// A blur or drop shadow drawn a tile at a time: the layer's size differs from tile to tile and what it holds changes, and the working
/// arrays still come from those kept. Runs alone: the arrays kept are shared by the process.
/// </summary>
[Collection("AllocationCounts")]
public class FilterAllocationTests
{
    private const int W = 1080, Tile = 256, PageHeight = 1400;

    [Theory]
    [InlineData("drop-shadow(0 4px 8px #0008)")]
    [InlineData("drop-shadow(0 8px 24px #000a)")]
    [InlineData("blur(6px)")]
    public void TilesOfAShadowedElementMakeNoNewBuffers(string filter)
    {
        DisplayList[] lists = [List(filter, "#000"), List(filter, "#520")];
        var raster = new RasterOptions { DevicePixelRatio = 2.625f };
        var tile = new RgbaImage(W, Tile, new byte[W * Tile * 4]);
        long limit = ImageMemory.EffectArrayLimit;
        try
        {
            // A phone's limit.
            ImageMemory.EffectArrayLimit = 16 << 20;
            FilterResults.Clear();
            int draws = 0;
            void Pass()
            {
                for (int y = 0; y < PageHeight; y += Tile)
                {
                    DisplayListRasterizer.RenderWindow(lists[draws++ % 2], tile, 0, y, default, raster);
                }
            }

            for (int i = 0; i < 4; i++)
            {
                Pass();
            }

            long least = long.MaxValue;
            for (int i = 0; i < 6; i++)
            {
                long start = GC.GetAllocatedBytesForCurrentThread();
                Pass();
                least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - start);
            }

            // Six tiles, under 400 KB each. One layer here is 1 to 3 MB of pixels, and its float buffers were four times that each; what is left
            // is the small objects and row buffers of filling.
            Assert.True(least < 6 * 400_000, $"{least} B");
        }
        finally
        {
            ImageMemory.EffectArrayLimit = limit;
            FilterResults.Clear();
        }
    }

    // A single blur or shadow goes from pixels to pixels; with a second function, here one that changes nothing, the same chain goes
    // through a float layer. Both draw the same, for offsets past the blur's reach and layers shorter than its window too.
    [Theory]
    [InlineData("drop-shadow(3px 4px 2px #0009)", 40)]
    [InlineData("drop-shadow(-60px 70px 1px #f009)", 40)]
    [InlineData("drop-shadow(5px -7px 0 #00f)", 40)]
    [InlineData("drop-shadow(0 6px 30px #000c)", 4)]
    [InlineData("drop-shadow(0 6px 30px #000c)", 500)]
    [InlineData("blur(2px)", 40)]
    [InlineData("blur(40px)", 6)]
    [InlineData("blur(12px)", 300)]
    public void ASingleFilterDrawsAsTheSameFilterInAChain(string filter, int height)
    {
        var raster = new RasterOptions();
        FilterResults.Clear();
        RgbaImage one = DisplayListRasterizer.Render(List(filter, "#000", height), 300, 700, raster);
        RgbaImage two = DisplayListRasterizer.Render(List(filter + " opacity(1)", "#000", height), 300, 700, raster);
        Assert.Equal(two.Pixels, one.Pixels);
    }

    private static DisplayList List(string filter, string color, int height = 500)
    {
        string body = $"<div style='margin:100px 40px;width:200px;height:{height}px;background:#fc8;color:{color};overflow:hidden;filter:{filter}'>"
            + string.Concat(Enumerable.Repeat("words in the box ", 40)) + "</div>";
        var fonts = FontProviders.CreateDefault();
        var page = InteractivePage.Create(ScrollCostTests.Doc(body), new HtmlPageOptions(fonts) { ViewportWidth = 412, ViewportHeight = PageHeight });
        var painter = new Painter();
        var list = new RetainedDisplayList();
        var options = new PaintOptions(412, PageHeight) { Fonts = fonts, Scroll = page.Page.Scroll };
        page.Repaint(painter, list, in options);
        return list.Current;
    }
}

using System.Linq;
using OneRender.Image;
using OneRender.Interaction;
using OneRender.Layout;
using OneRender.Painting;
using OneRender.Tree;
using Xunit;

namespace OneRender.Tests;

/// <summary>Blurred shadow masks: kept between drawings, and built from a shortened box where the sides are straight.</summary>
public class ShadowMaskTests(ITestOutputHelper output)
{
    private const int W = 500, H = 420;

    private static DisplayList Open(string style, float dpr = 1f)
    {
        var fonts = FontProviders.CreateDefault();
        string html = ScrollCostTests.Doc($"<div style='position:absolute;left:60.3px;top:50.6px;width:330px;height:270px;background:#fff;{style}'></div>");
        var page = InteractivePage.Create(html, new HtmlPageOptions(fonts) { ViewportWidth = W, ViewportHeight = H });
        var painter = new Painter();
        var list = new RetainedDisplayList();
        var options = new PaintOptions(W, H) { Fonts = fonts, Scroll = page.Page.Scroll, DevicePixelRatio = dpr };
        page.Repaint(painter, list, in options);
        return list.Current;
    }

    private static byte[] Draw(DisplayList list)
    {
        var image = new RgbaImage(W, H, new byte[W * H * 4]);
        DisplayListRasterizer.RenderWindow(list, image, 0, 0);
        return image.Pixels;
    }

    [Theory]
    [InlineData("box-shadow:0 2px 6px 2px rgba(60,64,67,.3)", 1f)]
    [InlineData("box-shadow:3.5px -4.25px 20px #246;border-radius:12px 30px 4px 0", 1f)]
    [InlineData("box-shadow:0 0 0 1px #000, 0 10px 30px -5px rgba(0,0,0,.5);border-radius:8px", 1.25f)]
    [InlineData("box-shadow:5px 5px 48px 6px #000", 1f)]
    [InlineData("box-shadow:0 0 70px #000;border-radius:20px", 1f)]
    [InlineData("box-shadow:inset 0 0 12px #000;border-radius:16px", 1f)]
    [InlineData("box-shadow:inset 6px -3px 40px 4px #c00", 1f)]
    [InlineData("box-shadow:0 0 9px #000;border-radius:50%", 1f)]
    [InlineData("box-shadow:40px 30px 8px #000;overflow:hidden", 2f)]
    public void AShortenedMaskDrawsWhatTheWholeOneDraws(string style, float dpr)
    {
        DisplayList list = Open(style, dpr);
        ShadowMasks.Clear();
        byte[] whole;
        Rasterizer.t_wholeMasks = true;
        try
        {
            whole = Draw(list);
        }
        finally
        {
            Rasterizer.t_wholeMasks = false;
        }

        Assert.NotEqual(Draw(Open("", dpr)), whole);

        ShadowMasks.Clear();
        byte[] shortened = Draw(list);
        int worst = 0, differing = 0;
        for (int i = 0; i < whole.Length; i++)
        {
            int d = System.Math.Abs(whole[i] - shortened[i]);
            worst = System.Math.Max(worst, d);
            differing += d > 0 ? 1 : 0;
        }

        output.WriteLine($"worst {worst}, {differing} bytes");
        Assert.True(worst <= 1, $"worst {worst}, {differing} bytes");
    }

    [Fact]
    public void AShadowDrawnAgainIsNotBlurredAgain()
    {
        const string Style = "box-shadow:0 2px 6px 2px rgba(0,0,0,.3), inset 0 0 5px #000;border-radius:6px;text-shadow:1px 1px 3px #000;font-size:20px;";
        DisplayList list = Open(Style);
        ShadowMasks.Clear();
        int before = Rasterizer.t_blurs;
        byte[] first = Draw(list);
        Assert.True(Rasterizer.t_blurs > before);
        before = Rasterizer.t_blurs;
        Assert.Equal(first, Draw(list));
        Assert.Equal(before, Rasterizer.t_blurs);

        // A taller box casts the same corners and sides.
        Draw(Open(Style + "height:200px"));
        Assert.Equal(before, Rasterizer.t_blurs);
    }

    [Fact]
    public void ATextShadowDrawnAgainIsNotBlurredAgain()
    {
        var fonts = FontProviders.CreateDefault();
        var page = InteractivePage.Create(ScrollCostTests.Doc("<p style='font-size:30px;text-shadow:2px 3px 4px #c00'>shadowed</p>"), new HtmlPageOptions(fonts) { ViewportWidth = W, ViewportHeight = H });
        var list = new RetainedDisplayList();
        var options = new PaintOptions(W, H) { Fonts = fonts, Scroll = page.Page.Scroll };
        page.Repaint(new Painter(), list, in options);
        ShadowMasks.Clear();
        byte[] first = Draw(list.Current);
        int before = Rasterizer.t_blurs;
        Assert.Equal(first, Draw(list.Current));
        Assert.Equal(before, Rasterizer.t_blurs);
    }
}

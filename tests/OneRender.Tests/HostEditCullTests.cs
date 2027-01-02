using System;
using System.Text;
using OneRender.Image;
using OneRender.Interaction;
using OneRender.Painting;
using Xunit;

namespace OneRender.Tests;

/// <summary>
/// A scroll container keeps leaving out what it cannot show while a host inside it is edited. A retained list that is patched and scrolled
/// through typing, selecting and wheeling shows the pixels of a paint that leaves nothing out.
/// </summary>
public class HostEditCullTests
{
    private const int W = 600, H = 420;

    private static byte[] Pixels(DisplayList list) => DisplayListRasterizer.Render(list, W, H, new RasterOptions { Background = PaintColor.White }).Pixels;

    private static void Key(InteractivePage p, string key, KeyModifiers modifiers = default)
    {
        p.HandleKey(new KeyInput { Down = true, Key = key, Code = key, Modifiers = modifiers });
        p.HandleKey(new KeyInput { Down = false, Key = key, Code = key, Modifiers = modifiers });
    }

    [Theory]
    [InlineData(1, "")]
    [InlineData(2, "")]
    [InlineData(3, "")]
    // A positioned host paints outside its scroller's scope, as editors that position themselves do.
    [InlineData(1, "position:relative;white-space:pre-wrap;")]
    [InlineData(2, "position:relative;white-space:pre-wrap;")]
    [InlineData(3, "position:absolute;left:4px;top:2px;width:500px;")]
    public void EditingALongHostShowsAFreshPaintAfterEveryStep(int seed, string host)
    {
        var sb = new StringBuilder("<!DOCTYPE html><body style='margin:0'><div id=s style='overflow:auto;width:560px;height:380px'><div id=e contenteditable style='font:13px monospace;").Append(host).Append("'>");
        for (int i = 0; i < 600; i++)
        {
            sb.Append("<p>Paragraph ").Append(i).Append(" has <b>some</b> words, and a <span style='background:#fc0'>mark</span>.</p>");
            if (i % 50 == 7)
            {
                sb.Append("<p><br></p>");
            }
        }

        var fonts = FontProviders.CreateDefault();
        InteractivePage p = InteractivePage.Create(sb.Append("</div></div>").ToString(), new HtmlPageOptions(fonts) { ViewportWidth = W, ViewportHeight = H });
        var painter = new Painter();
        var list = new RetainedDisplayList();
        var options = new PaintOptions(W, H) { Fonts = fonts, Scroll = p.Page.Scroll };
        p.Focus(p.Page.Document.GetElementById("e"));
        p.Repaint(painter, list, in options);
        var rng = new Random(seed);
        int least = int.MaxValue;
        for (int step = 0; step < 60; step++)
        {
            int what = rng.Next(8);
            switch (what)
            {
                case 0: Key(p, "Enter"); break;
                case 1: Key(p, "Backspace"); break;
                case 2: p.InsertText("typed ", step * 30); break;
                case 3:
                    for (int k = rng.Next(40); k >= 0; k--)
                    {
                        Key(p, "ArrowDown", rng.Next(3) == 0 ? KeyModifiers.Shift : default);
                    }

                    break;
                case 4: p.SelectAll(); break;
                case 5: Key(p, "ArrowLeft"); break;
                case 6: p.HandlePointer(Ix.Down(40, rng.Next(20, 360), step * 1000)); p.HandlePointer(Ix.Up(40, 100, (step * 1000) + 10)); break;
                default: p.HandleWheel(new WheelInput { X = 100, Y = 100, DeltaY = rng.Next(-2000, 3000) }); break;
            }

            p.Repaint(painter, list, in options);
            painter.PatchScroll(list);
            least = Math.Min(least, list.Current.Count);
            byte[] shown = Pixels(list.Current);
            Painter.DisableCulling = true;
            try
            {
                var fresh = new RetainedDisplayList();
                p.Repaint(new Painter(), fresh, in options);
                Assert.True(Pixels(fresh.Current).AsSpan().SequenceEqual(shown), "step " + step + " (" + what + ") differs from a paint that leaves nothing out");
            }
            finally
            {
                Painter.DisableCulling = false;
            }
        }

        // Six hundred paragraphs make several thousand items when none is left out.
        Assert.True(least < 600, "least items " + least);
    }
}

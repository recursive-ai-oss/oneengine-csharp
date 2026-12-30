using System;
using OneFont;
using OneRender.Image;
using OneRender.TestSupport;
using Xunit;

namespace OneRender.Tests;

/// <summary>Which runs get synthesized super- and subscripts (CSS Fonts 4 section 6.3).</summary>
public class FontVariantSynthesisScopeTests
{
    private static double Width(string text, bool sub)
    {
        var fb = new FontBuilder(1000) { FamilyName = "Plain" };
        fb.Map('A', fb.AddGlyph(ColorFontMaker.Box(0, 0, 900, 800), 1000));
        fb.Map('\uE000', fb.AddGlyph(ColorFontMaker.Box(0, 0, 900, 800), 1000));
        fb.Map(' ', fb.AddGlyph(null, 1000));
        string css = "@font-face{font-family:p;src:url(data:font/ttf;base64," + Convert.ToBase64String(fb.Build()) + ")}span{font:20px p;white-space:pre"
            + (sub ? ";font-variant-position:sub" : string.Empty) + "}";
        HtmlPage page = HtmlPage.Create("<!DOCTYPE html><style>body{margin:0}" + css + "</style><div><span id=s>" + text + "</span></div>",
            new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 800, ViewportHeight = 100 });
        double width = 0;
        for (int i = 0; i < page.Fragments.Count; i++)
        {
            double w = page.Fragments.BorderBoxOf(i).Width;
            if (w > 0 && w < 800)
            {
                width = Math.Max(width, w);
            }
        }

        return width;
    }

    [Fact]
    public void ALetterWithNoFormIsSynthesizedAndPrivateUseAndSpacesAreNot()
    {
        Assert.True(Width("AAA", true) < Width("AAA", false) - 5);
        Assert.Equal(Width("\uE000 \uE000", false), Width("\uE000 \uE000", true), 0.01);
    }
}

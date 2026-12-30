using OneRender.Image;
using OneRender.Tests.Text;
using OneRender.Text;
using Xunit;

namespace OneRender.Tests;

/// <summary>Cursive text across inline box boundaries that change no styling (CSS Text 3 section 4.4).</summary>
public class ArabicAcrossBoxesTests
{
    private static RgbaImage Render(string body)
    {
        var catalog = TestFonts.Defaults();
        catalog.AddFont(TestFonts.Data("NotoSansArabic-Subset-Regular.ttf"), "Arabic", 400, Style.FontStyleKind.Normal, 100);
        return HtmlRender.ToImage(
            "<!DOCTYPE html><div dir=rtl style='font:60px Arabic'>" + body + "</div>",
            new HtmlRenderOptions { Width = 200, Height = 100, Fonts = new TextFontProvider(catalog) });
    }

    [Theory]
    [InlineData("\u0645<span>\u0644</span>\u0627", "\u0645\u0644\u0627")]
    [InlineData("\u0644<span></span>\u0627", "\u0644\u0627")]
    [InlineData("<span style='font-family:serif'>\u200D</span>\u0645", "\u200D\u0645")]
    [InlineData("<div style='width:0'>\u0645\u064A<span style='color:black'>&shy;</span>\u0645\u0649</div>", "<div style='width:0'>\u0645\u064A&shy;\u0645\u0649</div>")]
    public void BoxBoundariesDoNotBreakJoiningOrLigatures(string split, string whole) => Assert.Equal(Render(whole).Pixels, Render(split).Pixels);
}

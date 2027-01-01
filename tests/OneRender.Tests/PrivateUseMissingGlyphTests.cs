using OneRender.Image;

namespace OneRender.Tests;

/// <summary>A private-use character no font has shows a missing glyph symbol (CSS Fonts 4 section 5.4).</summary>
public class PrivateUseMissingGlyphTests
{
    [Theory]
    [InlineData("&#xE0AD;", true)]
    [InlineData("&#x100000;", true)]
    [InlineData("&#x4E00;", false)]
    public void OnlyAPrivateUseCharacterShowsTheMissingGlyph(string character, bool ink)
    {
        RgbaImage image = HtmlRender.ToImage("<p style='font:60px Arial'>" + character + "</p>",
            new HtmlRenderOptions { Width = 100, Height = 100 }, TestContext.Current.CancellationToken);
        Assert.Equal(ink, Array.Exists(image.Pixels, channel => channel < 128));
    }
}

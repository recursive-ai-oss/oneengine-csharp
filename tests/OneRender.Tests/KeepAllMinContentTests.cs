using Xunit;

namespace OneRender.Tests;

/// <summary>The min-content width under <c>word-break: keep-all</c> and <c>auto-phrase</c> (CSS Text 4 section 5).</summary>
public class KeepAllMinContentTests
{
    private static double Width(string style, string text, string lang = "ja") => TableLayoutTests.Run(
        "<div lang=" + lang + " style='font:20px serif'><div id=t style='" + style + "'>" + text + "</div></div>")["t"].Width;

    [Theory]
    [InlineData("word-break:keep-all")]
    [InlineData("word-break:auto-phrase")]
    public void ABreakKeptForOverflowDoesNotNarrowTheMinContentWidth(string style)
    {
        // One phrase with small kana and a closing full stop: the narrowest box still holds it on one line, the stop at full width.
        const string Phrase = "\u884C\u304D\u307E\u3057\u3087\u3046\u3002";
        Assert.Equal(Width("width:max-content", Phrase), Width("width:min-content;" + style, Phrase), 1.0);
    }

    [Fact]
    public void TheMinContentWidthOfAutoPhraseIsItsLongestPhrase()
    {
        const string Text = "\u697D\u3057\u3044\u30C9\u30E9\u30A4\u30D6";
        Assert.Equal(Width("width:max-content", "\u30C9\u30E9\u30A4\u30D6"), Width("width:min-content;word-break:auto-phrase", Text), 1.0);
    }
}

using OneRender.Image;
using OneRender.Interaction;
using OneRender.TestSupport;
using RecursiveAI.OneHtml;
using Xunit;

namespace OneRender.Tests;

/// <summary>A raised initial letter moves with the first line that <c>text-box-trim</c> trims (CSS Inline 3 sections 6.2 and 7.3).</summary>
public class TextBoxTrimInitialLetterTests
{
    private static (double Letter, double Line) Tops(string trim)
    {
        InteractivePage p = InteractivePage.Create(
            "<!DOCTYPE html><style>body{margin:0}div{font:40px/1 'Liberation Mono';text-box:" + trim + " text}p{margin:0;height:100px}"
            + "div::first-letter{initial-letter:2 1}</style><p></p><div id=t>ApEx</div>",
            new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300 });
        Node text = p.Page.Document.GetElementById("t").FirstChild;
        return (p.Layout.GetRangeBoundingClientRect(text, 0, text, 1).Y, p.Layout.GetRangeBoundingClientRect(text, 1, text, 2).Y);
    }

    [Fact]
    public void TheLetterStaysRaisedAboveTheTrimmedLine()
    {
        (double letter, double rest) = Tops("none");
        (double trimmedLetter, double trimmedRest) = Tops("trim-start");
        Assert.Equal(letter - rest, trimmedLetter - trimmedRest, 0.5);
        Assert.True(trimmedRest < rest - 1);
    }
}

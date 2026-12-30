using OneRender.Image;
using OneRender.Interaction;
using OneRender.Layout;
using RecursiveAI.OneHtml;

namespace OneRender.FontPackageTests;

// CSS Text 4 section 8.6 (text-spacing-trim), measured on the CJK package's fullwidth punctuation.
public class TextSpacingTrimTests
{
    public TextSpacingTrimTests() => AllPackages.RegisterAll();

    // The right edge of the ink of one line of 40px Japanese text.
    private static int RightEdge(string text, string value, int width = 600)
    {
        RgbaImage img = HtmlRender.ToImage(
            "<html lang=ja><body style='margin:0;font:40px sans-serif;text-spacing-trim:" + value + "'><p style='margin:0'>" + text + "</p></body></html>",
            new HtmlRenderOptions { Width = width, Height = 200 });
        int right = 0;
        for (int y = 0; y < img.Height; y++)
        {
            for (int x = right; x < img.Width; x++)
            {
                if (img.Pixels[((y * img.Width) + x) * 4] < 128)
                {
                    right = x;
                }
            }
        }

        return right;
    }

    [Theory]
    [InlineData("\u56FD\uFF08\uFF08\u56FD")] // opening after opening
    [InlineData("\u56FD\uFF09\uFF09\u56FD")] // closing before closing
    [InlineData("\u56FD\u30FB\uFF08\u56FD")] // opening after a middle dot
    public void AnAdjacentPairLosesHalfAnEm(string text)
    {
        Assert.InRange(RightEdge(text, "space-all") - RightEdge(text, "normal"), 19, 21);
    }

    [Fact]
    public void TrimStartSetsAnOpeningMarkFlushAtTheStartOfTheLine()
    {
        Assert.InRange(RightEdge("\uFF08\u56FD", "normal") - RightEdge("\uFF08\u56FD", "trim-start"), 19, 21);
        Assert.Equal(RightEdge("\uFF08\u56FD", "normal"), RightEdge("\uFF08\u56FD", "space-first"));
    }

    [Fact]
    public void NormalTrimsAClosingMarkAtTheEndOfTheLineOnlyWhenItWouldNotFit()
    {
        // Room for three and a half characters: the closing mark stays on the line with its blank half taken off.
        const string text = "\u56FD\u56FD\u56FD\uFF09";
        Assert.Equal(RightEdge(text, "space-all"), RightEdge(text, "normal", width: 141));
        Assert.True(RightEdge(text, "space-all", width: 141) < 120);
    }

    // Section 8.6.3 leaves the class of full stops and commas open: at the end of a line they keep their width.
    [Theory]
    [InlineData("\u3002")]
    [InlineData("\u3001")]
    public void AFullStopOrCommaThatDoesNotFitWraps(string mark)
    {
        // Both break the line the same way: the mark is not trimmed to make it fit.
        Assert.Equal(RightEdge("\u56FD\u56FD\u56FD" + mark, "space-all", width: 141), RightEdge("\u56FD\u56FD\u56FD" + mark, "normal", width: 141));
        Assert.InRange(RightEdge("\u56FD\u3002\uFF09", "space-all") - RightEdge("\u56FD\u3002\uFF09", "normal"), 19, 21);
    }

    // A range over one character is as wide as its advance: the mark that lost its blank half is the narrow one, not its neighbour.
    [Theory]
    [InlineData("\u300A\u300A", 40, 20)]
    [InlineData("\u300B\u300A", 40, 20)]
    [InlineData("\u30FB\u300A", 40, 20)]
    public void TheBoxOfATrimmedOpeningMarkStartsAtItsPenPosition(string text, int first, int second)
    {
        InteractivePage p = InteractivePage.Create(
            "<html lang=ja><body style='margin:0;font:40px sans-serif'><p id=t style='margin:0'>" + text + "</p></body></html>",
            new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 600, ViewportHeight = 200 });
        Node node = p.Page.Document.GetElementById("t").FirstChild;
        Assert.Equal(first, p.Layout.GetRangeBoundingClientRect(node, 0, node, 1).Width, 0.5);
        Rect after = p.Layout.GetRangeBoundingClientRect(node, 1, node, 2);
        Assert.Equal(first, after.X, 0.5);
        Assert.Equal(second, after.Width, 0.5);
    }
}

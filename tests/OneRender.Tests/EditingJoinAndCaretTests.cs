using OneRender.Image;
using OneRender.Interaction;
using OneRender.Layout;
using OneRender.Painting;
using OneRender.TestSupport;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>
/// Joining a line into the one before it, the caret after a trailing break, and a double press
/// beside the content. Expected values from Chrome.
/// </summary>
public class EditingJoinAndCaretTests
{
    private static (MutableDocument Doc, InteractivePage Page) Make(string html)
    {
        MutableDocument md = MutableDocument.Parse("<!DOCTYPE html>" + html);
        return (md, InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 800, ViewportHeight = 600, Scrollbars = ScrollbarMode.Hidden }));
    }

    private static MutableNode Find(MutableDocument md, string selector) => md.Root.QuerySelector(selector);

    [Theory]
    [InlineData("<span id=\"s\">two</span>", "two")]
    [InlineData("<span><span class=\"c\">two</span></span>", "two")]
    [InlineData("<font>two</font>", "two")]
    [InlineData("<span id=\"s\"><i>two</i></span>", "<i>two</i>")]
    [InlineData("<span style=\"color:red\">two</span>", "<span style=\"color: red;\">two</span>")]
    [InlineData("<span id=\"s\">two</span> three", "<span id=\"s\">two</span> three")]
    [InlineData("<span id=\"s\">two<select style=\"visibility:hidden\"></select></span>", "two</div><span id=\"s\"><select style=\"visibility:hidden\"></select></span>")]
    public void ASpanWithoutStyleThatIsAllThatJoinsIsLeftBehind(string next, string joined)
    {
        var (md, p) = Make("<div contenteditable=true id=e><div id=first>one</div>\n" + next + "</div>");
        p.Focus(Find(md, "#e"));
        p.CollapseSelection(Find(md, "#first").FirstChild, 3);
        p.HandleKey(Ix.Key("Delete"));
        p.Flush();
        string expected = "<div id=\"first\">one" + joined + (joined.Contains("</div>", StringComparison.Ordinal) ? "" : "</div>");
        Assert.Equal(expected, Find(md, "#e").GetHtml());
    }

    [Fact]
    public void ASpanAStyleSheetStylesStaysWhenItJoins()
    {
        var (md, p) = Make("<style>#s{color:red}</style><div contenteditable=true id=e><div id=first>one</div><span id=s>two</span></div>");
        p.Focus(Find(md, "#e"));
        p.CollapseSelection(Find(md, "#first").FirstChild, 3);
        p.HandleKey(Ix.Key("Delete"));
        p.Flush();
        Assert.Equal("<div id=\"first\">one<span id=\"s\">two</span></div>", Find(md, "#e").GetHtml());
    }

    [Fact]
    public void TheCaretAfterTheBreakThatEndsAPreformattedHostIsOnTheLineTheBreakHolds()
    {
        const string Style = "<style>pre{border:2px solid black}</style><pre contenteditable=plaintext-only>";
        static (RgbaImage, Rect) Shot(InteractivePage p)
        {
            p.Flush();
            var list = new RetainedDisplayList();
            p.Repaint(new Painter(), list, new PaintOptions(200, 100) { Fonts = FontProviders.CreateDefault(), Scroll = p.Page.Scroll });
            Assert.True(p.TryGetCompositionRect(out Rect caret));
            return (DisplayListRasterizer.Render(list.Current, 200, 100, new RasterOptions { Background = PaintColor.White }), caret);
        }

        var (md, p) = Make(Style + "a\nb\nc</pre>");
        MutableNode pre = Find(md, "pre");
        p.Focus(pre);
        p.CollapseSelection(pre.FirstChild, 5);
        p.HandleKey(Ix.Key("Backspace"));
        (RgbaImage inText, Rect textCaret) = Shot(p);

        var (md2, q) = Make(Style + "a\nb\n<br></pre>");
        MutableNode other = Find(md2, "pre");
        q.Focus(other);
        q.CollapseSelection(other, 2);
        (RgbaImage afterBreak, Rect breakCaret) = Shot(q);

        Assert.Equal(textCaret, breakCaret);
        Assert.True(textCaret.Y > 40);
        Assert.Equal(inText.Pixels, afterBreak.Pixels);
    }

    [Theory]
    [InlineData(0, 0, "First")]
    [InlineData(3, 30, "First")]
    [InlineData(600, 500, ".")]
    public void ADoublePressBesideTheContentSelectsTheNearestWord(double x, double y, string word)
    {
        var (_, p) = Make("<ul><li>First</li><li>Second</li></ul><div>Some text.</div>");
        p.PointerSelectsText = true;
        p.HandlePointer(Ix.Move(x, y));
        for (int press = 1; press <= 2; press++)
        {
            p.HandlePointer(Ix.Down(x, y, press * 20) with { ClickCount = press });
            p.HandlePointer(Ix.Up(x, y, (press * 20) + 10));
        }

        Assert.Equal(word, p.GetDocumentSelectionText());
    }
}

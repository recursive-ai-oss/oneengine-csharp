using OneRender.Image;
using OneRender.Interaction;
using OneRender.Layout;
using OneRender.TestSupport;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

// Caret movement between lines that do not touch, spaces after a join, plaintext-only hosts and dragging over an image.
public class EditingCaretAndSpaceTests
{
    private static InteractivePage Make(MutableDocument md) =>
        InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 800, ViewportHeight = 600, Scrollbars = OneRender.Layout.ScrollbarMode.Hidden });

    private static (InteractivePage Page, MutableNode Host) Host(string inner, string attributes = "contenteditable")
    {
        MutableDocument md = MutableDocument.Parse("<!DOCTYPE html><body><div id=h " + attributes + ">" + inner + "</div>");
        InteractivePage p = Make(md);
        MutableNode host = md.GetElementById("h");
        p.Focus(host, FocusReason.Script);
        return (p, host);
    }

    private static void Press(InteractivePage p, string key)
    {
        p.HandleKey(Ix.Key(key));
        p.HandleKey(Ix.Key(key, down: false));
    }

    [Fact]
    public void ArrowDownCrossesMarginsAndReachesItemsThatStartFurtherRight()
    {
        MutableDocument md = MutableDocument.Parse("<!DOCTYPE html><style>li::before{content:'* ';display:inline-block}ul{list-style:none}</style><body><div id=h contenteditable><p>abc</p><ul><li>one</li><li><br></li><li>three</li></ul><p>xyz</p></div>");
        InteractivePage p = Make(md);
        MutableNode h = md.GetElementById("h");
        p.Focus(h, FocusReason.Script);
        MutableNode list = h.FirstChild.NextSibling;
        MutableNode first = h.FirstChild.FirstChild;
        Assert.True(p.SetBaseAndExtent(first, 0, first, 0));
        MutableNode empty = list.FirstChild.NextSibling;
        foreach (MutableNode expected in new[] { list.FirstChild.FirstChild, empty, empty.NextSibling.FirstChild, h.LastChild.FirstChild })
        {
            Press(p, "ArrowDown");
            Assert.True(p.TryGetMutableSelection(out MutableNode node, out int offset, out _, out _));
            Assert.Equal((expected, 0), (node, offset));
        }

        foreach (MutableNode expected in new[] { empty.NextSibling.FirstChild, empty, list.FirstChild.FirstChild, first })
        {
            Press(p, "ArrowUp");
            Assert.True(p.TryGetMutableSelection(out MutableNode node, out int offset, out _, out _));
            Assert.Equal((expected, 0), (node, offset));
        }
    }

    [Theory]
    [InlineData("<div>a&nbsp;&nbsp;&nbsp;</div><div>&nbsp;&nbsp;&nbsp;b</div>")]
    [InlineData("<div>a&nbsp;&nbsp;&nbsp;<div>&nbsp;&nbsp;&nbsp;b</div></div>")]
    public void SpacesAJoinBringsTogetherAreWrittenAsOneRun(string markup)
    {
        (InteractivePage p, MutableNode h) = Host(markup);
        MutableNode text = h.FirstChild.FirstChild;
        Assert.True(p.SetBaseAndExtent(text, text.Data.Length, text, text.Data.Length));
        Press(p, "Delete");
        Assert.Equal("<div>a&nbsp; &nbsp; &nbsp; b</div>", h.GetHtml());
    }

    [Theory]
    [InlineData("1st\n2nd", "1st 2nd")]
    [InlineData("<pre>1st\n2nd</pre>", "1st<br>2nd")]
    [InlineData("<div>abc<br>def</div>", "abc<br>def")]
    [InlineData("<noscript>no</noscript>plain  text", "plain text")]
    public void PlaintextOnlyHostThatCollapsesSpaceTakesMarkupAsItWouldShow(string markup, string expected)
    {
        (InteractivePage p, MutableNode h) = Host("", "contenteditable=plaintext-only style='white-space:normal'");
        Assert.True(p.CollapseSelection(h, 0));
        Assert.True(p.ExecCommand("insertHTML", markup));
        Assert.Equal(expected, h.GetHtml());
    }

    [Fact]
    public void ADragOverAnImageSelectsIt()
    {
        MutableDocument md = MutableDocument.Parse("<!DOCTYPE html><style>img{width:100px;height:20px}</style><body>Text <img id=i src='data:image/svg+xml,<svg xmlns=\"http://www.w3.org/2000/svg\"></svg>'></body>");
        InteractivePage p = Make(md);
        p.PointerSelectsText = true;
        MutableNode image = md.GetElementById("i");
        Rect r = p.GetBoundingClientRect(image);
        double x = r.X + (r.Width / 2), y = r.Y + r.Height;
        p.HandlePointer(Ix.Down(x, y, 10));
        p.HandlePointer(Ix.Move(x + 75, y));
        p.HandlePointer(Ix.Up(x + 75, y, 20));
        Assert.True(p.TryGetMutableSelection(out MutableNode node, out int start, out MutableNode end, out int offset));
        Assert.Equal((image.Parent, 1, image.Parent, 2), (node, start, end, offset));
    }

    [Theory]
    [InlineData("<div id=h contenteditable></div>")]
    [InlineData("<input id=h>")]
    public void PasteAsPlainTextOffersTheTextAlone(string markup)
    {
        MutableDocument md = MutableDocument.Parse("<!DOCTYPE html><body>" + markup);
        InteractivePage p = Make(md);
        var clipboard = new Both();
        p.Clipboard = clipboard;
        MutableNode h = md.GetElementById("h");
        p.Focus(h, FocusReason.Script);
        var seen = new List<string>();
        p.Events.AddEventListener(EventTarget.Of(p.FocusedElement), "paste", e => seen.Add(string.Join(",", ((ClipboardEvent)e).ClipboardData!.Types)));
        p.HandleKey(Ix.Key("V", true, KeyModifiers.Control | KeyModifiers.Shift));
        Assert.Equal(["text/plain"], seen);
    }

    private sealed class Both : IDataClipboard
    {
        public string? GetText() => "abc";

        public void SetText(string text)
        {
        }

        public void Read(DataTransfer data) => data.SetData("text/html", "<b>abc</b>");

        public void Write(DataTransfer data)
        {
        }
    }
}

using OneRender.Image;
using OneRender.Interaction;
using OneRender.TestSupport;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

// What insertParagraph, typing over a selection and deleting one leave behind, as the editing tests of WPT and Chrome have it.
public class EditingParagraphTests
{
    private static (InteractivePage Page, MutableNode Host) Make(string inner)
    {
        MutableDocument md = MutableDocument.Parse("<!DOCTYPE html><body><div id=h contenteditable>" + inner + "</div>");
        var p = InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 800, ViewportHeight = 600 });
        MutableNode host = md.GetElementById("h");
        p.Focus(host, FocusReason.Script);
        return (p, host);
    }

    // The first text holding '|' marks the caret; a second '|' in the same text ends a selection.
    private static void Select(InteractivePage p, MutableNode from)
    {
        for (MutableNode n = from.FirstChild; !n.IsNull; n = n.NextSibling)
        {
            if (n.Kind == RecursiveAI.OneHtml.NodeKind.Text && n.Data.IndexOf('|') is int a and >= 0)
            {
                string data = n.Data.Remove(a, 1);
                int b = data.IndexOf('|');
                data = b < 0 ? data : data.Remove(b, 1);
                n.ReplaceData(0, n.Data.Length, data);
                Assert.True(p.SetBaseAndExtent(n, a, n, b < 0 ? a : b));
                return;
            }

            Select(p, n);
        }
    }

    [Theory]
    [InlineData("<ol><li>foo</li><li>|</li></ol>", "<ol><li>foo</li></ol><div><br></div>")]
    [InlineData("<p><b>foo|</b></p>", "<p><b>foo</b></p><p><b><br></b></p>")]
    [InlineData("<h1>foo|</h1>", "<h1>foo</h1><div><br></div>")]
    [InlineData("<div>abc| </div>", "<div>abc</div><div><br></div>")]
    [InlineData("<pre>foo|bar</pre>", "<pre>foo<br>bar</pre>")]
    [InlineData("<ul><li><p>foo|</p></li></ul>", "<ul><li><p>foo</p></li><li><p><br></p></li></ul>")]
    public void InsertParagraph(string markup, string expected)
    {
        // An empty text cannot be written in markup: the marker alone leaves the item empty.
        (InteractivePage p, MutableNode h) = Make(markup);
        Select(p, h);
        p.ExecCommand("insertParagraph");
        Assert.Equal(expected, h.GetHtml());
    }

    // A caret inside an element without content, or a selection of all a block's children, as WPT places them.
    [Theory]
    [InlineData("<div><wbr>abc</div>", "insertParagraph", "<div><br></div><div><wbr>abc</div>")]
    [InlineData("<ol><li><br></li></ol>", "insertParagraph", "<ol><li><br></li><li><br></li></ol>")]
    [InlineData("<p>abc</p>", "insertText", "<p>X</p>")]
    public void PositionsBetweenElements(string markup, string command, string expected)
    {
        (InteractivePage p, MutableNode h) = Make(markup);
        MutableNode block = h.FirstChild;
        MutableNode at = block.LocalName == "ol" ? block.FirstChild.FirstChild : block.FirstChild;
        Assert.True(command == "insertText" ? p.SetBaseAndExtent(block, 0, block, 1) : p.SetBaseAndExtent(at, 0, at, 0));
        p.ExecCommand(command, "X");
        Assert.Equal(expected, h.GetHtml());
    }

    [Theory]
    [InlineData("<p>foo<i>|bar|</i>baz</p>", "insertText", "<p>foo<i>X</i>baz</p>")]
    [InlineData("<p>foo<i>|bar|</i>baz</p>", "delete", "<p>foobaz</p>")]
    public void ASelectionThatIsReplacedOrDeleted(string markup, string command, string expected)
    {
        (InteractivePage p, MutableNode h) = Make(markup);
        Select(p, h);
        p.ExecCommand(command, "X");
        Assert.Equal(expected, h.GetHtml());
    }
}

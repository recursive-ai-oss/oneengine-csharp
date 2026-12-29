using OneRender.Image;
using OneRender.Interaction;
using OneRender.Text;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

// The copy action puts the selection's text on the clipboard as it is shown (white space collapsed), as Chrome does.
public class CopyTextTests
{
    private sealed class MemoryClipboard : ITextClipboard
    {
        public string? Text;

        public string? GetText() => Text;

        public void SetText(string text) => Text = text;
    }

    [Theory]
    [InlineData("\n  <p>line 1</p>\n  <p>line 2<!-- c --></p>\n  <p>line 3</p>\n", "line 1\n\nline 2\n\nline 3")]
    [InlineData("\n  <p>line 1</p>\n  <p>line 2<span hidden>no</span></p>\n", "line 1\n\nline 2")]
    [InlineData("\n  <span>test<div style='display:inline-flex'><button> </button></div>;\n  </span>\n", "test;")]
    [InlineData("\n  <span>test<div style='display:inline-block'><button> </button></div>;\n  </span>\n", "test;")]
    [InlineData("a  <button> b </button>\n c <br> d", "a b c\nd")]
    [InlineData("<pre>  x\n  y</pre><div style='white-space:pre-line'>  p   q\n  r</div>", "  x\n  y\np q\nr")]
    [InlineData("<table><tr><td>a</td> <td>b</td></tr> <tr><td>c</td></tr></table>", "a\tb\nc")]
    public void CopyCollapsesWhiteSpace(string body, string expected)
    {
        MutableDocument md = MutableDocument.Parse("<!DOCTYPE html><div id=copy>" + body + "</div>");
        InteractivePage p = InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300 });
        var clip = new MemoryClipboard();
        p.Clipboard = clip;
        MutableNode copy = md.GetElementById("copy");
        p.SetBaseAndExtent(copy, 0, copy, ChildCount(copy));
        p.HandleKey(Ix.Key("c", m: KeyModifiers.Control));
        Assert.Equal(expected, clip.Text);
    }

    private static int ChildCount(MutableNode n)
    {
        int count = 0;
        for (MutableNode c = n.FirstChild; !c.IsNull; c = c.NextSibling)
        {
            count++;
        }

        return count;
    }
}

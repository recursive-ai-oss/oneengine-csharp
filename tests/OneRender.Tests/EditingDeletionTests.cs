using OneRender.Image;
using OneRender.Interaction;
using OneRender.TestSupport;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

// What a deletion takes with it and what it leaves, as Chrome and the editing tests of WPT have it.
public class EditingDeletionTests
{
    // '|' marks the caret in a text, a second one in the same text the end of a selection; data-sel="a,b" selects children of an element.
    private static (InteractivePage Page, MutableNode Host) Make(string inner)
    {
        MutableDocument md = MutableDocument.Parse("<!DOCTYPE html><body><div id=h contenteditable>" + inner + "</div>");
        var p = InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 800, ViewportHeight = 600 });
        MutableNode host = md.GetElementById("h");
        p.Focus(host, FocusReason.Script);
        Assert.True(Select(p, host));
        return (p, host);
    }

    private static bool Select(InteractivePage p, MutableNode from)
    {
        if (from.Kind == NodeKind.Element && from.GetAttribute("data-sel") is { } sel)
        {
            from.RemoveAttribute("data-sel");
            string[] at = sel.Split(',');
            return p.SetBaseAndExtent(from, int.Parse(at[0]), from, int.Parse(at[1]));
        }

        if (from.Kind == NodeKind.Text && from.Data.IndexOf('|') is int a and >= 0)
        {
            string data = from.Data.Remove(a, 1);
            int b = data.IndexOf('|');
            data = b < 0 ? data : data.Remove(b, 1);
            from.ReplaceData(0, from.Data.Length, data);
            return p.SetBaseAndExtent(from, a, from, b < 0 ? a : b);
        }

        for (MutableNode n = from.FirstChild; !n.IsNull; n = n.NextSibling)
        {
            if (Select(p, n))
            {
                return true;
            }
        }

        return false;
    }

    [Theory]
    // White space that does not show goes with what is deleted beside it.
    [InlineData("<div> a|bc</div>", "delete", "<div>bc</div>")]
    [InlineData("foo|  bar", "forwardDelete", "foobar")]
    [InlineData("<p>ab  |  cd</p>", "delete", "<p>abcd</p>")]
    [InlineData("<div>foo |</div>", "delete", "<div>fo</div>")]
    [InlineData("<div>abc| </div><div> def</div>", "forwardDelete", "<div>abcdef</div>")]
    // An item of a flex container is a block of its own.
    [InlineData("<div style=\"display:flex\"><span>abc</span><span>|def</span></div>", "delete", "<div style=\"display:flex\"><span>abcdef</span></div>")]
    // What is not shown goes with the character before it, and an element with content of its own to show goes whole or is entered.
    [InlineData("foo<span style=\"display:none\">bar</span>|baz", "delete", "fobaz")]
    [InlineData("abc<progress>def</progress>|ghi", "delete", "abcghi")]
    [InlineData("abc|<object>def</object>", "forwardDelete", "abc<object>ef</object>")]
    // Text moved out of a block by a join keeps that block's text styles.
    [InlineData("<p style=\"color:blue\">foo</p><p style=\"color:brown; margin:0\">|bar</p>", "delete", "<p style=\"color:blue\">foo<span style=\"color: brown;\">bar</span></p>")]
    [InlineData("<p style=\"color:blue\">foo</p><p style=\"color:#00f\">|bar</p>", "delete", "<p style=\"color:blue\">foobar</p>")]
    // Backspace from the block after an empty line takes that line, not the text before it.
    [InlineData("<p>foo<br><br></p><p>|bar</p>", "delete", "<p>foo<br>bar</p>")]
    // A rule beside the caret goes alone; the paragraphs stay apart.
    [InlineData("<p>foo</p><hr><p>|bar</p>", "delete", "<p>foo</p><p>bar</p>")]
    [InlineData("<div>abc|<hr>def</div>", "forwardDelete", "<div>abcdef</div>")]
    // Selected list items.
    [InlineData("<ul data-sel=\"0,1\"><li>abc</li></ul>", "delete", "<ul><li><br></li></ul>")]
    [InlineData("<ul data-sel=\"1,2\"><li>a</li><li>b</li><li>c</li></ul>", "delete", "<ul><li>a</li><li>c</li></ul>")]
    // Backspace takes a combining mark off its letter, and a jamo off a syllable.
    [InlineData("a\u0308\u0327|", "delete", "a\u0308")]
    [InlineData("\u1100\u1161\u11a8|", "delete", "\u1100\u1161")]
    public void WhatADeletionLeaves(string markup, string command, string expected)
    {
        (InteractivePage p, MutableNode h) = Make(markup);
        p.ExecCommand(command);
        Assert.Equal(expected, h.GetHtml());
    }

    [Theory]
    [InlineData("<ul><li><br></li><ul><li data-sel=\"0,0\"><br></li></ul></ul>", "<ul><li><br></li><li><br></li></ul>")]
    [InlineData("<ul><li><ul><li data-sel=\"0,0\"><br></li></ul></li></ul>", "<ul><li><br></li></ul>")]
    public void BackspaceInAnEmptyNestedItemMovesItUp(string markup, string expected)
    {
        (InteractivePage p, MutableNode h) = Make(markup);
        p.HandleKey(Ix.Key("Backspace"));
        Assert.Equal(expected, h.GetHtml());
    }

    // Typed over all of a link's text the link stays; over a selection that goes on past it the text comes after it, and an emptied link goes.
    [Theory]
    [InlineData("<a href=\"x\">|abcd|</a>f", "<a href=\"x\">XY</a>f")]
    [InlineData("z<a data-sel=\"0,1\" href=\"x\">abcd</a>f", "z<a href=\"x\">XY</a>f")]
    public void TypingOverTheTextOfALink(string markup, string expected)
    {
        (InteractivePage p, MutableNode h) = Make(markup);
        p.ExecCommand("insertText", "XY");
        Assert.Equal(expected, h.GetHtml());
    }

    [Theory]
    [InlineData(2, 2, "<a href=\"x\">ab</a>XYf")]
    [InlineData(0, 2, "zXYf")]
    public void TypingOverASelectionThatLeavesALink(int start, int end, string expected)
    {
        (InteractivePage p, MutableNode h) = Make(start == 0 ? "z<a href=\"x\">|abcd</a>ef" : "<a href=\"x\">ab|cd</a>def");
        MutableNode link = h.FirstChild.Kind == NodeKind.Element ? h.FirstChild : h.FirstChild.NextSibling;
        Assert.True(p.SetBaseAndExtent(link.FirstChild, start, link.NextSibling, end - (start == 0 ? 1 : 0)));
        p.ExecCommand("insertText", "XY");
        Assert.Equal(expected, h.GetHtml());
    }

    [Fact]
    public void DeletingAnEmptyLineBeforeABlockGoesIntoTheBlock()
    {
        (InteractivePage p, MutableNode h) = Make("<b data-sel=\"0,0\"><br></b><div>def</div>");
        p.HandleKey(Ix.Key("Delete"));
        p.ExecCommand("insertText", "X");
        Assert.Equal("<div>Xdef</div>", h.GetHtml());
    }

    [Fact]
    public void TextTypedAfterDeletingAWholeFormattedElementKeepsItsFormat()
    {
        (InteractivePage p, MutableNode h) = Make("<div data-sel=\"1,2\">abc<b>def</b>ghi</div>");
        p.ExecCommand("delete");
        p.ExecCommand("insertText", "d");
        Assert.Equal("<div>abc<b>d</b>ghi</div>", h.GetHtml());
    }

    [Fact]
    public void EnterInAPlaintextOnlyHostBreaksTheLineInsideABlock()
    {
        MutableDocument md = MutableDocument.Parse("<!DOCTYPE html><body><div id=h contenteditable=plaintext-only><p>AB</p></div>");
        var p = InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 800, ViewportHeight = 600 });
        MutableNode h = md.GetElementById("h");
        p.Focus(h, FocusReason.Script);
        Assert.True(p.SetBaseAndExtent(h.FirstChild.FirstChild, 1, h.FirstChild.FirstChild, 1));
        p.HandleKey(Ix.Key("Enter"));
        Assert.Equal("<p>A\nB</p>", h.GetHtml());
    }

    [Fact]
    public void EnterInAPlaintextOnlyHostOfADesignedDocumentSplitsTheParagraph()
    {
        MutableDocument md = MutableDocument.Parse("<!DOCTYPE html><body><div id=h contenteditable=plaintext-only><p>AB</p></div>");
        var p = InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 800, ViewportHeight = 600 });
        p.DesignMode = true;
        MutableNode h = md.GetElementById("h");
        p.Focus(h.Parent, FocusReason.Script);
        Assert.True(p.SetBaseAndExtent(h.FirstChild.FirstChild, 1, h.FirstChild.FirstChild, 1));
        p.HandleKey(Ix.Key("Enter"));
        Assert.Equal("<p>A</p><p>B</p>", h.GetHtml());
    }

    [Fact]
    public void ALineFeedInsertedByCommandCarriesTheTypingStyle()
    {
        (InteractivePage p, MutableNode h) = Make("abc|");
        p.ExecCommand("italic");
        p.ExecCommand("insertText", "\n");
        p.ExecCommand("insertText", "def");
        Assert.Equal("abc<div><i>def</i></div>", h.GetHtml());
    }

    [Fact]
    public void TextTypedBesideCollapsedSpaceDropsIt()
    {
        (InteractivePage p, MutableNode h) = Make("<div> foo   |   </div>");
        p.ExecCommand("insertText", " ");
        Assert.Equal("<div> foo&nbsp;</div>", h.GetHtml());
    }
}

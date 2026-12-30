using OneRender.Image;
using OneRender.Interaction;
using OneRender.TestSupport;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

// What the editing tests of WPT ask of editing hosts: keys, commands and undo over unusual content.
public class EditingWptCommandTests
{
    private static (InteractivePage Page, MutableNode Host) Make(string inner, string css = "")
    {
        MutableDocument md = MutableDocument.Parse("<!DOCTYPE html><style>" + css + "</style><body><div id=h contenteditable>" + inner + "</div>");
        var p = InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 800, ViewportHeight = 600, Scrollbars = OneRender.Layout.ScrollbarMode.Hidden });
        MutableNode host = md.GetElementById("h");
        p.Focus(host, FocusReason.Script);
        return (p, host);
    }

    private static void Press(InteractivePage p, string key)
    {
        p.HandleKey(Ix.Key(key));
        p.HandleKey(Ix.Key(key, down: false));
    }

    private static void Caret(InteractivePage p, MutableNode node, int offset) => Assert.True(p.SetBaseAndExtent(node, offset, node, offset));

    [Theory]
    [InlineData("<div><br></div>", "<div>XY</div>")]
    [InlineData("<div><span>abc</span><br></div>", "<div><span>abcXY</span><br></div>")]
    [InlineData("<div>abc<embed>def</div>", "<div>abcXY<embed>def</div>")]
    public void TextTypedWithTheCaretInAVoidElementGoesBeforeIt(string markup, string expected)
    {
        (InteractivePage p, MutableNode h) = Make(markup);
        MutableNode v = h.FirstChild.FirstChild;
        while (v.Kind != NodeKind.Element || v.LocalName is not ("br" or "embed"))
        {
            v = v.NextSibling;
        }

        Caret(p, v, 0);
        Assert.True(p.ExecCommand("insertText", "XY"));
        Assert.Equal(expected, h.GetHtml());
    }

    [Theory]
    [InlineData("<div contenteditable=false>x</div>B<div contenteditable=false>x</div>", 1, "<div contenteditable=\"false\">x</div><br><div contenteditable=\"false\">x</div>")]
    [InlineData("<p>abc</p>d<p>efg</p>", 1, "<p>abc</p><br><p>efg</p>")]
    public void ALineADeletionEmptiesBetweenBlocksKeepsABreak(string markup, int child, string expected)
    {
        (InteractivePage p, MutableNode h) = Make(markup);
        Caret(p, h.FirstChild.NextSibling, child);
        p.ExecCommand("delete");
        Assert.Equal(expected, h.GetHtml());
    }

    [Fact]
    public void DeletingAPreservedLineFeedLeavesNoBreakInItsPlace()
    {
        (InteractivePage p, MutableNode h) = Make("<pre>\n\n<div>def</div></pre>");
        Caret(p, h.FirstChild.FirstChild, 0);
        p.ExecCommand("forwardDelete");
        Assert.Equal("<pre><div>def</div></pre>", h.GetHtml());
    }

    [Fact]
    public void BackspaceRemovesAnEmptyHeadingThatStartsTheHost()
    {
        (InteractivePage p, MutableNode h) = Make("<h1><br></h1>");
        Caret(p, h.FirstChild, 0);
        Press(p, "Backspace");
        Assert.Equal("<br>", h.GetHtml());
    }

    [Theory]
    [InlineData("Backspace")]
    [InlineData("Delete")]
    public void DeletingInTheOnlyEmptyNestedItemTakesTheNestedListAway(string key)
    {
        (InteractivePage p, MutableNode h) = Make("<li><ul><li></li></ul></li>");
        MutableNode outer = h.FirstChild;
        Caret(p, outer.FirstChild.FirstChild, 0);
        Press(p, key);
        Assert.Equal("<li><br></li>", h.GetHtml());
    }

    [Fact]
    public void EnterKeepsNoBreakSpacesAsTheyAre()
    {
        (InteractivePage p, MutableNode h) = Make("<div>a&nbsp;&nbsp;&nbsp;&nbsp;b</div>");
        Caret(p, h.FirstChild.FirstChild, 3);
        p.ExecCommand("insertParagraph");
        Assert.Equal("<div>a&nbsp;&nbsp;</div><div>&nbsp;&nbsp;b</div>", h.GetHtml());
    }

    [Fact]
    public void TheLineEnterStartsKeepsTheTypingStyle()
    {
        (InteractivePage p, MutableNode h) = Make("<div><font face=monospace>abc</font></div>");
        Caret(p, h.FirstChild.FirstChild.FirstChild, 3);
        p.ExecCommand("insertParagraph");
        p.ExecCommand("insertText", "d");
        Assert.Equal("<div><font face=\"monospace\">abc</font></div><div><font face=\"monospace\">d</font></div>", h.GetHtml());
    }

    [Fact]
    public void RemoveFormatClearsTheStyleOfANestedEditableElement()
    {
        (InteractivePage p, MutableNode h) = Make("a<span contenteditable style=color:red>b</span>");
        p.SetBaseAndExtent(h.LastChild, 0, h.LastChild, 1);
        p.ExecCommand("removeFormat");
        Assert.Equal("a<span contenteditable=\"\" style=\"\">b</span>", h.GetHtml());
    }

    [Fact]
    public void UndoAndRedoActOnTheNodesAnEditChangedWhereTheyAreNow()
    {
        (InteractivePage p, MutableNode h) = Make("<div>abcdef</div>");
        Caret(p, h.FirstChild.FirstChild, 3);
        p.ExecCommand("insertParagraph");
        h.InsertBefore(h.LastChild, h.FirstChild);
        p.ExecCommand("undo");
        Assert.Equal("<div>abcdef</div>", h.GetHtml());

        (p, h) = Make("<p>abcdef</p>");
        Caret(p, h.FirstChild.FirstChild, 0);
        p.ExecCommand("insertParagraph");
        string split = h.GetHtml();
        p.ExecCommand("undo");
        p.ExecCommand("redo");
        Assert.Equal(split, h.GetHtml());

        (p, h) = Make("abc");
        Caret(p, h.FirstChild, 3);
        p.ExecCommand("insertText", "d");
        p.ExecCommand("undo");
        h.InsertBefore(p.MutableDocument!.CreateElement("i"), h.FirstChild);
        p.ExecCommand("redo");
        Assert.Equal("<i></i>abcd", h.GetHtml());
    }

    [Fact]
    public void EndAndHomeOnALineOfObjectsReachItsEnds()
    {
        (InteractivePage p, MutableNode h) = Make("<wbr><span contenteditable=false>1</span><wbr><span contenteditable=false>2</span>", "span{display:inline-flex}");
        Caret(p, h, 0);
        Press(p, "End");
        Assert.Equal(4, p.DocumentSelection.FocusOffset);
        Press(p, "Home");
        Assert.Equal(0, p.DocumentSelection.FocusOffset);
    }

    [Fact]
    public void ArrowLeftFromALineStartStopsBeforeTheBreakOfAnEmptyLine()
    {
        (InteractivePage p, MutableNode h) = Make("\n <div>line 1</div>\n <br>\n <div id=c>line 2</div>\n ");
        Caret(p, p.MutableDocument!.GetElementById("c"), 0);
        Press(p, "ArrowLeft");
        Assert.Equal(("div", 3), (p.DocumentSelection.FocusNode.LocalName, p.DocumentSelection.FocusOffset));
    }

    [Fact]
    public void APressInAnEmptyElementPutsTheCaretIntoIt()
    {
        (InteractivePage p, MutableNode h) = Make("<p><strong id=s></strong></p>", "body{margin:0}p{margin:0}#s{display:inline-block;padding:16px}");
        p.HandlePointer(Ix.Down(16, 16));
        p.HandlePointer(Ix.Up(16, 16));
        p.ExecCommand("insertText", "a");
        Assert.Equal("a", p.MutableDocument!.GetElementById("s").TextContent);
    }

    [Fact]
    public void MovingByALineAroundATextareaEnds()
    {
        MutableDocument md = MutableDocument.Parse("<!doctype html><body><time style=\"user-select:none\">\n<h5>\n<pre contenteditable></pre>\n<textarea></textarea>\n</h5>\n<h6></h6>\n<textarea></textarea>\n");
        var p = InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 800, ViewportHeight = 600 });
        MutableNode time = md.DocumentElement.LastChild.FirstChild;
        p.SetBaseAndExtent(time, 2, time, 3);
        p.ModifySelection(SelectionAlteration.Move, SelectionModifyDirection.Left, SelectionGranularity.Line);
        p.CollapseSelectionToStart();
    }
}

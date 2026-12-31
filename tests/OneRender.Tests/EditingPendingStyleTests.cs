using OneRender.Image;
using OneRender.Interaction;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>A style asked for at a caret holds over the break that is made there next.</summary>
public class EditingPendingStyleTests
{
    [Theory]
    [InlineData("insertLineBreak", "display:block", "abc<br><i>def</i>")]
    [InlineData("insertParagraph", "display:block", "abc<div><i>def</i></div>")]
    [InlineData("insertParagraph", "display:inline", "abc<br><i>def</i>")]
    [InlineData("insertParagraph", "display:inline;white-space:pre", "abc\n<i>def</i>")]
    [InlineData("insertLineBreak", "display:block;white-space:pre-wrap", "abc\n<i>def</i>")]
    public void ItalicAskedForBeforeABreakAppliesToWhatIsTypedAfterIt(string command, string style, string expected)
    {
        using InteractivePage p = InteractivePage.Create(
            MutableDocument.Parse("<!DOCTYPE html><div id=h contenteditable style=\"" + style + "\">abc</div>"),
            new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300 });
        MutableNode host = p.MutableDocument!.GetElementById("h");
        p.Focus(host, FocusReason.Script);
        Assert.True(p.SetBaseAndExtent(host.FirstChild, 3, host.FirstChild, 3));

        p.ExecCommand("italic");
        p.ExecCommand(command);
        p.ExecCommand("insertText", "def");

        Assert.StartsWith(expected, host.GetHtml());
    }
}

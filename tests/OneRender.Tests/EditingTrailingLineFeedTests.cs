using OneRender.Image;
using OneRender.Interaction;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>A preserved line feed left at the end of a block is followed by a br, or its line would not show.</summary>
public class EditingTrailingLineFeedTests
{
    [Theory]
    [InlineData("<pre id=h contenteditable=plaintext-only>a\nb\nc</pre>", 5, "Backspace", "a\nb\n<br>")]
    [InlineData("<pre id=h contenteditable>a\nb\nc</pre>", 5, "Backspace", "a\nb\n<br>")]
    [InlineData("<pre id=h contenteditable>a\nb</pre>", 2, "Delete", "a\n<br>")]
    [InlineData("<pre id=h contenteditable>a\nbc\nd</pre>", 4, "Backspace", "a\nb\nd")]
    [InlineData("<pre id=h contenteditable>a\nb<i>c</i></pre>", 3, "Backspace", "a\n<i>c</i>")]
    public void DeletingTheLastLineKeepsTheOneBeforeOpen(string html, int caret, string key, string expected)
    {
        using InteractivePage p = InteractivePage.Create(
            MutableDocument.Parse("<!DOCTYPE html>" + html), new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300 });
        MutableNode host = p.MutableDocument!.GetElementById("h");
        p.Focus(host, FocusReason.Script);
        Assert.True(p.SetBaseAndExtent(host.FirstChild, caret, host.FirstChild, caret));
        p.HandleKey(Ix.Key(key));

        Assert.Equal(expected, host.GetHtml());
    }
}

using OneRender.Image;
using OneRender.Interaction;
using OneRender.Layout;
using OneRender.TestSupport;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>An element with <c>contenteditable</c> inside a designed document takes focus, and its keys and commands are the document's.</summary>
public class DesignModeHostTests
{
    [Theory]
    [InlineData("true")]
    [InlineData("plaintext-only")]
    public void AFocusedEditingHostInADesignedDocumentTakesCommandsAndKeys(string state)
    {
        MutableDocument md = MutableDocument.Parse($"<!DOCTYPE html><div id=d contenteditable={state}>ABC</div>");
        InteractivePage p = InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300, Scrollbars = ScrollbarMode.Hidden });
        p.DesignMode = true;
        MutableNode d = md.Root.QuerySelector("#d");
        p.Focus(d);
        p.SetBaseAndExtent(d.FirstChild, 1, d.FirstChild, 2);
        Assert.True(p.ExecCommand("insertHTML", "<b>b</b>"));
        Assert.Equal("A<b>b</b>C", d.GetHtml());

        p.HandleKey(Ix.Key("x"));
        p.Flush();
        Assert.Equal("A<b>bx</b>C", d.GetHtml());
    }
}

using OneRender.Image;
using RecursiveAI.OneHtml.Mutation;
using OneRender.Interaction;
using Xunit;

namespace OneRender.Tests;

/// <summary>A list box option shows its text on one line, whatever elements script puts into it (HTML §4.10.10).</summary>
public class ListBoxOptionBreakTests
{
    [Fact]
    public void ABreakAddedToAnOptionBreaksNoLine()
    {
        var md = MutableDocument.Parse("<!DOCTYPE html><select multiple><option id=o></option></select>");
        InteractivePage p = InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300 });
        _ = p.Layout.GetBoundingClientRect(Ix.Id(p, "o"));
        MutableNode o = md.GetElementById("o");
        o.AppendChild(md.CreateTextNode("a"));
        o.AppendChild(md.CreateElement("br"));
        o.AppendChild(md.CreateTextNode("b"));
        var plain = Ix.Page("<select multiple><option id=o>ab</option></select>");
        Assert.Equal(plain.Layout.GetBoundingClientRect(Ix.Id(plain, "o")).Height, p.Layout.GetBoundingClientRect(Ix.Id(p, "o")).Height);
    }
}

using OneRender.Image;
using OneRender.Interaction;
using RecursiveAI.OneHtml.Events;
using Xunit;

namespace OneRender.Tests;

/// <summary>Copied markup is read on a page that has none of this one's variables, so it carries computed values.</summary>
public class ClipboardComputedStyleTests
{
    private sealed class Clip : IDataClipboard
    {
        public string? Html;

        public string? GetText() => null;

        public void SetText(string text)
        {
        }

        public void Read(DataTransfer data)
        {
        }

        public void Write(DataTransfer data) => Html = data.GetData("text/html");
    }

    [Fact]
    public void VariablesAreResolved()
    {
        using InteractivePage p = InteractivePage.Create(
            RecursiveAI.OneHtml.Mutation.MutableDocument.Parse("<!DOCTYPE html><style>:root{--c:blue;--p:12px}b{color:var(--c)}td{padding:var(--p)}</style>"
                + "<div id=copy><b>a</b><table><tr><td>b</td></tr></table></div>"),
            new HtmlPageOptions(FontProviders.CreateDefault()));
        var clip = new Clip();
        p.Clipboard = clip;
        p.SelectAllChildren(p.MutableDocument!.GetElementById("copy"));
        p.HandleKey(Ix.Key("c", m: KeyModifiers.Control));

        Assert.Contains("color: rgb(0, 0, 255);", clip.Html);
        Assert.Contains("padding: 12px;", clip.Html);
        Assert.DoesNotContain("var(", clip.Html);
    }
}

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

    [Fact]
    public void APasteIntoTheTextItCameFromAddsNoSpan()
    {
        using InteractivePage p = InteractivePage.Create(
            RecursiveAI.OneHtml.Mutation.MutableDocument.Parse("<!DOCTYPE html><span id=h contenteditable style='font-size:2em;font-weight:bold'>ABC DEF GHI</span>"),
            new HtmlPageOptions(FontProviders.CreateDefault()));
        var clip = new Echo();
        p.Clipboard = clip;
        var host = p.MutableDocument!.GetElementById("h");
        p.Focus(host, FocusReason.Script);
        Assert.True(p.SetBaseAndExtent(host.FirstChild, 4, host.FirstChild, 8));
        p.HandleKey(Ix.Key("c", m: KeyModifiers.Control));
        Assert.True(p.SetBaseAndExtent(host.FirstChild, 11, host.FirstChild, 11));
        p.HandleKey(Ix.Key("v", m: KeyModifiers.Control));

        Assert.Equal("ABC DEF GHIDEF&nbsp;", host.GetHtml());
    }

    private sealed class Echo : IDataClipboard
    {
        private string? _text, _html;

        public string? GetText() => _text;

        public void SetText(string text) => (_text, _html) = (text, null);

        public void Read(DataTransfer data)
        {
            if (_html is not null)
            {
                data.SetData("text/html", _html);
            }
        }

        public void Write(DataTransfer data) => (_text, _html) = (data.GetData("text/plain"), data.GetData("text/html"));
    }
}

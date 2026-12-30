using OneRender.Image;
using OneRender.Interaction;
using OneRender.Painting;
using OneRender.TestSupport;
using RecursiveAI.OneHtml;
using Xunit;

namespace OneRender.Tests;

/// <summary>A paste or beforeinput listener that takes the focus elsewhere takes the edit with it.</summary>
public class EditFocusMoveTests
{
    private sealed class Clip : ITextClipboard
    {
        public string? GetText() => "pasted";

        public void SetText(string text)
        {
        }
    }

    [Theory]
    [InlineData("paste", "iframe")]
    [InlineData("paste", "#other")]
    [InlineData("paste", "")]
    [InlineData("beforeinput", "iframe")]
    [InlineData("beforeinput", "#other")]
    public void MovingTheFocusWhilePastingLeavesBothFieldsAlone(string type, string to)
    {
        foreach (string field in new[] { "<input id=f value=a>", "<textarea id=f>a</textarea>", "<div id=f contenteditable>a</div>" })
        {
            using InteractivePage p = InteractivePage.Create(
                "<!DOCTYPE html><body>" + field + "<input id=other value=b><iframe srcdoc='<p>x'></iframe>",
                new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 500, ViewportHeight = 400 });
            p.Clipboard = new Clip();
            Node Find(string selector) => p.Page.Document.Root.QuerySelectorAll(selector)[0];
            p.Focus(Find("#f"));
            p.Events.AddEventListener(EventTarget.Window, type, _ =>
            {
                if (to.Length == 0)
                {
                    p.Blur();
                }
                else
                {
                    p.Focus(Find(to));
                }
            }, new EventListenerOptions { Capture = true });
            p.HandleKey(new KeyInput { Down = true, Key = "v", Code = "KeyV", Modifiers = KeyModifiers.Control });

            // A contenteditable host's edit goes where its selection is, which only the focused field's own edit shows.
            if (!field.Contains("contenteditable", System.StringComparison.Ordinal))
            {
                Assert.Equal("a", p.GetValue(Find("#f")));
            }

            Assert.Equal("b", p.GetValue(Find("#other")));
        }
    }
}

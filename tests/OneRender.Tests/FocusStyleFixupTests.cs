using OneRender.Image;
using OneRender.Interaction;
using OneRender.Layout;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>Focus fixup for a style of <c>:focus</c> itself.</summary>
public class FocusStyleFixupTests
{
    private static HtmlPageOptions Options() =>
        new(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300, Scrollbars = ScrollbarMode.Hidden };

    [Fact]
    public void AnElementThatFocusStopsFromRenderingLosesFocusAfterOneFrame()
    {
        MutableDocument document = MutableDocument.Parse("<!DOCTYPE html><style>#a:focus{display:none}</style><body><div id=a tabindex=0>x</div>");
        InteractivePage page = InteractivePage.Create(document, Options());
        Node a = page.Page.Document.GetElementById("a");
        int blurred = 0;
        string? seen = null;
        page.Events.AddEventListener(EventTarget.Of(a), "blur", _ =>
        {
            blurred++;
            // Without the focus the element is rendered again, and a listener reads that.
            seen = page.GetResolvedValue(page.Page.Document.GetElementById("a"), "display");
        });

        page.Focus(a);
        Assert.False(page.FocusedElement.IsNull);
        Assert.True(page.IsAnimating);

        // An edit before that frame (a parser adding content) is not that frame.
        document.Root.LastChild.LastChild.AppendChild(document.CreateElement("p"));
        document.Commit();
        Assert.Equal("none", page.GetResolvedValue(page.Page.Document.GetElementById("a"), "display"));
        Assert.Equal(0, blurred);

        // The first frame shows the element hidden and still focused.
        page.Advance(16);
        Assert.False(page.FocusedElement.IsNull);
        Assert.Equal("none", page.GetResolvedValue(page.Page.Document.GetElementById("a"), "display"));
        Assert.True(page.IsAnimating);

        page.Advance(32);
        Assert.True(page.FocusedElement.IsNull);
        Assert.Equal(1, blurred);
        Assert.Equal("block", seen);
        Assert.False(page.IsAnimating);
    }
}

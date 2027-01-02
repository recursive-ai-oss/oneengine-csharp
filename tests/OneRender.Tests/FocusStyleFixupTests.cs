using OneRender.Image;
using OneRender.Interaction;
using OneRender.Layout;
using RecursiveAI.OneHtml;
using Xunit;

namespace OneRender.Tests;

/// <summary>Focus fixup for a style of <c>:focus</c> itself.</summary>
public class FocusStyleFixupTests
{
    private static HtmlPageOptions Options() =>
        new(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300, Scrollbars = ScrollbarMode.Hidden };

    [Fact]
    public void AnElementThatFocusStopsFromRenderingLosesFocusAtTheNextFrame()
    {
        InteractivePage page = InteractivePage.Create("<!DOCTYPE html><style>#a:focus{display:none}</style><div id=a tabindex=0>x</div>", Options());
        Node a = page.Page.Document.GetElementById("a");
        int blurred = 0;
        page.Events.AddEventListener(EventTarget.Of(a), "blur", _ => blurred++);

        page.Focus(a);
        Assert.Equal(a, page.FocusedElement);
        Assert.True(page.IsAnimating);

        page.Advance(16);
        Assert.True(page.FocusedElement.IsNull);
        Assert.Equal(1, blurred);
        Assert.False(page.IsAnimating);
    }
}

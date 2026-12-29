using OneRender.Image;
using OneRender.Interaction;
using RecursiveAI.OneHtml;
using Xunit;

namespace OneRender.Tests;

// HTML section 6.6.4: when a focused element shows its ring.
public class FocusRingHeuristicTests
{
    private static InteractivePage Page(string body) => InteractivePage.Create(
        "<style>div:focus-visible, input:focus-visible { color: rgb(1, 2, 3) } body { margin: 0 } div, input { display: block; width: 100px; height: 20px; margin: 0 }</style><body>" + body,
        new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300 });

    private static Node Id(InteractivePage page, string id) => page.Page.Document.GetElementById(id);

    private static bool Ring(InteractivePage page) => page.GetResolvedValue(Id(page, "t"), "color") == "rgb(1, 2, 3)";

    private static void Press(InteractivePage page, int row)
    {
        double y = (row * 20) + 10;
        page.HandlePointer(new PointerInput { Action = PointerAction.Down, X = 10, Y = y, Time = 1, Button = 0, Buttons = MouseButtons.Primary, ClickCount = 1 });
        page.HandlePointer(new PointerInput { Action = PointerAction.Up, X = 10, Y = y, Time = 2, Button = 0, ClickCount = 1 });
    }

    [Fact]
    public void ScriptFocusAfterAClickOnNothingShowsTheRing()
    {
        InteractivePage page = Page("<div></div><div id=t tabindex=0></div>");
        Press(page, 0);
        page.Focus(Id(page, "t"));
        Assert.True(Ring(page));
    }

    [Fact]
    public void ScriptFocusTakingOverFromAClickedInputShowsNone()
    {
        InteractivePage page = Page("<input id=i><div id=t tabindex=0></div>");
        Press(page, 0);
        page.Focus(Id(page, "t"));
        Assert.False(Ring(page));
    }

    [Fact]
    public void AKeyOnAClickedElementShowsItsRing()
    {
        InteractivePage page = Page("<div id=t tabindex=0></div>");
        Press(page, 0);
        Assert.False(Ring(page));

        page.HandleKey(new KeyInput { Key = "Enter", Down = true, Time = 3 });
        Assert.True(Ring(page));
    }
}

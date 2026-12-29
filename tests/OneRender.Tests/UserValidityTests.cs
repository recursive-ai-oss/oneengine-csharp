using OneRender.Image;
using OneRender.Interaction;
using RecursiveAI.OneHtml;
using Xunit;

namespace OneRender.Tests;

// HTML section 4.13 "user validity": :user-valid and :user-invalid match once the user commits a change or submits, until a reset.
public class UserValidityTests
{
    private static InteractivePage Page() => InteractivePage.Create(
        "<style>input:user-invalid { width: 321px } input:user-valid { width: 123px } #c { position: absolute; left: 0; top: 0; margin: 0 }</style><form id=f><input id=e type=email><input id=r required>"
        + "<input id=c type=checkbox><button id=s>send</button><input id=x type=reset></form>",
        new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300 });

    // The checkbox is placed at the top left corner of the page.
    private static void Press(InteractivePage page)
    {
        page.HandlePointer(new PointerInput { Action = PointerAction.Down, X = 6, Y = 6, Time = 1, Button = 0, Buttons = MouseButtons.Primary, ClickCount = 1 });
        page.HandlePointer(new PointerInput { Action = PointerAction.Up, X = 6, Y = 6, Time = 2, Button = 0, ClickCount = 1 });
    }

    private static Node Id(InteractivePage page, string id) => page.Page.Document.GetElementById(id);

    [Fact]
    public void ACommittedEditSetsUserValidity()
    {
        InteractivePage page = Page();
        page.Focus(Id(page, "e"));
        page.InsertText("nobody");
        Assert.False(page.IsUserInvalid(Id(page, "e")));

        page.Blur();
        Assert.True(page.IsUserInvalid(Id(page, "e")));
        Assert.False(page.IsUserValid(Id(page, "e")));
    }

    [Fact]
    public void SubmittingAndResettingSetAndClearIt()
    {
        InteractivePage page = Page();
        page.Click(Id(page, "s"), 0);
        Assert.True(page.IsUserInvalid(Id(page, "r")));
        Assert.True(page.IsUserValid(Id(page, "c")));

        page.Click(Id(page, "x"), 1);
        Assert.False(page.IsUserInvalid(Id(page, "r")));
        Assert.False(page.IsUserValid(Id(page, "c")));
    }

    [Fact]
    public void AClickedCheckboxIsTheUsers()
    {
        InteractivePage page = Page();
        Assert.False(page.IsUserValid(Id(page, "c")));
        Press(page);
        Assert.True(page.IsChecked(Id(page, "c")));
        Assert.True(page.IsUserValid(Id(page, "c")));
    }
}

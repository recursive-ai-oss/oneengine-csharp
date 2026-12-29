using OneRender.Image;
using OneRender.Interaction;
using OneRender.Layout;
using OneRender.TestSupport;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>
/// A listener of a key that asks for layout while it has moved the content under a resting pointer (a text area measured to size itself):
/// the boundary events and <c>:hover</c> follow where the content is when the key has been handled, never inside the question.
/// </summary>
public class KeyHoverTests
{
    private const string Html =
        "<!DOCTYPE html><html><head><style>html,body{margin:0}textarea{display:block;width:100px;height:60px;border:0;padding:0}"
        + "div{width:100px;height:60px}</style></head><body><textarea></textarea><div></div></body></html>";

    [Theory]
    [InlineData(true, 0)]
    [InlineData(false, 1)]
    public void APointerIsLookedAtWhenTheKeyHasBeenHandled(bool restores, int expected)
    {
        var doc = MutableDocument.Parse(Html);
        InteractivePage page = InteractivePage.Create(doc, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 300, ViewportHeight = 200 });
        MutableNode area = doc.DocumentElement.LastChild.FirstChild;
        page.HandlePointer(new PointerInput { Action = PointerAction.Move, X = 50, Y = 40, Time = 1, PointerId = 1 });
        page.HandlePointer(new PointerInput { Action = PointerAction.Down, X = 50, Y = 40, Time = 2, PointerId = 1, Buttons = MouseButtons.Primary });
        page.HandlePointer(new PointerInput { Action = PointerAction.Up, X = 50, Y = 40, Time = 3, PointerId = 1 });

        int overs = 0, during = -1;
        page.Events.AddEventListener(EventTarget.Of(page.NodeOf(doc.DocumentElement)), "pointerover", _ => overs++);
        page.Events.AddEventListener(EventTarget.Of(page.NodeOf(area)), "input", _ =>
        {
            area.SetAttribute("style", "height:10px");
            Assert.Equal(10, page.GetBoundingClientRect(area).Height);
            if (restores)
            {
                area.SetAttribute("style", "height:60px");
                Assert.Equal(60, page.GetBoundingClientRect(area).Height);
            }

            during = overs;
        });

        page.HandleKey(new KeyInput { Down = true, Key = "a", Code = "KeyA", Time = 4 });

        Assert.Equal(0, during);
        Assert.Equal(expected, overs);
    }
}

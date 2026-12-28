using OneRender.Image;
using OneRender.Fonts;
using OneRender.Interaction;
using OneRender.TestSupport;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>A touch whose target a listener takes out of the document.</summary>
public class RemovedTouchTargetTests
{
    [Theory]
    [InlineData("pointerover")]
    [InlineData("pointerenter")]
    [InlineData("pointerdown")]
    [InlineData("touchstart")]
    [InlineData("pointermove")]
    [InlineData("touchmove")]
    [InlineData("gotpointercapture")]
    [InlineData("pointerup")]
    [InlineData("touchend")]
    [InlineData("lostpointercapture")]
    [InlineData("pointerout")]
    [InlineData("pointerleave")]
    [InlineData("mousedown")]
    public void TheContactGoesOn(string removedOn)
    {
        MutableDocument md = MutableDocument.Parse("<!DOCTYPE html><body style=margin:0><div id=outer><div id=t style='width:100px;height:100px;touch-action:none'></div></div>");
        InteractivePage p = InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()));
        MutableNode t = md.DocumentElement.GetElementById("t");
        foreach (string type in new[] { "touchstart", "touchmove", "touchend", removedOn })
        {
            p.Events.AddEventListener(p.DocumentTarget, type, e =>
            {
                if (e.Type == removedOn && !t.Parent.IsNull)
                {
                    t.Remove();
                }
            }, new EventListenerOptions { Capture = true });
        }

        foreach (PointerAction action in new[] { PointerAction.Down, PointerAction.Move, PointerAction.Up, PointerAction.Down, PointerAction.Up })
        {
            p.HandlePointer(new PointerInput { Action = action, X = action == PointerAction.Move ? 12 : 10, Y = 10, Button = 0, Buttons = action == PointerAction.Up ? MouseButtons.None : MouseButtons.Primary, PointerType = "touch", PointerId = 2 });
        }
    }
}

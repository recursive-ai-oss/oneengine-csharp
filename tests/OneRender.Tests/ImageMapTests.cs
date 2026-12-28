using OneRender.Interaction;
using OneRender.TestSupport;
using Xunit;

namespace OneRender.Tests;

/// <summary>Image maps as pointer targets and focusable areas, and a button pressed while another is down.</summary>
public class ImageMapTests
{
    private const string Page = "<body style=margin:0><img usemap=#m width=200 height=100 style='display:block;border:10px solid'>" +
        "<map name=m><area id=r shape=rect coords=0,0,50,50 href=#a><area id=c shape=circle coords=100,50,20><area id=p shape=poly coords=150,0,200,0,200,50></map><p id=out>x</p>";

    [Theory]
    [InlineData(35, 35, "r")]
    [InlineData(110, 60, "c")]
    [InlineData(200, 20, "p")]
    public void AnAreaIsHit(double x, double y, string id)
    {
        InteractivePage p = Ix.Page(Page, 400, 300, "");
        Assert.Equal(id, Ix.IdOf(p.ElementFromPoint(x, y)));
    }

    [Fact]
    public void AnAreaWithALinkTakesFocus()
    {
        InteractivePage p = Ix.Page(Page, 400, 300, "");
        p.Focus(Ix.Id(p, "r"));
        Assert.Equal("r", Ix.IdOf(p.FocusedElement));
    }

    [Fact]
    public void ASecondButtonIsAPointerMove()
    {
        InteractivePage p = Ix.Page("<body style=margin:0><div id=d style='width:100px;height:100px'></div>", 400, 300, "");
        var log = new List<string>();
        foreach (string type in new[] { "pointerdown", "pointermove", "pointerup", "mousedown", "mouseup" })
        {
            p.Events.AddEventListener(p.DocumentTarget, type, e => log.Add(e.Type));
        }

        void Send(PointerAction action, int button, MouseButtons buttons) => p.HandlePointer(new PointerInput { Action = action, X = 10, Y = 10, Button = button, Buttons = buttons });
        Send(PointerAction.Down, 0, MouseButtons.Primary);
        Send(PointerAction.Down, 2, MouseButtons.Primary | MouseButtons.Secondary);
        Send(PointerAction.Up, 2, MouseButtons.Primary);
        Send(PointerAction.Up, 0, MouseButtons.None);

        Assert.Equal(["pointerdown", "mousedown", "pointermove", "mousedown", "pointermove", "mouseup", "pointerup", "mouseup"], log);
    }
}

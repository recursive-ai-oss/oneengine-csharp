using System.Linq;
using OneRender.Interaction;
using RecursiveAI.OneHtml.Events;
using Xunit;

namespace OneRender.Tests;

public class FocusAsksTests
{
    [Fact]
    public void AnObjectShowingADocumentAndAnEditableDialogAreTabStops()
    {
        InteractivePage p = Ix.Page("<input id=a><object id=o data='data:text/html,' width=16 height=16></object><object id=i data='data:image/png,x' width=16 height=16></object><dialog id=d open contenteditable>x</dialog>");
        Assert.Equal(["a", "o", "d"], p.GetTabOrder().Select(Ix.IdOf).ToList());
    }

    [Fact]
    public void AScriptFocusOfATallTextAreaScrollsToItsSelection()
    {
        string lines = string.Concat(Enumerable.Repeat("line\n", 30));
        InteractivePage p = Ix.Page("<div id=s style='overflow:auto;height:100px'><textarea id=t style='overflow:hidden;height:600px'>" + lines + "</textarea></div>");
        p.SetSelection(Ix.Id(p, "t"), lines.Length, lines.Length);
        p.Focus(Ix.Id(p, "t"));
        Assert.True(p.Layout.ScrollTop(Ix.Id(p, "s")) > 0);
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 0)]
    public void ACanceledSpaceKeydownDoesNotClick(bool cancel, int clicks)
    {
        InteractivePage p = Ix.Page("<button id=b>go</button>");
        int seen = 0;
        p.Events.AddEventListener(EventTarget.Of(Ix.Id(p, "b")), "click", _ => seen++);
        p.Events.AddEventListener(EventTarget.Of(Ix.Id(p, "b")), "keydown", e =>
        {
            if (cancel)
            {
                e.PreventDefault();
            }
        });
        p.Focus(Ix.Id(p, "b"));
        p.HandleKey(Ix.Key(" "));
        p.HandleKey(Ix.Key(" ", down: false));
        Assert.Equal(clicks, seen);
    }
}

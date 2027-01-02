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

    [Fact]
    public void ASlotWithoutABoxIsNoTabStopAndStillOwnsWhatIsSlotted()
    {
        InteractivePage p = Ix.Page("<div><template shadowrootmode=open><slot tabindex=0></slot><slot name=n tabindex=0 style='display:block'></slot></template>" +
            "<input id=a><input id=b slot=n></div><input id=c>");
        Assert.Equal(["a", "slot", "b", "c"], p.GetTabOrder().Select(Ix.IdOf).ToList());
    }

    [Fact]
    public void InsertHtmlInATextFieldInsertsItsTextWithinMaxlength()
    {
        InteractivePage p = Ix.Page("<input id=t maxlength=5>");
        p.Focus(Ix.Id(p, "t"));
        Assert.True(p.ExecCommand("insertHTML", "<b>ab</b>cd\U0001F468efg"));
        Assert.Equal("abcd", p.GetValue(Ix.Id(p, "t")));
    }

    [Theory]
    [InlineData("-")]
    [InlineData("+")]
    public void ASignIsNotTypedBeforeTheSignOfAnExponent(string sign)
    {
        InteractivePage p = Ix.Page("<input id=n type=number>");
        p.Focus(Ix.Id(p, "n"));
        foreach (string key in new[] { "1", "e", "+", "1", "ArrowLeft", "ArrowLeft", sign })
        {
            p.HandleKey(Ix.Key(key));
            p.HandleKey(Ix.Key(key, down: false));
        }

        Assert.Equal("1e+1", p.GetValue(Ix.Id(p, "n")));
    }
}

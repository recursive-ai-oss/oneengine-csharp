using OneRender.Interaction;
using Xunit;

namespace OneRender.Tests;

/// <summary>Typing into a field that was scrolled out of sight brings the caret back inside the viewport's scroll-padding (CSS Scroll Snap 1 §3.2).</summary>
public class TypingScrollIntoViewTests
{
    [Theory]
    [InlineData("input")]
    [InlineData("textarea")]
    public void TheCaretComesBackBelowTheRootsScrollPadding(string tag)
    {
        InteractivePage p = Ix.Page("<div style='height:900px'></div><" + tag + " id=f></" + tag + "><div style='height:900px'></div>", 400, 300,
            "body{margin:0}:root{scroll-padding-top:100px}");
        var f = Ix.Id(p, "f");
        p.Focus(f);
        p.ScrollViewport(new ScrollToOptions { Top = 1500 });
        p.InsertText("a");
        Assert.InRange(p.Layout.GetBoundingClientRect(f).Y, 80, 120);
    }
}

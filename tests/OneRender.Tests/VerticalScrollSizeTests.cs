using OneRender.Image;
using OneRender.Interaction;
using Xunit;

namespace OneRender.Tests;

/// <summary>A right-to-left block flow scrolls toward the left, so what overflows there is in the scroll width (CSSOM View section 6).</summary>
public class VerticalScrollSizeTests
{
    [Theory]
    [InlineData("vertical-rl")]
    [InlineData("sideways-rl")]
    [InlineData("vertical-lr")]
    public void TheScrollWidthOfAVerticalScrollerHoldsItsContent(string writingMode)
    {
        var options = new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 800, ViewportHeight = 600 };
        InteractivePage p = InteractivePage.Create("<!DOCTYPE html><div id=s style='writing-mode:" + writingMode + ";overflow:hidden;width:50px;height:50px'><div style='width:200px;height:10px'></div></div>", options);
        Assert.Equal(200, p.Layout.ScrollWidth(p.Page.Document.GetElementById("s")));
    }

    // CSS Overflow 4 section 3 and CSS Writing Modes 4 section 7: the vertical scrollbar of a vertical-rl box stands at its block start, so its
    // content starts beside the bar, whether or not the box is a flow root.
    [Theory]
    [InlineData("<div style='writing-mode:vertical-rl;width:100px'><div id=s style='overflow:scroll;width:100px;height:100px'><div id=c style='width:30px;height:50px'></div></div></div>")]
    [InlineData("<div id=s style='writing-mode:vertical-rl;overflow:scroll;width:100px;height:100px'><div id=c style='width:30px;height:50px'></div></div>")]
    public void TheContentOfAVerticalRlScrollerStartsBesideItsScrollbar(string html)
    {
        var options = new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 800, ViewportHeight = 600 };
        InteractivePage p = InteractivePage.Create("<!DOCTYPE html><style>body{margin:0}</style>" + html, options);
        var scroller = p.Page.Document.GetElementById("s");
        Assert.Equal(p.Layout.ClientWidth(scroller), p.Layout.GetBoundingClientRect(p.Page.Document.GetElementById("c")).Right);
    }

    // Flexbox 1 section 5.1: a reversed main axis starts at the far edge, in a vertical writing mode as in a horizontal one, and what overflows
    // past that start can be scrolled to.
    [Theory]
    [InlineData("vertical-rl", "row-reverse", true)]
    [InlineData("vertical-lr", "row-reverse", true)]
    [InlineData("vertical-rl", "column-reverse", false)]
    [InlineData("vertical-lr", "column-reverse", false)]
    public void AReversedVerticalFlexScrollerGetsTheScrollbarOfItsMainAxis(string writingMode, string direction, bool vertical)
    {
        var options = new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 800, ViewportHeight = 600 };
        string size = vertical ? "width:50px;height:200px" : "width:200px;height:50px";
        InteractivePage p = InteractivePage.Create($"<!DOCTYPE html><div id=s style='display:flex;writing-mode:{writingMode};flex-direction:{direction};overflow:auto;width:100px;height:100px'><div style='flex:none;{size}'></div></div>", options);
        var scroller = p.Page.Document.GetElementById("s");
        Assert.Equal((vertical, !vertical), (p.Layout.ClientWidth(scroller) < 100, p.Layout.ClientHeight(scroller) < 100));
    }
}

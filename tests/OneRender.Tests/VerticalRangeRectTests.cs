using System;
using OneRender.Image;
using OneRender.Interaction;
using OneRender.TestSupport;
using RecursiveAI.OneHtml;
using Xunit;

namespace OneRender.Tests;

/// <summary>
/// A character of upright vertical text has the rectangle its advance covers, although its glyph is drawn from a vertical origin further
/// down (CSSOM View section 9; CSS Writing Modes 4 section 5.1).
/// </summary>
public class VerticalRangeRectTests
{
    [Theory]
    [InlineData("vertical-rl")]
    [InlineData("vertical-lr")]
    public void CharactersFollowOneAnotherDownTheLine(string mode)
    {
        InteractivePage p = InteractivePage.Create(
            "<!DOCTYPE html><style>@font-face{font-family:h;src:url(data:font/ttf;base64," + Convert.ToBase64String(Text.TestFonts.Data("Ahem.ttf"))
            + ")}body{margin:0;font:20px h;writing-mode:" + mode + "}</style><div id=t>\u3042\u3042</div>",
            new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300 });
        Node text = p.Page.Document.GetElementById("t").FirstChild;
        var a = p.Layout.GetRangeBoundingClientRect(text, 0, text, 1);
        var b = p.Layout.GetRangeBoundingClientRect(text, 1, text, 2);
        Assert.Equal((0, 20), (a.Y, a.Height));
        Assert.Equal((20, 20), (b.Y, b.Height));
    }

    // A run whose advance is less than the vertical origin of its glyph, as a closing mark that text-spacing-trim narrowed, still starts where
    // its line does: here the run is one character narrowed by negative letter spacing.
    [Fact]
    public void ANarrowRunStillStartsAtItsPen()
    {
        InteractivePage p = InteractivePage.Create(
            "<!DOCTYPE html><style>@font-face{font-family:h;src:url(data:font/ttf;base64," + Convert.ToBase64String(Text.TestFonts.Data("Ahem.ttf"))
            + ")}body{margin:0;font:20px h;writing-mode:vertical-rl}span{letter-spacing:-10px}</style><span id=t>\u3042</span>",
            new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300 });
        Node text = p.Page.Document.GetElementById("t").FirstChild;
        var a = p.Layout.GetRangeBoundingClientRect(text, 0, text, 1);
        Assert.Equal((0, 10), (a.Y, a.Height));
    }
}

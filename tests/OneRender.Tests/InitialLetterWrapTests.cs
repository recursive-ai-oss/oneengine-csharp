using System;
using OneRender.Image;
using OneRender.Interaction;
using OneRender.TestSupport;
using RecursiveAI.OneHtml;
using Xunit;

namespace OneRender.Tests;

/// <summary>Lines wrap beside an initial letter's ink, down to its sink line or its descender if that is lower (CSS Inline 3 section 7).</summary>
public class InitialLetterWrapTests
{
    // In Ahem "X" fills the em from ascent to descent, "\u00C9" ends at the baseline.
    [Theory]
    [InlineData("X", true)]
    [InlineData("\u00C9", false)]
    public void ALetterWithoutADescenderLeavesTheLineBelowItsSinkAlone(string letter, bool indented)
    {
        InteractivePage p = InteractivePage.Create(
            "<!DOCTYPE html><style>@font-face{font-family:h;src:url(data:font/ttf;base64," + Convert.ToBase64String(Text.TestFonts.Data("Ahem.ttf"))
            + ")}body{margin:0;font:20px/24px h}div::first-letter{initial-letter:3}</style><div id=t>" + letter + "<br>b<br>c<br>d</div>",
            new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300 });
        Node text = p.Page.Document.GetElementById("t").LastChild;
        double x = p.Layout.GetRangeBoundingClientRect(text, 0, text, 1).X;
        Assert.Equal(indented, x > 0);
    }
}

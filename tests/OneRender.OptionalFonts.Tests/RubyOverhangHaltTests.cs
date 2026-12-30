using OneRender.Image;
using OneRender.Interaction;
using Xunit;

namespace OneRender.FontPackageTests;

/// <summary><c>ruby-overhang: spaces</c> (CSS Ruby 1 section 4.4) beside punctuation that the font already sets at half width.</summary>
public class RubyOverhangHaltTests
{
    public RubyOverhangHaltTests() => AllPackages.RegisterAll();

    // Where the mark after a ruby starts: a 20px base under a 60px annotation, between two marks.
    private static double MarkAfter(string features)
    {
        InteractivePage p = InteractivePage.Create(
            "<!DOCTYPE html><html lang=ja><style>body{margin:0;font:20px sans-serif;text-spacing-trim:space-all}ruby{ruby-overhang:spaces}span{font-feature-settings:"
            + features + "}</style><div><span>\uFF09</span><ruby>\u3042<rt>\u3042\u3042\u3042\u3042\u3042\u3042</rt></ruby><span id=t>\uFF08</span></div>",
            new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 600, ViewportHeight = 100 });
        return p.Layout.GetBoundingClientRect(p.Page.Document.GetElementById("t")).X;
    }

    [Fact]
    public void AMarkSetAtHalfWidthLeavesNothingToOverhang()
    {
        // Full-width marks give up their blank halves to the annotation: 10 + 40 + 10.
        Assert.Equal(60, MarkAfter("normal"), 0.5);
        // At half width there is no blank part: the mark (10) and the whole column (60).
        Assert.Equal(70, MarkAfter("'halt'"), 0.5);
    }
}

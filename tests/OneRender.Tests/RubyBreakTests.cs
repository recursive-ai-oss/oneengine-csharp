using OneRender.Image;
using OneRender.Interaction;
using OneRender.TestSupport;
using Xunit;

namespace OneRender.Tests;

/// <summary>CSS Ruby 1 section 3.4 and CSS Text 3 section 4.2: ruby takes part in line breaking and in tabulation.</summary>
public class RubyBreakTests
{
    private static InteractivePage Page(string body) => InteractivePage.Create(
        "<!DOCTYPE html><style>body{margin:0;font:20px/1 Ahem, monospace}div{line-height:2}</style><body>" + body,
        new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 800, ViewportHeight = 600 });

    private static string Box(InteractivePage p, string id, string property) => p.GetResolvedValue(Ix.Id(p, id), property)!;

    private static double Pixels(string value) => double.Parse(value.AsSpan(0, value.Length - 2), System.Globalization.CultureInfo.InvariantCulture);

    // A block holding `content` is as tall as one holding `like`, and as wide at its widest.
    private static void SameSize(string style, string content, string like)
    {
        InteractivePage p = Page($"<div id=a style='{style}'>{content}</div><div id=b style='{style}'>{like}</div>");
        Assert.Equal(Box(p, "b", "height"), Box(p, "a", "height"));
        Assert.Equal(Pixels(Box(p, "b", "width")), Pixels(Box(p, "a", "width")), 0.1);
    }

    [Fact]
    public void ABaseBreaksWithTheShareOfItsAnnotation() => SameSize(
        "width:75px;word-break:break-all",
        "zz<ruby>mmmmm<rt>mmmmmmmmmm</ruby>z",
        "zz<ruby>mmmm<rt>mmmmmmmm</ruby><br><ruby>m<rt>mm</ruby>z");

    [Fact]
    public void ABaseBreaksSoThatWhatFollowsItIsNotLeftAtTheStartOfALine() => SameSize(
        "width:75px;word-break:break-all",
        "zz<ruby>mmmm<rt>mmmmmmmm</ruby>.",
        "zz<ruby>mmm<rt>mmmmmm</ruby><br><ruby>m<rt>mm</ruby>.");

    [Fact]
    public void ABaseThatDoesNotWrapIsNotBroken()
    {
        InteractivePage p = Page("<div id=a style='width:60px;white-space:nowrap;word-break:break-all'><ruby>mmmmmmmmmm<rt>mmmm</ruby></div>");
        Assert.True(Pixels(Box(p, "a", "height")) < 60, "one line of 40 px plus at most what the annotation needs, not two lines");
    }

    [Fact]
    public void ATabInABaseReachesTheLinesTabStop() => SameSize(
        "white-space:pre;tab-size:100px;width:max-content",
        "X<ruby>&#9;Y<rt>z</ruby>",
        "X<ruby><span style='padding-left:88px'></span>Y<rt>z</ruby>");

    [Fact]
    public void ATabInANestedBaseReachesTheLinesTabStop() => SameSize(
        "white-space:pre;tab-size:100px;width:max-content",
        "A<ruby>B<ruby>&#9;X<rt>y</ruby><rt>z</ruby>",
        "A<ruby>B<ruby><span style='padding-left:76px'></span>X<rt>y</ruby><rt>z</ruby>");
}

/// <summary>CSS Ruby 1 section 3.6: an under annotation stays clear of an atomic inline in the base that reaches below its text.</summary>
public class RubyUnderAtomicTests
{
    [Fact]
    public void TheAnnotationGoesBelowTheBaseAndTheLineHoldsBoth()
    {
        InteractivePage p = Ix.Page("<!DOCTYPE html><style>body{margin:0}div div{display:inline-block;width:25px;height:75px;vertical-align:top"
            + "}</style><div id=m><ruby style='ruby-position:under'><div id=a></div><rt><div id=t style='height:25px'></div></rt></ruby><br>"
            + "<ruby style='ruby-position:under'><div id=b></div><rt><div style='height:25px'></div></rt></ruby></div>", 800, 600);
        Assert.Equal(75, p.Layout.GetBoundingClientRect(Ix.Id(p, "t")).Y, 1);
        Assert.Equal(100, p.Layout.GetBoundingClientRect(Ix.Id(p, "b")).Y, 1);
    }
}

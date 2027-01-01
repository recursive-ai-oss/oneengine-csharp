using OneRender.Interaction;
using OneRender.TestSupport;
using Xunit;

namespace OneRender.Tests;

/// <summary>Static positions after bidi reordering, sizes that reach a content width from a block size, and layouts that depend on a line.</summary>
public class StaticPositionAndDefiniteSizeTests
{
    private static (double X, double Y, double Width, double Height) Box(InteractivePage p, string id)
    {
        var r = p.Layout.GetBoundingClientRect(Ix.Id(p, id));
        return (r.X, r.Y, r.Width, r.Height);
    }

    // CSS Position 3 section 4.1: a block-level box goes under its line only when something is drawn before it after bidi reordering.
    [Theory]
    [InlineData("direction:rtl;unicode-bidi:isolate", 0)]
    [InlineData("direction:ltr", 25)]
    public void ABlockLevelAbsoluteBoxFollowsTheReorderedLine(string span, double top)
    {
        InteractivePage p = Ix.Page($"<div style='position:relative;font:10px/25px monospace'><span style='{span}'>text <div id=a style='position:absolute;width:5px;height:5px'></div><br>text</span></div>");
        Assert.Equal(top, Box(p, "a").Y, 3);
    }

    // CSS Position 3 section 4.1 with UAX #9 rule N1: a box is read where a neutral character would be, here at the end of a left-to-right
    // run, and in an isolate at that isolate's level.
    [Theory]
    [InlineData("rtl", "", "text<i></i><br>more", 25)]
    [InlineData("ltr", "", "&#x5D0;&#x5D1;<i></i><br>more", 25)]
    [InlineData("ltr", "direction:rtl;unicode-bidi:isolate", "text<i></i><br>more", 0)]
    [InlineData("ltr", "direction:rtl;unicode-bidi:isolate", "<i></i>text<br>more", 25)]
    public void ABlockLevelAbsoluteBoxIsOrderedAsANeutral(string direction, string span, string content, double top)
    {
        string box = content.Replace("<i></i>", "<div id=a style='position:absolute;width:5px;height:5px'></div>", System.StringComparison.Ordinal);
        InteractivePage p = Ix.Page($"<div style='position:relative;direction:{direction};font:10px/25px monospace'><span style='{span}'>{box}</span></div>");
        Assert.Equal(top, Box(p, "a").Y - p.Layout.GetBoundingClientRect(p.Page.Document.Root.QuerySelector("div")!).Y, 3);
    }

    // CSS Grid 2 section 9.1: the items of a vertical subgrid that are turned back run parallel to the grid, and give the subgrid's own rows their widths.
    [Fact]
    public void AnOrthogonalSubgridIsAsWideAsItsOwnRows()
    {
        InteractivePage p = Ix.Page("<div style='display:grid;grid:auto auto/auto auto;justify-content:start'>"
            + "<div id=s style='display:grid;writing-mode:vertical-rl;grid:auto/subgrid;grid-row:1/span 2;grid-column:1/span 2;justify-self:start'>"
            + "<div style='grid-column:1;writing-mode:horizontal-tb;width:100px;height:40px'></div><div style='grid-column:2;grid-row:2;writing-mode:horizontal-tb;width:20px;height:10px'></div></div></div>");
        Assert.Equal(120, Box(p, "s").Width, 3);
    }

    // CSS Ruby 1 section 4.4: the overhang over a tab is no more than the tab's advance, and tab stops take no notice of the overhang.
    [Fact]
    public void ARubyColumnOverhangsATabByItsAdvance()
    {
        InteractivePage p = Ix.Page("<div id=d style='font:20px/2 monospace;white-space:pre;width:max-content;tab-size:20px'>a\t<ruby style='ruby-overhang:spaces;ruby-align:center'>a<rt>aaaaaa</ruby>\t<span id=e>a</span></div>");
        Assert.InRange(Box(p, "e").X, 47.8, 48.2);
        Assert.InRange(Box(p, "d").Width, 59.8, 60.2);
    }

    // CSS Ruby 1 section 4.4: a column overhangs spaces and tabs together, so a short tab beside enough of them takes nothing from it.
    [Theory]
    [InlineData("a\t\t\t\t", "\t\t\t\ta")]
    [InlineData("a&#x3000;\t&#x3000;&#x3000;", "&#x3000;\t&#x3000;&#x3000;a")]
    [InlineData("a&#x3000;&#x3000;\t&#x3000;", "&#x3000;&#x3000;\t&#x3000;a")]
    public void ARubyColumnOverhangsTabsAndSpacesTogether(string before, string after)
    {
        const string Style = "font:20px/2 monospace;white-space:pre;width:max-content;tab-size:20px";
        InteractivePage p = Ix.Page($"<div id=d style='{Style}'>{before}<ruby style='ruby-overhang:spaces;ruby-align:center'>&#x3000;<rt>&#x3000;&#x3000;&#x3000;&#x3000;&#x3000;&#x3000;&#x3000;&#x3000;&#x3000;&#x3000;</ruby>{after}</div>"
            + $"<div id=m style='{Style}'>{before}&#x3000;{after}</div>");
        Assert.Equal(Box(p, "m").Width, Box(p, "d").Width, 3);
    }

    // CSS Flexbox 2: with flex-line-count the lines of orthogonal items are measured at one share of a definite height.
    [Fact]
    public void ABalancedRowMeasuresOrthogonalItemsAtTheirShare()
    {
        const string Item = "<div style='writing-mode:vertical-rl;line-height:0'><span style='display:inline-block;width:50px;height:100px'></span><span style='display:inline-block;width:50px;height:100px'></span></div>";
        InteractivePage p = Ix.Page("<div style='display:flex;flex-wrap:balance;flex-line-count:2;gap:20px;height:220px;width:800px;align-items:start'>" + Item.Replace("<div ", "<div id=a ") + Item.Replace("<div ", "<div id=b ") + Item + "</div>", 800, 600);
        Assert.Equal((0, 0, 100, 100), Box(p, "a"));
        Assert.Equal((120, 0, 100, 100), Box(p, "b"));
    }

    // CSS Position 3 section 5.3: a height stretched between the insets is definite while the content width is measured; one kept at its content is not.
    [Theory]
    [InlineData("stretch", 50)]
    [InlineData("start", 20)]
    public void AStretchedPositionedBoxMeasuresItsWidthAtItsHeight(string align, double size)
    {
        InteractivePage p = Ix.Page($"<div style='position:relative;width:60px;height:60px'><div id=a style='position:absolute;inset:5px 10px;justify-self:start;align-self:{align}'>"
            + "<div style='aspect-ratio:1;min-width:20px;min-height:20px;width:100%;height:100%'></div></div></div>");
        Assert.Equal((size, size), (Box(p, "a").Width, Box(p, "a").Height));
    }

    // CSS Position 3 section 5.3: a box running the other way in a vertical container is not orthogonal to it, and one aligned away from
    // `stretch` along its lines keeps the length of its content between the insets.
    [Fact]
    public void AnOpposedVerticalBoxAlignedToTheStartKeepsItsContentHeight()
    {
        InteractivePage p = Ix.Page("<div style='writing-mode:vertical-lr;position:relative;width:40px;height:40px'>"
            + "<div id=a style='writing-mode:vertical-rl;position:absolute;inset:0;justify-self:start'><div style='width:20px;height:20px'></div></div></div>");
        Assert.Equal(20, Box(p, "a").Height, 3);
    }

    // CSS Position 3 section 3.2: a percentage height is definite for the content width also when the containing block's height comes from its content.
    [Fact]
    public void APercentageHeightAgainstAContentHeightReachesTheContentWidth()
    {
        InteractivePage p = Ix.Page("<div style='position:relative'><div id=w style='position:absolute;height:100%;width:max-content'><div style='aspect-ratio:1;min-height:100%'></div></div><div style='height:70px'></div></div>");
        Assert.Equal(70, Box(p, "w").Width, 3);
    }

    // CSS Sizing 3 section 5.2.1: a cyclic percentage width counts as auto in a contribution, so the preferred ratio gives it from the height.
    [Fact]
    public void APercentageWidthWithARatioContributesFromItsHeight()
    {
        InteractivePage p = Ix.Page("<div id=o style='display:inline-block;height:50px'><div style='aspect-ratio:2;width:50%;height:40px'></div></div>");
        Assert.Equal(80, Box(p, "o").Width, 3);
    }
}

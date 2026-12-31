using OneRender.Interaction;
using Xunit;

namespace OneRender.Tests;

/// <summary>Layout rules of the HTML rendering section and CSS 2 that the web platform tests check.</summary>
public class RenderingRulesTests
{
    private static InteractivePage Page(string body, string css = "") => Ix.Page(body, 800, 600, css);

    private static LayoutBox Box(InteractivePage p, string id)
    {
        var r = p.Layout.GetBoundingClientRect(Ix.Id(p, id));
        return new LayoutBox(r.X, r.Y, r.Width, r.Height);
    }

    private readonly record struct LayoutBox(double X, double Y, double Width, double Height);

    [Theory]
    [InlineData("text")]
    [InlineData("password")]
    [InlineData("email")]
    public void ATextInputsLineIsNeverShorterThanNormal(string type)
    {
        InteractivePage p = Page($"<input id=a type={type} value=a style='line-height:10px'><br><input id=b type={type} value=a>", "input{font-size:40px}");
        Assert.Equal(Box(p, "b").Height, Box(p, "a").Height);
    }

    [Fact]
    public void ASelectIsMeasuredInTheCaseItShows()
    {
        InteractivePage p = Page("<select id=a style='text-transform:uppercase'><option>long option text</option></select><br><select id=b><option>LONG OPTION TEXT</option></select>");
        Assert.Equal(Box(p, "b").Width, Box(p, "a").Width);
    }

    [Theory]
    [InlineData("br", "display:block")]
    [InlineData("br", "float:left")]
    [InlineData("wbr", "display:block")]
    [InlineData("wbr", "float:left")]
    public void ALineBreakElementKeepsItsKindUnderDisplayAndFloat(string tag, string style)
    {
        InteractivePage p = Page($"<div id=a><i></i><{tag} style='{style}'><i></i></div><div id=b><i></i><{tag}><i></i></div>", "i{display:inline-block;width:20px;height:20px}div{width:100px}");
        Assert.Equal(Box(p, "b").Height, Box(p, "a").Height);
    }

    [Fact]
    public void MultiColumnPropertiesDoNotSplitATextarea()
    {
        InteractivePage p = Page("<textarea id=a style='columns:3'>x</textarea><br><textarea id=b>x</textarea>");
        Assert.Equal(Box(p, "b").Width, Box(p, "a").Width);
        Assert.Equal(Box(p, "b").Height, Box(p, "a").Height);
    }

    [Theory]
    [InlineData("width:min-content")]
    [InlineData("width:max-content")]
    public void ADateFieldsContentWidthsAreItsAutomaticWidth(string style)
    {
        InteractivePage p = Page($"<input id=a type=date style='{style}'><br><input id=b type=date>");
        Assert.Equal(Box(p, "b").Width, Box(p, "a").Width);
    }

    [Fact]
    public void ADateFieldsMinHeightCentersItsRowAsItsHeightDoes()
    {
        InteractivePage a = Page("x<input id=a type=date style='min-height:40px'>");
        InteractivePage b = Page("x<input id=a type=date style='height:40px'>");
        Assert.Equal(Box(b, "a"), Box(a, "a"));
    }

    [Fact]
    public void AnOptionWrappedInADivTakesARow()
    {
        InteractivePage p = Page("<select id=a size=4><div><option>a</option></div></select><select id=b size=4><option>a</option></select>");
        Assert.Equal(Box(p, "b").Height, Box(p, "a").Height);
    }

    [Fact]
    public void AFloatInsideARelativeInlineMovesWithIt()
    {
        InteractivePage p = Page("<div style='width:200px'><span style='position:relative;left:30px;top:5px'>x<b id=a style='float:right;width:10px;height:10px;position:relative;left:-4px'></b></span></div>");
        LayoutBox a = Box(p, "a");
        Assert.Equal(190 + 30 - 4, a.X);
        Assert.Equal(5, a.Y);
    }

    [Fact]
    public void AScrollContainerBlockGivesAnInlineBlockItsBottomEdgeAsBaseline()
    {
        InteractivePage p = Page("<span style='display:inline-block;padding-bottom:20px'><div id=a style='overflow:hidden;width:30px;height:30px;margin-bottom:6px'>x</div></span><span id=b style='display:inline-block;width:1px;height:1px'></span>");
        LayoutBox a = Box(p, "a");
        LayoutBox b = Box(p, "b");
        Assert.Equal(a.Y + a.Height + 6, b.Y + b.Height, 2);
    }

    [Fact]
    public void TopAlignmentPlacesTheWholeAlignedSubtree()
    {
        InteractivePage p = Page("<div id=d><span style='vertical-align:top'><span id=a style='font-size:500%'>A</span> x</span></div>");
        Assert.True(Box(p, "a").Y >= -1, "the large text starts inside the line");
        Assert.True(Box(p, "d").Height >= Box(p, "a").Height - 1);
    }

    [Theory]
    [InlineData("<img id=a align=absbottom>", "vertical-align", "bottom")]
    [InlineData("<svg><a id=a href=x>x</a></svg>", "cursor", "pointer")]
    [InlineData("<img id=a width=0 height=0>", "aspect-ratio", "auto 0 / 0")]
    [InlineData("<div id=a style='aspect-ratio:0 / 0'></div>", "aspect-ratio", "0 / 0")]
    [InlineData("<div id=a></div>", "aspect-ratio", "auto")]
    public void AResolvedValueSaysWhatTheRenderingRulesGive(string body, string property, string expected)
    {
        InteractivePage p = Page(body);
        Assert.Equal(expected, p.GetResolvedValue(Ix.Id(p, "a"), property));
    }

    [Fact]
    public void TheRootElementsContentsComputesToBlock()
    {
        InteractivePage p = Page("x", "html{display:contents}");
        Assert.Equal("block", p.GetResolvedValue(p.Page.Document.DocumentElement, "display"));
    }

    [Fact]
    public void OnlyTheRenderedLegendIsSizedToItsContent()
    {
        InteractivePage p = Page("<fieldset style='margin:0;padding:0;width:400px'><legend>a</legend><legend id=a>b</legend><legend id=b></legend></fieldset>");
        Assert.Equal(400, Box(p, "a").Width);
        Assert.Equal(400, Box(p, "b").Width);
    }

    [Fact]
    public void AFieldsetsGeneratedContentIsInItsContentBox()
    {
        InteractivePage p = Page("<fieldset id=a><legend>l</legend>y</fieldset><br><fieldset id=b><legend>l</legend>xyx</fieldset>", "fieldset{display:inline-block}#a::before,#a::after{content:'x'}");
        Assert.Equal(Box(p, "b").Width, Box(p, "a").Width);
        Assert.Equal(Box(p, "b").Height, Box(p, "a").Height);
    }

    [Fact]
    public void AnEmptyTextareaScrollsAtLeastOneLine()
    {
        InteractivePage p = Page("<textarea id=a style='height:1px'></textarea><textarea id=b rows=1></textarea>");
        Assert.Equal(p.Layout.ScrollHeight(Ix.Id(p, "b")), p.Layout.ScrollHeight(Ix.Id(p, "a")));
    }

    [Fact]
    public void ABidiControlDoesNotCutABoxsStartEdgeFromItsContent()
    {
        // UAX #9: a right-to-left override opened in the box runs on past it, around a left-to-right one.
        InteractivePage p = Page("<div>TE<span id=a>&#x202E;TSET</span>&#x202D;ST</div><div>TEST<span id=b>TEST</span></div>", "span{border:solid;padding:0 1em}");
        Assert.Equal(Box(p, "b").Width, Box(p, "a").Width, 3);
        Assert.Equal(Box(p, "b").X, Box(p, "a").X, 3);
    }
}

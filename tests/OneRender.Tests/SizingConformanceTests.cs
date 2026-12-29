using OneRender.Image;
using OneRender.Interaction;
using OneRender.Layout;
using OneRender.TestSupport;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>Sizing and containment rules of CSS Sizing 3 and 4, CSS Containment 2 and CSS Tables 3.</summary>
public class SizingConformanceTests
{
    private const string Head = "<!DOCTYPE html><style>body{margin:0;font:10px/1 monospace}</style>";

    private static Rect RectOf(InteractivePage p, string id) => p.Layout.GetBoundingClientRect(p.Page.Document.GetElementById(id));

    private static InteractivePage Page(string body) => Ix.Page(Head + body, 800, 600);

    [Fact]
    public void APercentageHeightInACellResolvesAgainstTheRowTheTableHeightGives()
    {
        InteractivePage p = Page("<div style='display:table;height:300px;width:100px'><div style='display:table-row'><div id=a style='height:100%;box-sizing:border-box;padding-top:100px'>x</div></div></div>");
        Assert.Equal(300, RectOf(p, "a").Height);
    }

    [Theory]
    [InlineData("width:max-content;height:0;min-height:max-content;aspect-ratio:1", 100, 100)]
    [InlineData("width:max-content;height:500px;max-height:max-content;aspect-ratio:1", 100, 100)]
    [InlineData("box-sizing:border-box;aspect-ratio:1;max-width:50px;max-height:70px;padding-top:50px", 50, 50)]
    [InlineData("contain:inline-size", 0, 50)]
    public void AReplacedElementIsSizedThroughItsRatio(string style, double width, double height)
    {
        Rect r = RectOf(Page("<canvas id=a width=100 height=50 style='display:block;" + style + "'></canvas>"), "a");
        Assert.Equal((width, height), (r.Width, r.Height));
    }

    [Fact]
    public void APercentageBlockSizeDoesNotCompressAnOrthogonalReplacedElement()
    {
        InteractivePage p = Page("<div id=a style='inline-size:min-content'><canvas width=100 height=100 style='writing-mode:vertical-rl;block-size:100%'></canvas></div>");
        Assert.Equal(100, RectOf(p, "a").Width);
    }

    [Theory]
    [InlineData("min-content")]
    [InlineData("max-content")]
    public void TheEndEdgesOfAnInlineBoxThatEndsTheTextStayWithItsLastWord(string keyword)
    {
        const string Span = "<span style='border-right:8px solid;margin-right:4px'>aaa</span>";
        InteractivePage p = Page("<div style='width:" + keyword + "'><div id=a>aa " + Span + "</div></div>");
        InteractivePage one = Page("<div style='width:max-content'><div id=a>" + Span + "</div></div>");
        Rect r = RectOf(p, "a"), word = RectOf(one, "a");
        Assert.True(keyword == "max-content" ? r.Height == word.Height : r.Width == word.Width, $"{r} against {word}");
    }

    [Fact]
    public void ContentVisibilityDoesNotSkipWhatATableHolds()
    {
        InteractivePage p = Page("<table style='content-visibility:hidden'><tr><td id=a>x</td></tr></table>");
        Assert.True(p.Page.Styled.FindBySource(p.Page.Document.GetElementById("a").Index).Values.Visibility == Style.VisibilityKind.Visible);
    }

    [Fact]
    public void LayoutContainmentOnTheRootHoldsItsFixedBoxes()
    {
        InteractivePage p = Page("<style>html{contain:layout}body{height:3000px}</style><div id=a style='position:fixed;top:200px;width:10px;height:10px'></div>");
        p.ScrollTo(p.Page.Document.DocumentElement, new ScrollToOptions { Top = 200 });
        Assert.Equal(0, RectOf(p, "a").Y);
    }

    [Fact]
    public void AQuirksModeBodyWithARatioDoesNotFillTheViewport()
    {
        InteractivePage p = Ix.Page("<body id=a style='width:100px;aspect-ratio:1;min-height:0'>", 800, 600);
        Assert.Equal(100, RectOf(p, "a").Height);
    }

    [Fact]
    public void ContentVisibilityAutoAddsAutoToTheContainIntrinsicSize()
    {
        MutableDocument md = MutableDocument.Parse(Head + "<div id=a style='content-visibility:auto;contain-intrinsic-size:10px 20px'></div>");
        InteractivePage p = InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()));
        DocumentStyles styles = p.FlushStyles();
        ComputedStyle style = styles.GetStyle(md.Snapshot().ToNode(md.GetElementById("a")!))!;
        Assert.Equal("auto 10px auto 20px", style.GetComputedValue("contain-intrinsic-size"));
    }

    // A cubic-bezier(0, y, 1, y) easing is at 0.75 y + 0.125 half way, outside 0 to 1 for these.
    [Theory]
    [InlineData("-0.5", -0.25)]
    [InlineData("1.5", 1.25)]
    public void AnAspectRatioExtrapolatesPastItsKeyframes(string y, double progress)
    {
        InteractivePage p = Page("<style>@keyframes r{from{aspect-ratio:1/2}to{aspect-ratio:2/1}}</style><div id=a style='width:100px;animation:r 100s cubic-bezier(0," + y + ",1," + y + ") -50s paused'></div>");
        p.Advance(0);
        Assert.Equal(100 / (0.5 * Math.Pow(4, progress)), RectOf(p, "a").Height, 1.0);
    }

    [Theory]
    [InlineData("contain", "style layout paint", "content")]
    [InlineData("contain", "size style layout paint", "strict")]
    [InlineData("margin-trim", "block-end block-start", "block")]
    public void ShorterFormsAreComputed(string property, string declared, string computed)
    {
        MutableDocument md = MutableDocument.Parse(Head + "<div id=a style='" + property + ":" + declared + "'></div>");
        InteractivePage p = InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()));
        ComputedStyle style = p.FlushStyles().GetStyle(md.Snapshot().ToNode(md.GetElementById("a")!))!;
        Assert.Equal(computed, style.GetComputedValue(property));
    }
}

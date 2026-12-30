using OneRender.Image;
using OneRender.Interaction;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>
/// The scrollable overflow of a scroll container (Overflow 3 §2.2) ends at the in-flow content's bottom margin edge plus the
/// end padding, or at the lowest border edge of anything that overflows, whichever is lower. Expected values are what Chrome 156
/// reports for the same pages.
/// </summary>
public class ScrollableOverflowExtentTests
{
    // A 200 px tall item in a 100 px scroller with 10 px of padding on every side.
    private static int ScrollHeight(string display, string itemStyle, string scrollerStyle = "", string item = "<div id=a class=i style=\"@\"></div>")
    {
        string css = ".s{overflow:hidden;height:100px;width:200px;padding:10px;position:relative;" + display + scrollerStyle + "}"
            + ".i{flex:none;width:100px;height:200px}";
        InteractivePageHolder h = new("<div id=s class=s>" + item.Replace("@", itemStyle, System.StringComparison.Ordinal) + "</div>", css);
        return h.ScrollHeightOf("s");
    }

    private sealed class InteractivePageHolder
    {
        private readonly OneRender.Interaction.InteractivePage _p;

        public InteractivePageHolder(string body, string css) => _p = Ix.Page(body, 400, 300, css);

        public int ScrollHeightOf(string id) => _p.Layout.ScrollHeight(Ix.Id(_p, id));
    }

    [Fact]
    public void AnEmptyBlockMovedByARelativeOffsetDoesNotWidenTheScrollableArea()
    {
        InteractivePage p = Ix.Page("<div id=s class=s><div class=e></div></div>", 400, 300,
            ".s{overflow:auto;width:200px;height:100px}.e{position:relative;left:50px;top:200px}");
        Assert.Equal(200, p.Layout.ScrollWidth(Ix.Id(p, "s")));
        Assert.Equal(100, p.Layout.ScrollHeight(Ix.Id(p, "s")));
    }

    [Theory]
    [InlineData("")]
    [InlineData("display:flex;flex-direction:column;")]
    [InlineData("display:flex;")]
    [InlineData("display:grid;")]
    public void EndPaddingFollowsTheMarginEdgeOfTheLastItemSoANegativeMarginPullsItIn(string display)
    {
        // Item border box ends at 210; its margin box ends at 180, so 180 + 10 of padding is above the border edge: 210.
        Assert.Equal(210, ScrollHeight(display, "margin-bottom:-30px"));
        // With a deeper negative margin the border edge is still what overflows.
        Assert.Equal(210, ScrollHeight(display, "margin-bottom:-60px"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("display:flex;flex-direction:column;")]
    [InlineData("display:grid;")]
    public void EndPaddingIsAddedAfterTheMarginEdgeWhenThePaddingReachesPastTheItem(string display)
    {
        // 10 top padding + 200 item - 30 margin = 180 margin edge, + 40 padding = 220 > the 210 border edge.
        Assert.Equal(220, ScrollHeight(display, "margin-bottom:-30px", "padding-bottom:40px;"));
        // No negative margin: the margin edge is the border edge, plus the padding.
        Assert.Equal(250, ScrollHeight(display, "", "padding-bottom:40px;"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("display:flex;flex-direction:column;")]
    public void OverflowOfADescendantOrAnOffsetGetsNoEndPadding(string display)
    {
        // The item is 50 px tall; its 200 px child overflows to 210. Padding belongs after in-flow content, not after overflow.
        const string grandchild = "<div id=a class=i style=\"height:50px;@\"><div style=\"height:200px;width:50px\"></div></div>";
        Assert.Equal(210, ScrollHeight(display, "", "padding-bottom:40px;", grandchild));
        Assert.Equal(210, ScrollHeight(display, "position:relative;top:150px;height:50px", "padding-bottom:40px;"));
        Assert.Equal(210, ScrollHeight(display, "transform:translateY(150px);height:50px", "padding-bottom:40px;"));
    }

    [Theory]
    [InlineData("<span style='display:inline-block;width:70px'><span style='display:block;width:80px;height:10px'></span></span>", 100)]
    [InlineData("<span style='display:inline-block;width:72px;height:10px'></span>", 102)]
    public void EndPaddingFollowsTheLinesOwnContentNotWhatOverflowsIt(string content, int width)
    {
        // 100 px wide with 30 px of end padding: the line holds 70 px.
        InteractivePage p = Ix.Page("<div id=s>" + content + "</div>", 400, 300, "#s{overflow:auto;width:70px;padding-right:30px}");
        Assert.Equal(width, p.Layout.ScrollWidth(Ix.Id(p, "s")));
    }

    [Theory]
    [InlineData("direction:rtl", "width:200px;margin-left:50px;position:relative;right:-1000px", true, 260)]
    [InlineData("direction:rtl", "width:200px;margin-left:50px;position:relative;right:-1000px;display:inline-block", true, 260)]
    [InlineData("writing-mode:vertical-lr", "writing-mode:horizontal-tb;width:200px;margin-right:50px;position:relative;left:-1000px;display:inline-block", true, 260)]
    [InlineData("writing-mode:vertical-rl;direction:rtl", "writing-mode:horizontal-tb;width:0;height:200px;margin-top:50px;position:relative;bottom:-1000px", false, 270)]
    public void EndPaddingFollowsWhereTheFlowPutABoxThatARelativeOffsetMovedOutOfReach(string scroller, string item, bool horizontal, int size)
    {
        InteractivePage p = Ix.Page("<div id=s><div style='" + item + "'></div></div>", 400, 300,
            "#s{overflow:scroll;width:100px;height:100px;padding:10px 5px;line-height:0;" + scroller + "}");
        Assert.Equal(size, horizontal ? p.Layout.ScrollWidth(Ix.Id(p, "s")) : p.Layout.ScrollHeight(Ix.Id(p, "s")));
    }

    [Fact]
    public void AnOuterSvgElementScrollsOverItsPaddingBoxOnly()
    {
        InteractivePage p = Ix.Page("<svg id=s></svg>", 400, 300, "#s{padding:30px;border:5px solid;width:50px;height:100px}");
        Assert.Equal((110, 160), (p.Layout.ScrollWidth(Ix.Id(p, "s")), p.Layout.ScrollHeight(Ix.Id(p, "s"))));
    }

    [Fact]
    public void AFloatIsInFlowContentForTheEndPadding()
    {
        Assert.Equal(250, ScrollHeight(string.Empty, "float:left", "padding-bottom:40px;"));
    }

    [Theory]
    [InlineData("absolute")]
    [InlineData("fixed")]
    public void APositionedBoxInColumnsCountsWhereTheColumnsPutItForAContainingBlockOutsideThem(string position)
    {
        // 650 px of content in 100 px columns: the box is in the seventh column, 50 px down, not 650 px down the uncut content.
        InteractivePageHolder h = new(
            "<div id=s><div class=m><div style=height:650px></div><div class=p></div></div></div>",
            "#s{transform:translateX(0);overflow:hidden;width:100px;height:100px}"
            + ".m{column-count:2;column-fill:auto;column-gap:0;width:100px;height:100px}"
            + ".p{position:" + position + ";width:40px;height:40px}");
        Assert.Equal(100, h.ScrollHeightOf("s"));
    }

    [Theory]
    // An empty block that has a width reaches across the area; one with no area at all does not.
    [InlineData("overflow:hidden", "<div style=width:300px;height:0></div>", 300, 100)]
    [InlineData("", "<div style=position:relative;width:0;height:0;left:500px;top:300px></div>", 100, 100)]
    // A grid that scrolls nothing does not count its items' margins.
    [InlineData("display:grid;overflow:clip", "<div style=width:50px;height:50px;margin-right:950px></div>", 100, 100)]
    [InlineData("display:grid;overflow:hidden", "<div style=width:50px;height:50px;margin-right:950px></div>", 1000, 100)]
    // The end padding follows the box where the flow put it, not where a relative offset moved it.
    [InlineData("overflow:hidden;padding:0 5px", "<div style=width:200px;height:1px;margin-right:50px;position:relative;left:-1000px></div>", 260, 100)]
    // A box wholly past the start edges cannot be scrolled to, on either axis.
    [InlineData("overflow:hidden", "<div style='width:100px;height:100px;transform:translate(300px,-300px)'></div>", 100, 100)]
    // A clipping child counts up to its overflow clip edge, which overflow-clip-margin moves out.
    [InlineData("overflow:hidden", "<div style=overflow:clip;overflow-clip-margin:10px;width:100px;height:50px><div style=width:200px;height:10px></div></div>", 110, 100)]
    // A transformed inline-block counts where it is drawn.
    [InlineData("overflow:hidden", "<span style='display:inline-block;width:20px;height:20px;vertical-align:top;transform:translateY(180px)'></span>", 100, 200)]
    public void TheScrollSizeFollowsTheBoxesThatExtendTheArea(string style, string inside, int width, int height)
    {
        var md = MutableDocument.Parse("<!DOCTYPE html><body style=margin:0><div id=c style='width:100px;height:100px;box-sizing:border-box;" + style + "'>" + inside + "</div>");
        InteractivePage p = InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 800, ViewportHeight = 600 });
        var c = md.Root.QuerySelector("#c");
        Assert.Equal((width, height), (p.Layout.ScrollWidth(c), p.Layout.ScrollHeight(c)));
    }

    [Fact]
    public void ARightToLeftScrollerWithNoHeightHasNothingToScroll()
    {
        var md = MutableDocument.Parse("<!DOCTYPE html><div id=c style='direction:rtl;overflow:auto;width:300px;height:0'><div style='width:500px;height:0'></div></div>");
        InteractivePage p = InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 800, ViewportHeight = 600 });
        var c = md.Root.QuerySelector("#c");
        Assert.Equal((300, 0, 0), (p.Layout.ScrollWidth(c), p.Layout.ScrollHeight(c), p.Layout.OffsetHeight(c)));
    }

    [Fact]
    public void ABlockInAnInlineExtendsTheAreaAsABlockSiblingDoes()
    {
        const string Shifted = "<div style='width:10px;height:500px;position:relative;bottom:300px'></div>";
        var md = MutableDocument.Parse("<!DOCTYPE html><style>.c{width:10px;height:10px}img{width:10px;height:200px}</style>"
            + "<div class=c id=a><img><span>" + Shifted + "</span></div><div class=c id=b><img>" + Shifted + "</div>");
        InteractivePage p = InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 800, ViewportHeight = 600 });
        Assert.Equal(p.Layout.ScrollHeight(md.Root.QuerySelector("#b")), p.Layout.ScrollHeight(md.Root.QuerySelector("#a")));
    }

    [Fact]
    public void AScrollBarWiderThanTheBoxDoesNotLengthenTheScroll()
    {
        var md = MutableDocument.Parse("<!DOCTYPE html><div id=c style='overflow:scroll;width:5px;height:300px'><div style='width:100px;height:1px'></div></div>");
        InteractivePage p = InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 800, ViewportHeight = 600 });
        var c = md.Root.QuerySelector("#c");
        p.ScrollTo(c, new ScrollToOptions { Left = 1000 });
        Assert.Equal(p.Layout.ScrollWidth(c) - p.Layout.ClientWidth(c), p.Layout.ScrollLeft(c));
    }
}

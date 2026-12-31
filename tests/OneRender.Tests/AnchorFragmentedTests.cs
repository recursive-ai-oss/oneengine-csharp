using OneRender.Image;
using OneRender.Interaction;
using RecursiveAI.OneHtml;
using Xunit;

namespace OneRender.Tests;

/// <summary>Anchor positioning where the containing block or the anchor is cut into columns (CSS Anchor Positioning 1).</summary>
public class AnchorFragmentedTests
{
    private static InteractivePage Page(string css, string body)
    {
        string html = Ix.Head.Replace("</style>", css + "</style>", StringComparison.Ordinal) + body + "</body></html>";
        InteractivePage p = InteractivePage.Create(html, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 800, ViewportHeight = 600, AnimationTime = 0 });
        p.Advance(0);
        return p;
    }

    [Fact]
    public void TheComputedInsetsAreMeasuredInTheUncutContainingBlock()
    {
        InteractivePage p = Page(
            "#m{column-count:3;column-gap:10px;width:320px;height:100px}#r{position:relative;width:100px;height:300px}" +
            "#a{anchor-name:--a;margin-left:25px;width:50px;height:50px}" +
            "#t{position:absolute;left:anchor(--a left);right:anchor(--a right);top:anchor(--a top);bottom:anchor(--a bottom)}",
            "<div id=m><div id=r><div style='height:175px'></div><div id=a></div><div id=t></div></div></div>");
        Node t = Ix.Id(p, "t");
        Assert.Equal(("175px", "75px", "25px", "25px"),
            (p.GetResolvedValue(t, "top"), p.GetResolvedValue(t, "bottom"), p.GetResolvedValue(t, "left"), p.GetResolvedValue(t, "right")));
    }

    [Fact]
    public void AnAnchorInColumnsIsWhereItsRelativeOffsetShowsIt()
    {
        InteractivePage p = Page(
            "body{margin:0}#m{column-count:3;column-gap:10px;width:320px;height:100px}#r{position:relative;height:300px}" +
            "#a{anchor-name:--a;position:relative;top:30px;width:50px;height:50px}" +
            "#t{position:absolute;position-anchor:--a;left:anchor(left);top:anchor(top);width:50px;height:20px}",
            "<div id=m><div id=r><div style='height:110px'></div><div id=a></div><div id=t></div></div></div>");
        Assert.Equal(p.Layout.GetBoundingClientRect(Ix.Id(p, "a")).Y, p.Layout.GetBoundingClientRect(Ix.Id(p, "t")).Y);
        Assert.Equal("140px", p.GetResolvedValue(Ix.Id(p, "t"), "top"));
    }

    [Fact]
    public void ABoxAgainstColumnsWithASpannerSitsAtItsOffsetsFromTheContainer()
    {
        InteractivePage p = Page(
            "body{margin:0}#m{position:relative;column-count:2;column-fill:auto;column-gap:10px;width:210px;height:100px}" +
            "#a{anchor-name:--a;margin-left:10px;width:40px;height:20px}" +
            "#t{position:absolute;position-anchor:--a;left:anchor(left);top:anchor(top);width:anchor-size(width);height:anchor-size(height)}",
            "<div id=m><div style='height:40px'></div><div style='column-span:all'><div id=a></div></div><div style='height:80px'></div><div id=t></div></div>");
        var r = p.Layout.GetBoundingClientRect(Ix.Id(p, "t"));
        Assert.Equal((10d, 20d, 40d, 20d), (r.X, r.Y, r.Width, r.Height));
    }

    [Fact]
    public void ASpannersContainingBlockIsTheMultiColumnContainer()
    {
        // Multicol 1 section 6: what lies between the spanner and the container is in neither containing block chain.
        InteractivePage p = Page(
            "body{margin:0}.r{position:relative}#m{column-count:2;column-fill:auto;column-gap:10px;width:210px;height:100px}" +
            "#s{column-span:all}#a{anchor-name:--a;margin-left:10px;width:40px;height:20px}" +
            ".t{position:absolute;position-anchor:--a;left:anchor(left);top:anchor(top);width:anchor-size(width);height:anchor-size(height)}",
            "<div id=m class=r><div style='height:40px'></div><div id=w class=r><div id=s><div class=r><div id=a></div></div>" +
            "<div id=in class=t></div></div><div id=out class=t></div></div><div style='height:80px'></div></div>");
        var inside = p.Layout.GetBoundingClientRect(Ix.Id(p, "in"));
        Assert.Equal((10d, 20d, 40d, 20d), (inside.X, inside.Y, inside.Width, inside.Height));
        Assert.Equal((10, 20), (p.Layout.OffsetLeft(Ix.Id(p, "in")), p.Layout.OffsetTop(Ix.Id(p, "in"))));
        var outside = p.Layout.GetBoundingClientRect(Ix.Id(p, "out"));
        Assert.Equal((0d, 0d), (outside.Width, outside.Height));
        Assert.Equal((0, 0), (p.Layout.OffsetLeft(Ix.Id(p, "out")), p.Layout.OffsetTop(Ix.Id(p, "out"))));
    }

    [Fact]
    public void AnOffsetPastASpannerContinuesAfterIt()
    {
        InteractivePage p = Page(
            "body{margin:0}#m{position:relative;column-count:2;column-fill:auto;column-gap:10px;width:210px;height:100px}" +
            "#s{column-span:all;height:20px}#r{position:relative}#t{position:absolute;left:5px;top:3px;width:10px;height:10px}",
            "<div id=m><div style='height:40px'></div><div id=r><div id=s></div><div id=t></div></div><div style='height:80px'></div></div>");
        var t = p.Layout.GetBoundingClientRect(Ix.Id(p, "t"));
        Assert.Equal((5d, 43d), (t.X, t.Y));
    }

    [Fact]
    public void AnAnchorInNestedColumnsIsMeasuredAlongItsCutContainingBlock()
    {
        // The inner columns' content holds the containing block; the outer columns cut that block in two, 90 then 110 tall.
        InteractivePage p = Page(
            "body{margin:0}#o{column-count:4;column-fill:auto;column-gap:10px;width:630px;height:100px}" +
            "#i{column-count:2;column-fill:auto;column-gap:10px;width:130px;height:200px}#cb{position:relative}" +
            "#a{anchor-name:--a;margin-left:10px;width:20px;height:150px}" +
            "#t{position:absolute;left:anchor(--a left);top:anchor(--a top);width:anchor-size(--a width);height:anchor-size(--a height)}",
            "<div id=o><div id=cb><div style='height:110px'></div><div id=i><div style='position:relative'><div style='height:60px'></div>" +
            "<div id=a></div></div></div><div id=t></div></div></div>");
        // Along the block the anchor's pieces span both inner columns: 90 wide, shown in two outer columns.
        var t = p.Layout.GetBoundingClientRect(Ix.Id(p, "t"));
        Assert.Equal((170d, 0d, 250d, 100d), (t.X, t.Y, t.Width, t.Height));
    }

    [Fact]
    public void AnAnchoredPositionPastASpannerIsNotMovedOnAgain()
    {
        InteractivePage p = Page(
            "body{margin:0}#m{position:relative;column-count:2;column-fill:auto;column-gap:10px;width:210px;height:100px}" +
            "#s{column-span:all;height:20px}#r{position:relative}#a{anchor-name:--a;width:30px;height:20px}" +
            "#t{position:absolute;left:anchor(--a left);top:anchor(--a bottom);width:10px;height:10px}",
            "<div id=m><div style='height:40px'></div><div id=r><div id=s></div><div style='height:10px'></div><div id=a></div><div id=t></div></div>" +
            "<div style='height:80px'></div></div>");
        var t = p.Layout.GetBoundingClientRect(Ix.Id(p, "t"));
        Assert.Equal((0d, 70d), (t.X, t.Y));
    }
}

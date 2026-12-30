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
}

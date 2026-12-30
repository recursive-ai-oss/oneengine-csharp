using System.Linq;
using OneRender.Image;
using OneRender.Interaction;
using OneRender.Layout;
using Xunit;

namespace OneRender.Tests;

/// <summary>How a <c>@position-try</c> option ranks in the cascade, and what a descendant inherits of <c>anchor()</c> (CSS Anchor Positioning 1).</summary>
public class AnchorOptionCascadeTests
{
    private static InteractivePage Page(string css, string body)
    {
        string html = Ix.Head.Replace("</style>", ".cb{position:relative;width:100px;height:100px}" +
            ".abs{position:absolute;left:0;top:0;width:150px;height:25px;position-try-fallbacks:--pf}" + css + "</style>", StringComparison.Ordinal) +
            body + "</body></html>";
        InteractivePage p = InteractivePage.Create(html, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 800, ViewportHeight = 600, AnimationTime = 0 });
        p.Advance(0);
        return p;
    }

    private static (double X, double Y, double W, double H) Box(InteractivePage p, string id)
    {
        var r = p.Layout.GetBoundingClientRect(Ix.Id(p, id));
        var origin = p.Layout.GetBoundingClientRect(Ix.Id(p, "t"));
        return (r.X - origin.X, r.Y - origin.Y, r.Width, r.Height);
    }

    [Theory]
    [InlineData("", 50, 50)]
    [InlineData("#a{left:10px !important}", 10, 50)]
    [InlineData("@keyframes k{from{top:20px}to{top:20px}}#a{animation:k 1000s steps(2,start) paused}", 50, 20)]
    public void ImportantAndAnimatedValuesStandAboveAnOption(string css, double x, double y)
    {
        InteractivePage p = Page("@position-try --pf{width:50px;left:50px;top:50px}" + css, "<div class=cb id=t><div class=abs id=a></div></div>");
        Assert.Equal((x, y, 50d, 25d), Box(p, "a"));
    }

    [Fact]
    public void RevertInAnOptionLeavesTheAuthorOriginAndRevertLayerKeepsIt()
    {
        InteractivePage p = Page(
            "@layer one{#a{top:30px;left:30px}}#a{top:20px;left:20px;width:200px;height:200px}" +
            "@position-try --pf{left:revert;top:revert-layer;width:30px;height:30px}",
            "<div class=cb id=t><div class=abs id=a></div></div>");
        Assert.Equal((0d, 20d, 30d, 30d), Box(p, "a"));
    }

    [Theory]
    [InlineData("@position-try --pf{left:10px;width:50px}@layer{@position-try --pf{left:20px;width:50px}}", 10)]
    [InlineData("@layer a,b;@layer b{@position-try --pf{left:20px;width:50px}}@layer a{@position-try --pf{left:10px;width:50px}}", 20)]
    [InlineData("@layer a{@layer b{@position-try --pf{left:10px;width:50px}}@position-try --pf{left:20px;width:50px}}", 20)]
    public void AnOptionOfAStrongerLayerWins(string rules, double x)
    {
        InteractivePage p = Page(rules, "<div class=cb id=t><div class=abs id=a></div></div>");
        Assert.Equal(x, Box(p, "a").X);
    }

    [Fact]
    public void ADescendantInheritsTheLengthAnAnchorFunctionResolvesTo()
    {
        InteractivePage p = Page(
            "#an{anchor-name:--a;position:absolute;top:10px;left:20px;width:60px;height:40px}" +
            "#box{position:absolute;position-anchor:--a;top:anchor(top);left:anchor(left);width:anchor-size(width);height:anchor-size(height)}" +
            "#kid{position:relative;position-anchor:--none;top:inherit;left:inherit;width:inherit;height:inherit}",
            "<div class=cb id=t style='width:300px;height:300px'><div id=an></div><div id=box><div id=kid></div></div></div>");
        Assert.Equal((20d, 10d, 60d, 40d), Box(p, "box"));
        Assert.Equal((40d, 20d, 60d, 40d), Box(p, "kid"));
    }

    [Fact]
    public void ATransitionToAnImportantValueStandsAboveAnOption()
    {
        InteractivePage p = Page(
            "@position-try --pf{width:50px;left:50px;top:50px}#a{top:50px}#a:hover{top:10px !important;transition:top 1000s steps(2,start)}",
            "<div class=cb id=t><div class=abs id=a></div></div>");
        p.HandlePointer(Ix.Move(60, 60, 0));
        p.Advance(0);
        Assert.Equal(30d, Box(p, "a").Y);
    }

    [Theory]
    [InlineData("top:0;left:20px", 20, 0)]
    [InlineData("top:30px;left:120px", 120, 30)]
    public void ABoxPositionedAgainstTheColumnsSitsAtItsOffsetsFromAWrapperInALaterColumn(string insets, double x, double y)
    {
        InteractivePage p = Page(
            "#t{position:relative;columns:3;column-gap:10px;column-fill:auto;width:320px;height:50px}#q{position:absolute;width:10px;height:10px;" + insets + "}",
            "<div id=t><div style='height:60px'></div><div><div style='height:5px'></div><div id=q></div></div></div>");
        Assert.Equal((x, y, 10d, 10d), Box(p, "q"));
    }

    [Fact]
    public void AnAnchoredContainerContainsTheCountersOfItsContents()
    {
        InteractivePage p = Page(
            "#g::before{content:counter(c)}#g{display:inline-block}",
            "<div style='counter-reset:c 7'></div><div style='container-type:anchored;counter-increment:c'><div style='counter-increment:c'></div></div>" +
            "<div style='counter-increment:c'><span id=g></span></div><div style='counter-reset:c 3'><span id=t style='display:inline-block'>9</span></div>");
        Assert.Equal(Box(p, "t").W, Box(p, "g").W);
    }

    // What one more layout of the same boxes by the same engine allocates, once warm.
    private static long RepeatLayoutBytes(string left)
    {
        InteractivePage p = Page(
            "#a{direction:rtl}@position-try --pf{left:" + left + ";width:50px}",
            "<div class=cb id=t><div class=abs id=a></div></div>");
        HtmlPage hp = p.Page;
        var engine = new BlockLayoutEngine();
        var input = new LayoutInput(800, 600, hp.Options.Fonts) { Scrollbars = hp.Options.EffectiveScrollbars };
        var output = new FragmentTree(hp.Boxes);
        for (int i = 0; i < 20; i++)
        {
            engine.Layout(hp.Boxes, input, output);
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 50; i++)
        {
            engine.Layout(hp.Boxes, input, output);
        }

        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    [Fact]
    public void ARevertInAnOptionCostsARepeatedLayoutNoAllocation()
    {
        Assert.Equal(RepeatLayoutBytes("auto"), RepeatLayoutBytes("revert"));
    }

    private static InteractivePage Inheriting(string content) => Page(
        "#an{anchor-name:--a;width:60px;height:40px}#box{position:absolute;position-anchor:--a;height:anchor-size(height)}.in{height:inherit}",
        "<div class=cb id=t><div id=an></div><div id=box>" + content + "</div></div>");

    [Fact]
    public void TheBoxesLookedAtForAnInheritedAnchorLengthAreBounded()
    {
        static string Chain(int depth) =>
            string.Concat(Enumerable.Repeat("<div class=in>", depth)) + "<div class=in id=deep></div>" + string.Concat(Enumerable.Repeat("</div>", depth));

        Assert.Equal(40d, Box(Inheriting(Chain(200)), "deep").H);

        const int Count = 1500;
        InteractivePage wide = Inheriting(string.Concat(Enumerable.Range(0, Count).Select(static i => "<div class=in id=s" + i + "></div>")));
        Assert.Equal(40d, Box(wide, "s0").H);

        // Past the budget a box reads the function against its own anchors, of which it has none.
        Assert.Equal(0d, Box(wide, "s" + (Count - 1)).H);
    }
}

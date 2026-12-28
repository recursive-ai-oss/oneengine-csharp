using System.Text;
using OneRender.Image;
using OneRender.Interaction;
using OneRender.Layout;
using OneRender.TestSupport;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>One changed box is laid out alone, a frame with nothing changed allocates nothing, and observers are told what cannot have changed.</summary>
[Collection("ContainedLayoutSwitch")]
public class FragmentReuseTests
{
    private const int W = 600, H = 400;

    private static InteractivePage Make(string body, out MutableDocument md)
    {
        md = MutableDocument.Parse("<!DOCTYPE html><style>body{margin:0;font:16px Liberation Sans}</style><body>" + body + "</body>");
        return InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = W, ViewportHeight = H });
    }

    private static string Rows(int n)
    {
        var sb = new StringBuilder();
        for (int i = 0; i < n; i++)
        {
            sb.Append("<div><a href=#>Row ").Append(i).Append("</a> <span>text</span></div>");
        }

        return sb.ToString();
    }

    [Fact]
    public void OneBoxBesidePositionedBoxesIsLaidOutAlone()
    {
        InteractivePage p = Make("<div style='position:absolute;left:10px;top:5px'>a</div><div style='position:fixed;right:0;top:0'>f</div>"
            + Rows(1500) + "<div id=c style='width:100px;height:20px'>0</div>", out MutableDocument md);
        MutableNode c = md.Root.GetElementById("c");
        for (int k = 1; k < 4; k++)
        {
            int before = p.Page.Updater!.ContainedLayouts;
            c.SetTextContent(k.ToString(System.Globalization.CultureInfo.InvariantCulture));
            p.Flush();
            Assert.True(p.Page.Updater.ContainedLayouts == before + 1, p.Page.Updater.ContainedRefusal);
            // The paint delta names the changed box's fragments and not the 1500 rows'.
            Assert.InRange(p.Page.Updater.LayoutDelta.Count, 0, 4);
            Assert.Equal(0, p.Page.Updater.LayoutDelta.ShiftCount);
        }

        HtmlPage hp = p.Page;
        var fresh = new FragmentTree(hp.Boxes);
        new BlockLayoutEngine().Layout(hp.Boxes, new LayoutInput(W, H, hp.Options.Fonts) { Scrollbars = hp.Options.EffectiveScrollbars }, fresh);
        Assert.Null(fresh.FirstDifferenceByWalk(hp.Fragments));
    }

    [Fact]
    public void APercentHeightBoxThatWasRemovedDoesNotKeepLaterChangesFromBeingLaidOutAlone()
    {
        InteractivePage p = Make("<div style='display:flex'><div id=list>" + Rows(20) + "<div id=i style='height:18px'><img style='height:100%;width:9px'><span>a</span></div>" + Rows(20)
            + "</div></div><div id=c style='width:100px;height:20px'>0</div>", out MutableDocument md);
        md.Root.GetElementById("i").Remove();
        p.Flush();
        MutableNode c = md.Root.GetElementById("c");
        for (int k = 1; k < 4; k++)
        {
            int before = p.Page.Updater!.ContainedLayouts;
            c.SetTextContent(k.ToString(System.Globalization.CultureInfo.InvariantCulture));
            p.Flush();
            Assert.True(p.Page.Updater.ContainedLayouts == before + 1, p.Page.Updater.ContainedRefusal);
        }

        HtmlPage hp = p.Page;
        var fresh = new FragmentTree(hp.Boxes);
        new BlockLayoutEngine().Layout(hp.Boxes, new LayoutInput(W, H, hp.Options.Fonts) { Scrollbars = hp.Options.EffectiveScrollbars }, fresh);
        Assert.Null(fresh.FirstDifferenceByWalk(hp.Fragments));
    }

    [Theory]
    [InlineData("position:absolute;top:5px;width:40px;height:20px;left:{0}px", true)]
    [InlineData("position:absolute;top:5px;width:40px;height:20px;right:1{0}px", true)]
    [InlineData("position:fixed;top:5px;width:40px;height:20px;left:{0}px", true)]
    [InlineData("position:relative;left:{0}px;height:20px;width:100px", true)]
    [InlineData("position:relative;top:{0}px;left:3px;width:100px", true)]
    [InlineData("position:absolute;left:100px;top:100px;width:40px;height:20px;transform:translateX({0}px)", true)]
    [InlineData("width:100px;transform:translate({0}px,2px) rotate(1deg);margin:30px", true)]
    // Reaching outside the box above changes what can be scrolled to, and a width that follows the room changes with the inset.
    [InlineData("position:absolute;top:5px;width:40px;height:20px;left:{0}00px", false)]
    [InlineData("position:absolute;top:5px;left:{0}px", false)]
    public void ABoxThatOnlyMovesIsNotLaidOut(string style, bool moved)
    {
        static string At(string style, int k) => string.Format(System.Globalization.CultureInfo.InvariantCulture, style, k);
        InteractivePage p = Make(Rows(300) + "<div id=m style='" + At(style, 8) + "'>moving <b>box</b><div style='position:relative;left:2px'>in</div></div>" + Rows(50), out MutableDocument md);
        MutableNode m = md.Root.GetElementById("m");
        for (int k = 9; k < 12; k++)
        {
            int before = p.Page.Updater!.MovedLayouts;
            m.SetAttribute("style", At(style, k));
            p.Flush();
            Assert.Equal(moved ? 1 : 0, p.Page.Updater.MovedLayouts - before);

            HtmlPage hp = p.Page;
            var fresh = new FragmentTree(hp.Boxes);
            new BlockLayoutEngine().Layout(hp.Boxes, new LayoutInput(W, H, hp.Options.Fonts) { Scrollbars = hp.Options.EffectiveScrollbars }, fresh);
            Assert.Null(fresh.FirstDifferenceByWalk(hp.Fragments));
        }

        // What follows a move lays out from the moved state.
        md.Root.GetElementById("m").SetTextContent("changed");
        p.Flush();
        var after = new FragmentTree(p.Page.Boxes);
        new BlockLayoutEngine().Layout(p.Page.Boxes, new LayoutInput(W, H, p.Page.Options.Fonts) { Scrollbars = p.Page.Options.EffectiveScrollbars }, after);
        Assert.Null(after.FirstDifferenceByWalk(p.Page.Fragments));
    }

    [Fact]
    public void AFrameWithNothingChangedAllocatesNothing()
    {
        InteractivePage p = Make(Rows(200), out _);
        for (int k = 0; k < 10; k++)
        {
            p.Flush();
            p.Advance(k * 16);
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int k = 10; k < 110; k++)
        {
            p.Flush();
            p.Advance(k * 16);
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [Fact]
    public void AnIntersectionStampMovesOnlyWithWhatTheIntersectionReads()
    {
        InteractivePage p = Make("<div id=above style='height:20px'>above</div><div id=outer><div id=clip style='width:200px;height:100px;overflow:auto'>"
            + "<div id=t style='width:50px;height:20px'>target</div><div style='height:500px'></div></div></div><div id=below style='width:90px;height:20px'>below</div>", out MutableDocument md);
        MutableNode Id(string id) => md.Root.GetElementById(id);
        MutableNode t = Id("t");
        ulong stamp = 0;
        Assert.False(p.Layout.IntersectionUnchanged(t, ref stamp));
        Assert.True(p.Layout.IntersectionUnchanged(t, ref stamp));

        void Changes(Action edit, bool expected, string what)
        {
            edit();
            Assert.True(expected != p.Layout.IntersectionUnchanged(t, ref stamp), what);
            Assert.True(p.Layout.IntersectionUnchanged(t, ref stamp), what + ", again");
        }

        Changes(() => Id("below").SetTextContent("elsewhere"), false, "text elsewhere");
        Changes(() => Id("below").SetAttribute("style", "color:red;width:90px;height:20px"), false, "colour elsewhere");
        Changes(() => Id("above").SetAttribute("style", "height:30px"), true, "pushed down");
        Changes(() => Id("clip").SetAttribute("style", "width:200px;height:100px;overflow:hidden"), true, "overflow above");
        Changes(() => Id("outer").SetAttribute("style", "clip-path:inset(5px)"), true, "clip-path above");
        Changes(() => Id("outer").SetAttribute("style", "clip-path:inset(9px)"), true, "clip-path again");
        Changes(() => Id("outer").SetAttribute("style", "transform:translateY(7px)"), true, "transform above");
        Changes(() => Id("clip").SetAttribute("style", "width:200px;height:100px;overflow:auto"), true, "overflow back");
        Changes(() => p.ScrollTo(Id("clip"), new ScrollToOptions { Top = 40 }), true, "scroll above");

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int k = 0; k < 100; k++)
        {
            p.Layout.IntersectionUnchanged(t, ref stamp);
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }
}

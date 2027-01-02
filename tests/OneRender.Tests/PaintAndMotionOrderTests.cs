using OneRender.Image;
using OneRender.Interaction;
using OneRender.Painting;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

public class PaintAndMotionOrderTests
{
    private static (int, int, int) Pixel(InteractivePage page, int x, int y)
    {
        var list = new DisplayList();
        page.Page.Paint(list);
        byte[] pixels = DisplayListRasterizer.Render(list, 100, 100).Pixels;
        int at = ((y * 100) + x) * 4;
        return (pixels[at], pixels[at + 1], pixels[at + 2]);
    }

    private static (InteractivePage, MutableDocument) Mutable(string html)
    {
        MutableDocument md = MutableDocument.Parse(html);
        var page = InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 100, ViewportHeight = 100, AnimationTime = 0 });
        page.Advance(0);
        return (page, md);
    }

    // CSS2 sections 9.2.1.1 and 9.4.3: the block moves with the inline box it splits, and paints at that box's z-index.
    [Fact]
    public void ABlockInAPositionedInlinePaintsAtItsZIndexAndFollowsAChangeOfIt()
    {
        (InteractivePage page, MutableDocument md) = Mutable("<!doctype html><style>body{margin:0}div{width:100px;height:100px}</style>"
            + "<div style='position:relative;z-index:1;background:red'></div><span id=s style='position:relative;z-index:2;top:-100px'>"
            + "<div style='background:lime'></div></span>");
        Assert.Equal((0, 255, 0), Pixel(page, 50, 50));
        md.GetElementById("s").SetAttribute("style", "position:relative;z-index:0;top:-100px");
        page.Flush();
        Assert.Equal((255, 0, 0), Pixel(page, 50, 50));
    }

    // The absolute box hangs in the first column; the positioned inline before it in the document stands in a later one.
    [Fact]
    public void AnAbsoluteBoxOfAMulticolumnContainerPaintsOverContentThatComesBeforeItInLaterColumns()
    {
        var page = Ix.Page("<!doctype html><style>body{margin:0;font:20px/20px sans-serif}</style>"
            + "<div style='columns:2;column-gap:0;column-fill:auto;width:100px;height:40px;position:relative'><div style='height:40px'></div>"
            + "<div><span style='position:relative'><span style='display:inline-block;width:40px;height:20px;background:red'></span></span></div>"
            + "<div style='position:absolute;left:0;top:0;width:100px;height:40px;background:blue'></div></div>", 100, 100);
        Assert.Equal((0, 0, 255), Pixel(page, 60, 10));
    }

    // A script puts an absolute box into a table ahead of its sticky header, where the table wraps it in anonymous boxes.
    [Fact]
    public void AStickyHeaderPaintsOverAnAbsoluteBoxPutIntoTheTableBeforeIt()
    {
        (InteractivePage page, MutableDocument md) = Mutable("<!doctype html><style>body{margin:0}table{border-spacing:0}td{padding:0;width:50px;height:50px}"
            + "thead{position:sticky;top:0;background:lime}</style><table id=t><thead id=h><tr><td></table>");
        MutableNode box = md.CreateElement("div");
        box.SetAttribute("style", "position:absolute;left:0;top:0;width:50px;height:50px;background:blue");
        md.GetElementById("t").InsertBefore(box, md.GetElementById("h"));
        page.Flush();
        Assert.Equal((0, 255, 0), Pixel(page, 10, 10));
    }

    // CSS Transforms 1: a transform extends the scrollable overflow, also once a transition has brought it back.
    [Fact]
    public void AFinishedTransformTransitionLeavesTheScrollableOverflowOfItsEnd()
    {
        const string moved = "position:absolute;top:0;width:10px;height:100px;transition:transform 100ms linear;transform:";
        (InteractivePage page, MutableDocument md) = Mutable("<!doctype html><style>body{margin:0}</style><div id=c style='position:relative;width:100px;height:100px;overflow:hidden'>"
            + "<div id=m style='" + moved + "translateY(100px)'></div></div>");
        MutableNode clip = md.GetElementById("c");
        Assert.Equal(200, page.Layout.ScrollHeight(clip));
        md.GetElementById("m").SetAttribute("style", moved + "translateY(0px)");
        page.Advance(16);
        page.Advance(60);
        page.Advance(500);
        page.Advance(600);
        Assert.Equal(100, page.Layout.ScrollHeight(clip));
    }

    // CSS UI 4: an animation's background does not take a widget's native look away.
    [Fact]
    public void AnAnimatedBackgroundLeavesATextFieldsNativeLook()
    {
        const string head = "<!doctype html><style>body{margin:0}input{display:block;width:80px;height:30px}@keyframes a{to{background-color:red}}</style>";
        (InteractivePage plain, _) = Mutable(head + "<input>");
        (InteractivePage animated, _) = Mutable(head + "<input style='animation:1000s steps(2,start) a'>");
        animated.Advance(16);
        Assert.Equal(Pixel(plain, 40, 15), Pixel(animated, 40, 15));
        Assert.Equal(Pixel(plain, 40, 1), Pixel(animated, 40, 1));
    }

    // CSS Grid 2 section 7.2: the two sizes of minmax() combine each on its own.
    [Fact]
    public void TheMinimumOfATrackInterpolatesWhileItsMaximumCannot()
    {
        (InteractivePage page, MutableDocument md) = Mutable("<!doctype html><div id=g style='grid-template-columns:minmax(20px,2fr);"
            + "animation:10s -4s linear paused a'></div><style>@keyframes a{from{grid-template-columns:minmax(20px,2fr)}to{grid-template-columns:minmax(30px,auto)}}</style>");
        page.Advance(16);
        Assert.Equal("minmax(24px, 2fr)", page.GetAnimatedComputedValue(md.GetElementById("g"), "grid-template-columns"));
    }

    // The same for composition: the minimums add while the maximum takes the added one.
    [Fact]
    public void TheMinimumOfATrackAddsWhileItsMaximumCannot()
    {
        (InteractivePage page, MutableDocument md) = Mutable("<!doctype html><div id=g style='grid-template-columns:minmax(10px,2fr);"
            + "animation:10s -5s linear paused a;animation-composition:add'></div>"
            + "<style>@keyframes a{from,to{grid-template-columns:minmax(30px,auto)}}</style>");
        page.Advance(16);
        Assert.Equal("minmax(40px, auto)", page.GetAnimatedComputedValue(md.GetElementById("g"), "grid-template-columns"));
    }
}

using OneRender.Image;
using OneRender.Interaction;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>
/// CSS Writing Modes 4 section 8: the viewport takes the body's writing mode, so the inline and block axes the root's
/// <c>scroll-snap-type</c> and a snap area's <c>scroll-snap-align</c> name are those of the body (CSS Scroll Snap 1 sections 4.1 and 5.1).
/// </summary>
public class ScrollSnapFlowTests
{
    [Fact]
    public void TheViewportsSnapAxesFollowTheBodysWritingMode()
    {
        var md = MutableDocument.Parse("<!DOCTYPE html><html style='scroll-snap-type:inline mandatory'><body style='margin:0;writing-mode:vertical-lr;width:3000px;height:8000px'>"
            + "<div style='position:absolute;left:100px;top:2000px;width:500px;height:100px;scroll-snap-align:none end'></div>");
        InteractivePage page = InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 400 });

        page.ScrollViewport(new ScrollToOptions { Left = 200, Top = 1800 });

        MutableNode root = md.DocumentElement;
        Assert.Equal((200d, 2100d - page.Layout.ClientHeight(root)), (page.Layout.ScrollLeft(root), page.Layout.ScrollTop(root)));
    }

    [Fact]
    public void AnArrowKeyLeavesASnapPositionThatFellBetweenTwoPixels()
    {
        var md = MutableDocument.Parse("<!DOCTYPE html><body style='margin:0'><div id=s tabindex=0 style='width:300px;height:100px;overflow:auto;scroll-snap-type:x mandatory;white-space:nowrap;font-size:0'>"
            + "<div style='display:inline-block;width:400px;height:1px'></div><div id=a style='display:inline-block;width:201px;height:1px;scroll-snap-align:center'></div>"
            + "<div style='display:inline-block;width:404px;height:1px'></div><div style='display:inline-block;width:201px;height:1px;scroll-snap-align:center'></div>"
            + "<div style='display:inline-block;width:400px;height:1px'></div></div>");
        InteractivePage page = InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 400 });
        MutableNode s = md.GetElementById("s");
        page.Focus(s);
        var snapped = new List<string?>();
        page.Events.AddEventListener(EventTarget.Of(Ix.Id(page, "s")), "scrollsnapchange", e => snapped.Add(((SnapEvent)e).SnapTargetInline.GetAttribute("id")));
        page.ScrollTo(s, new ScrollToOptions { Left = 2000 });
        Assert.Equal(956d, page.Layout.ScrollLeft(s));

        page.HandleKey(new KeyInput { Down = true, Key = "ArrowLeft" });
        for (int t = 1; t <= 120; t++)
        {
            page.Advance(t * 16);
        }

        Assert.Equal(351d, page.Layout.ScrollLeft(s));
        Assert.Equal("a", snapped[^1]);
    }
}

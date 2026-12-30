using OneRender.Image;
using OneRender.Interaction;
using Xunit;

namespace OneRender.Tests;

/// <summary>The initial containing block of a box with a default anchor (CSS Anchor Positioning 1 §2.4), as Chrome sizes it.</summary>
public class AnchorRootScrollableTests
{
    [Theory]
    // The root element's margin box counts, in both axes.
    [InlineData("html{width:700px;height:600px;margin:0 0 300px 50px}", "", 350, 100, 400, 800)]
    // Overflow from below the root element does not (the viewport here loses 15px to each scrollbar).
    [InlineData("body{height:100px}", "<div style='width:900px;height:900px'></div>", 300, 100, 185, 385)]
    public void ItHoldsTheRootElementsMarginBox(string css, string body, double x, double y, double width, double height)
    {
        string html = "<!DOCTYPE html><html><head><style>body{margin:0}#a{anchor-name:--a;margin-left:200px;width:100px;height:100px}"
            + "#t{position:absolute;position-anchor:--a;position-area:bottom right;width:100%;height:100%}" + css
            + "</style></head><body><div id=a></div>" + body + "<div id=t></div></body></html>";
        InteractivePage p = InteractivePage.Create(html, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 500, ViewportHeight = 500, AnimationTime = 0 });
        p.Advance(0);
        var r = p.Layout.GetBoundingClientRect(Ix.Id(p, "t"));
        Assert.Equal((x, y, width, height), (r.X, r.Y, r.Width, r.Height));
    }

    // Chrome 156: an element in the top layer has no offsetParent, so its offsets count from the initial containing block.
    [Fact]
    public void APopoverInsideAPopoverCountsItsOffsetsFromThePage()
    {
        string html = "<!DOCTYPE html><html><head><style>body{margin:0}[popover]{margin:0;position:absolute;left:100px;top:100px}"
            + "#q{left:200px;top:200px}</style></head><body><div id=p popover=manual><div style='position:relative'><div id=q popover=manual>x</div></div></div></body></html>";
        InteractivePage p = InteractivePage.Create(html, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 500, ViewportHeight = 500, AnimationTime = 0 });
        p.Advance(0);
        p.ShowPopover(Ix.Id(p, "p"));
        p.ShowPopover(Ix.Id(p, "q"));
        p.Advance(16);
        var q = Ix.Id(p, "q");
        Assert.True(p.Layout.OffsetParent(q).IsNull);
        Assert.Equal((200, 200), (p.Layout.OffsetLeft(q), p.Layout.OffsetTop(q)));
    }
}

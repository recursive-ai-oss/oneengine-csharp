using OneRender.Image;
using OneRender.Interaction;
using Xunit;

namespace OneRender.Tests;

/// <summary>A page whose lines run upward starts at its bottom edge, so the viewport scrolls toward negative positions (CSSOM View section 6).</summary>
public class ViewportUpwardScrollTests
{
    [Theory]
    [InlineData("vertical-rl;direction:rtl")]
    [InlineData("vertical-lr;direction:rtl")]
    [InlineData("sideways-lr")]
    public void TheViewportScrollsUp(string mode)
    {
        InteractivePage p = InteractivePage.Create(
            "<!DOCTYPE html><html style='writing-mode:" + mode + "'><body style='margin:0'><div id=a style='width:100px;height:900px'></div></body></html>",
            new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 800, ViewportHeight = 600 });
        p.Advance(0);
        var root = p.Page.Document.DocumentElement;
        double start = p.Layout.GetBoundingClientRect(Ix.Id(p, "a")).Y;
        Assert.Equal(-300, start);
        p.ScrollTo(root, new ScrollToOptions { Top = -100 });
        p.Advance(16);
        Assert.Equal(-200, p.Layout.GetBoundingClientRect(Ix.Id(p, "a")).Y);
        p.ScrollTo(root, new ScrollToOptions { Top = 100 });
        p.Advance(32);
        Assert.Equal(start, p.Layout.GetBoundingClientRect(Ix.Id(p, "a")).Y);
    }
}

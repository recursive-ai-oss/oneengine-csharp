using OneRender.Image;
using OneRender.Interaction;
using OneRender.TestSupport;
using Xunit;

namespace OneRender.Tests;

/// <summary>An inside image marker takes its place in the line (CSS Lists 3 section 3.1).</summary>
public class ImageMarkerLineTests
{
    private const string Picture = "data:image/svg+xml,<svg xmlns='http://www.w3.org/2000/svg' width='100' height='50'/>";

    private static InteractivePage Page(string body)
    {
        var images = new ImageStore(_ => null);
        return InteractivePage.Create("<!doctype html><style>body{margin:0;font:16px Liberation Sans}ul{margin:0;padding:0}"
            + "li{list-style:inside url(\"" + Picture + "\")}</style>" + body,
            new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300, Images = images, Replaced = images });
    }

    [Fact]
    public void TheLineMakesRoomForTheImage()
    {
        InteractivePage p = Page("<ul><li id=a><span id=t>x</span></li><li id=b></li></ul>");
        Assert.Equal(107, p.Layout.GetBoundingClientRect(Ix.Id(p, "t")).X);
        Assert.Equal(54, p.Layout.GetBoundingClientRect(Ix.Id(p, "a")).Height);
        Assert.Equal(54, p.Layout.GetBoundingClientRect(Ix.Id(p, "b")).Height);
    }

    [Fact]
    public void ARestyleThatDropsTheImageShrinksTheLine()
    {
        InteractivePage p = Page("<style>.n{list-style-image:none}</style><ul><li id=a>x</li></ul>");
        Assert.Equal(54, p.Layout.GetBoundingClientRect(Ix.Id(p, "a")).Height);
        p.SetAttribute(Ix.Id(p, "a"), "class", "n");
        Assert.Equal(18, p.Layout.GetBoundingClientRect(Ix.Id(p, "a")).Height);
    }
}

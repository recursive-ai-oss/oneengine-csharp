using OneRender.Image;
using OneRender.Interaction;
using OneRender.Tests.Support;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>The scroll size of a box that does not scroll is measured from its content; a later read sees every change since.</summary>
public class ScrollSizeReuseTests
{
    [Fact]
    public void AScrollSizeReadAgainFollowsLayoutAndStyleChanges()
    {
        MutableDocument md = MutableDocument.Parse(
            "<!DOCTYPE html><body style='margin:0'><div id=a style='width:100px;height:50px'><div id=b style='width:150px;height:80px'></div></div>");
        InteractivePage p = InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 800, ViewportHeight = 600 });
        MutableNode a = md.GetElementById("a"), b = md.GetElementById("b");
        (int, int) Size() => (p.Layout.ScrollWidth(a), p.Layout.ScrollHeight(a));

        Assert.Equal((150, 80), Size());
        Assert.Equal((150, 80), Size());
        b.SetAttribute("style", "width:220px;height:90px");
        Assert.Equal((220, 90), Size());
        b.SetAttribute("style", "width:220px;height:90px;position:fixed");
        Assert.Equal((100, 50), Size());
        b.SetAttribute("style", "width:120px;height:60px");
        Assert.Equal((120, 60), Size());
        b.Remove();
        Assert.Equal((100, 50), Size());
    }
}

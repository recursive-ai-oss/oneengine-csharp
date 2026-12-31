using OneRender.Image;
using OneRender.Interaction;
using Xunit;

namespace OneRender.Tests;

/// <summary>Where a box is with no transform applied (CSSOM View, the x and y of an image).</summary>
public class BorderBoxIgnoringTransformsTests
{
    [Fact]
    public void TransformsAreLeftOutAndScrollingIsNot()
    {
        InteractivePage page = InteractivePage.Create(
            "<!DOCTYPE html><style>body{margin:0}#s{width:100px;height:100px;overflow:auto;transform:translate(40px,40px)}#b{margin-top:30px;width:10px;height:10px;transform:scale(5)}#t{height:500px}</style>"
            + "<div id=s><div id=b></div><div id=t></div></div>",
            new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300 });
        var box = page.Page.Document.GetElementById("b");
        Assert.Equal((0, 30, 10), (page.Layout.GetBorderBoxIgnoringTransforms(box).X, page.Layout.GetBorderBoxIgnoringTransforms(box).Y, page.Layout.GetBorderBoxIgnoringTransforms(box).Width));
        page.ScrollTo(page.Page.Document.GetElementById("s"), new ScrollToOptions { Top = 20, Behavior = ScrollBehavior.Instant });
        Assert.Equal(10, page.Layout.GetBorderBoxIgnoringTransforms(box).Y);
    }
}

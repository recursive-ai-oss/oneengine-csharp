using OneRender.Image;
using OneRender.Interaction;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>Root-relative units under <c>zoom</c> (CSS Viewport 1): the root's zoom is not applied a second time.</summary>
public sealed class ZoomRootUnitTests
{
    [Theory]
    [InlineData("em")]
    [InlineData("rem")]
    public void ARootRelativeLengthIsScaledOnce(string unit)
    {
        var md = MutableDocument.Parse("<!DOCTYPE html><style>:root{font-size:10px;zoom:2}</style><body><div id=d style='width:1" + unit + ";height:1" + unit + "'></div>");
        InteractivePage p = InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 800, ViewportHeight = 600 });
        Assert.Equal(20, p.Layout.GetBoundingClientRect(md.Root.QuerySelector("#d")).Height);
    }
}

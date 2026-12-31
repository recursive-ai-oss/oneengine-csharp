using OneRender.Image;
using OneRender.Interaction;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>
/// CSSOM View section 6 and CSS Overflow 3 section 2.2: the scrolling area of a box that does not scroll still reaches only away from
/// its scroll origin, so overflow past the origin's side does not widen it.
/// </summary>
public class ScrollWidthOriginTests
{
    [Theory]
    [InlineData("direction:ltr", 216)]
    [InlineData("direction:rtl", 204)]
    [InlineData("writing-mode:vertical-rl", 204)]
    [InlineData("writing-mode:vertical-rl;direction:rtl", 204)]
    [InlineData("writing-mode:vertical-lr;direction:rtl", 216)]
    [InlineData("display:flex;flex-direction:row-reverse", 196)]
    [InlineData("display:flex;flex-direction:row-reverse;direction:rtl", 184)]
    public void ContentPastTheOriginDoesNotWidenTheBox(string flow, int width)
    {
        var md = MutableDocument.Parse("<!DOCTYPE html><body style='margin:0'><div id=w style='width:80px;height:80px;padding:1px 4px 8px 16px;border:solid;border-width:1px 50px 40px 4px;"
            + flow + "'><div style='margin:-100px;height:300px;width:300px'></div></div>");
        InteractivePage page = InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 400 });

        Assert.Equal(width, page.Layout.ScrollWidth(md.GetElementById("w")));
    }
}

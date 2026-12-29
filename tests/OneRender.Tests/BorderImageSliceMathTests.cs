using OneRender.Image;
using OneRender.Interaction;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>A math function in border-image-slice that takes a length only to choose a percentage (CSS Values 4, sign()).</summary>
public class BorderImageSliceMathTests
{
    [Fact]
    public void APercentageChosenByTheSignOfALengthIsAPercentage()
    {
        var md = MutableDocument.Parse("<!DOCTYPE html><div id=t style=\"border-image-slice: calc(sign(20rem - 20px) * 180%)\"></div>");
        InteractivePage page = InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300 });
        page.Flush();
        Assert.Equal("180%", page.GetResolvedValue(md.GetElementById("t"), "border-image-slice"));
    }
}

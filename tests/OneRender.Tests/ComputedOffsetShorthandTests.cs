using OneRender.Image;
using OneRender.Interaction;
using RecursiveAI.OneHtml.Mutation;
using Xunit;
namespace OneRender.Tests;

/// <summary>getComputedStyle of the offset shorthand (Motion Path 1 section 2.7).</summary>
public class ComputedOffsetShorthandTests
{
    [Theory]
    [InlineData("path('M0 0H 200') 500px auto", "path('M0 0H 200') 500px auto 0deg")]
    [InlineData("path('M0 0H 200') 0deg", "path('M0 0H 200') 0deg")]
    [InlineData("none", "normal")]
    public void AComputedAutoRotationIsWrittenWithItsAngle(string written, string computed)
    {
        var md = MutableDocument.Parse("<!DOCTYPE html><div id=t></div>");
        md.GetElementById("t").SetAttribute("style", "offset: " + written);
        var page = InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300 });
        page.Flush();
        Assert.Equal(computed, page.GetResolvedValue(md.GetElementById("t"), "offset"));
    }
}

using OneRender.Interaction;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>A math function that comes to infinity is clamped to a very large value (CSS Values 4 section 10.9).</summary>
public class InfiniteValueTests
{
    [Theory]
    [InlineData("animation-duration", "calc(infinity * 1s)", "33554428s")]
    [InlineData("animation-duration", "calc(NaN * 1s)", "0s")]
    [InlineData("transition-delay", "calc(-infinity * 1s)", "-33554428s")]
    [InlineData("scale", "calc(infinity)", "33554428")]
    [InlineData("scale", "calc(infinity * 100%)", "33554428")]
    public void AnInfiniteResultIsLargeAndFinite(string property, string value, string expected)
    {
        var md = MutableDocument.Parse("<!DOCTYPE html><div id=t style='" + property + ":" + value + "'></div>");
        var page = InteractivePage.Create(md, StructuralEditEqualityTests.Options());
        page.Flush();
        Assert.Equal(expected, page.GetResolvedValue(md.GetElementById("t"), property));
    }
}

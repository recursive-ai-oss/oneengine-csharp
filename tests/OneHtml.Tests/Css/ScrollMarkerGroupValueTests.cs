using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Css;

/// <summary>CSS Overflow 5 section 3.2, <c>scroll-marker-group: none | [ before | after ] [ links | tabs ]?</c>.</summary>
public class ScrollMarkerGroupValueTests
{
    [Theory]
    [InlineData("none", "none")]
    [InlineData("before", "before links")]
    [InlineData("after", "after links")]
    [InlineData("before links", "before links")]
    [InlineData("after tabs", "after tabs")]
    [InlineData("links after", "none")]
    [InlineData("tabs before", "none")]
    [InlineData("tabs", "none")]
    public void TheModeFollowsThePlacementAndDefaultsToLinks(string specified, string computed)
    {
        Document doc = Document.Parse($"<div id=t style='scroll-marker-group: {specified}'></div>");
        Assert.Equal(computed, DocumentStyles.Create(doc, new StyleContext(), new StyleSourceOptions()).GetStyle(doc.GetElementById("t")).GetComputedValue("scroll-marker-group"));
    }
}

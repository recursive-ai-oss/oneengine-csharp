using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Css;

/// <summary>Math functions over viewport units in media queries, typed arithmetic included (CSS Values 4 section 10).</summary>
public class MediaViewportMathTests
{
    [Theory]
    [InlineData("(height: calc(50vw * 10vh / 0.3125em * 10px / 100vh))", true)]
    [InlineData("(width: calc(8000vh * 1vw / 1em * 8px / 40vh))", true)]
    [InlineData("(min-width: calc(8000vh * 1vw / 1em * 8px / 40vh + 1px))", false)]
    [InlineData("(width: calc(infinity * 1px))", false)]
    [InlineData("(height: calc(-infinity * 1px))", false)]
    [InlineData("(width: calc(infinity * 1vw))", false)]
    public void AQueryIsWorkedOutAgainstTheViewport(string query, bool matches) =>
        Assert.Equal(matches, MediaQueryList.Parse(query).Matches(MediaFeatures.Default with { Width = 100, Height = 10 }));
}

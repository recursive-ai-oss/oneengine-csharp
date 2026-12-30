using RecursiveAI.OneHtml.Css;
using Xunit;

namespace OneRender.Tests;

/// <summary>Where <c>sibling-index()</c> and <c>sibling-count()</c> are valid (CSS Values 5, tree-counting functions).</summary>
public class TreeCountingValidityTests
{
    [Theory]
    [InlineData("left", "calc(1px * sibling-index())", true)]
    [InlineData("left", "calc(1px * sibling-index(100px))", false)]
    [InlineData("left", "calc(1px * sibling-index(1))", false)]
    [InlineData("left", "calc(10 * sibling-index())", false)]
    [InlineData("z-index", "sibling-count()", true)]
    [InlineData("z-index", "sibling-count(1)", false)]
    [InlineData("z-index", "sibling-index(100px)", false)]
    [InlineData("scale", "calc-mix(1 0%, 5 * sibling-index() 0%)", true)]
    [InlineData("transition-timing-function", "steps(sibling-index(), jump-none)", true)]
    public void SupportsKnowsTheArguments(string property, string value, bool valid) =>
        Assert.Equal(valid, DeclarationSupport.IsSupported(property, CssTree.ParseComponentValueList(value).Values));
}

using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

public class GridFlexValueTextTests
{
    [Theory]
    [InlineData("flex-grow", "23.4e5", "2340000")]
    [InlineData("flex-shrink", "1E-2", "0.01")]
    public void Numbers_written_with_an_exponent_are_serialized_in_decimal(string property, string css, string expected) =>
        Assert.Equal(expected, SpecifiedValueText.Serialize(property, CssTree.ParseComponentValueList(css).Values));

    [Theory]
    [InlineData("flex-line-count:calc(NaN)", "flex-line-count", "1")]
    [InlineData("flex-flow:column;flex-flow:balance", "flex-direction", "row")]
    [InlineData("flex-flow:wrap;flex-flow:column", "flex-wrap", "nowrap")]
    [InlineData("grid-template-columns:subgrid repeat(auto-fill, [])", "grid-template-columns", "subgrid repeat(auto-fill, [])")]
    [InlineData("grid-template-columns:subgrid [a] repeat(2, [b] [])", "grid-template-columns", "subgrid [a] repeat(2, [b] [])")]
    public void Computed_value(string declarations, string property, string expected)
    {
        DocumentStyles styles = CascadeTests.Styles("<!doctype html><div id=t style=\"" + declarations + "\"></div>");
        Assert.Equal(expected, styles.GetStyle(styles.Document.GetElementById("t")).GetComputedValue(property));
    }

    [Theory]
    [InlineData("flex-line-count", "0")]
    [InlineData("grid-template-areas", "'$'")]
    [InlineData("grid-template-areas", "'a b$'")]
    public void Invalid_values_are_not_supported(string property, string value) =>
        Assert.False(DeclarationSupport.IsSupported(property, CssTree.ParseComponentValueList(value).Values));
}

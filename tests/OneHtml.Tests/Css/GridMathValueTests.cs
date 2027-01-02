using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Css;

/// <summary>Computed grid values that came from math functions (CSS Values 4 section 10.9), and the subgrid line name list.</summary>
public class GridMathValueTests
{
    private static string Supported(string condition)
    {
        Document doc = Document.Parse("<!DOCTYPE html><style>@supports " + condition + "{#t{z-index:1}}</style><div id=t></div>");
        DocumentStyles styles = DocumentStyles.Create(doc, new StyleContext(), new StyleSourceOptions());
        return styles.GetStyle(doc.GetElementById("t")!).GetComputedValue("z-index");
    }

    private static string Computed(string property, string value)
    {
        Document doc = Document.Parse("<!DOCTYPE html><div id=t style='font-size:40px;" + property + ":" + value + "'></div>");
        DocumentStyles styles = DocumentStyles.Create(doc, new StyleContext(), new StyleSourceOptions());
        return styles.GetStyle(doc.GetElementById("t")!).GetComputedValue(property);
    }

    [Theory]
    [InlineData("grid-row-start", "calc(1.1) -a-", "1 -a-")]
    [InlineData("grid-row-start", "span calc(-1)", "span 1")]
    [InlineData("grid-column-end", "-2 -a-", "-2 -a-")]
    [InlineData("grid-auto-columns", "calc(10px - 0.5em)", "0px")]
    [InlineData("grid-auto-rows", "minmax(calc(10px - 0.5em), max-content)", "minmax(0px, max-content)")]
    [InlineData("grid-auto-rows", "fit-content(calc(10px - 0.5em))", "fit-content(0px)")]
    public void AMathResultIsBroughtIntoRange(string property, string value, string expected) => Assert.Equal(expected, Computed(property, value));

    [Theory]
    [InlineData("subgrid [a] repeat(auto-fill, [b]) [c] repeat(2, [d])", "1")]
    [InlineData("subgrid", "1")]
    [InlineData("subgrid repeat(auto-fill, [a]) repeat(auto-fill, [b])", "auto")]
    public void ASubgridNameListRepeatsToFillOnce(string value, string expected) => Assert.Equal(expected, Supported("(grid-template-rows: " + value + ")"));
}

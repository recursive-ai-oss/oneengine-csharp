using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>A math function for an integer, and the &lt;ratio&gt; of a media query (CSS Values 4 sections 5.8 and 10.9).</summary>
public class IntegerAndRatioTests
{
    private static string Read(string css, string property)
    {
        Document doc = Document.Parse("<!doctype html><style>" + css + "</style><div id=t></div>");
        return DocumentStyles.Create(doc).GetStyle(doc.GetElementById("t")).GetComputedValue(property);
    }

    [Theory]
    [InlineData("calc(2.5 / 2)", "1")]
    [InlineData("calc(3 / 2)", "2")]
    [InlineData("calc(-3 / 2)", "-1")]
    [InlineData("calc(-3.5 / 2)", "-2")]
    public void Z_index_rounds_halves_up(string value, string expected) => Assert.Equal(expected, Read("#t{z-index:" + value + "}", "z-index"));

    [Theory]
    [InlineData("max-aspect-ratio: 0/0")]
    [InlineData("min-aspect-ratio: calc(59/79)")]
    [InlineData("aspect-ratio > calc(sign(17px - 1rem) * 59) / calc(79 * sign(17px - 1rem))")]
    public void A_ratio_takes_math_functions_and_zero_over_zero_is_infinite(string feature) =>
        Assert.Equal("7px", Read("@media (" + feature + "){#t{margin-left:7px}}", "margin-left"));
}

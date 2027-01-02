using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Css;

/// <summary>Infinite and not-a-number constants in computed values (CSS Values 4 section 10.9), and the identifiers that spell the same.</summary>
public class ClampConstantsTests
{
    private static string Computed(string property, string value)
    {
        Document doc = Document.Parse("<!DOCTYPE html><div id=t style='" + property + ":" + value + "'></div>");
        DocumentStyles styles = DocumentStyles.Create(doc, new StyleContext(), new StyleSourceOptions());
        return styles.GetStyle(doc.GetElementById("t")!).GetComputedValue(property);
    }

    [Theory]
    [InlineData("font-family", "infinity")]
    [InlineData("font-family", "infinity-sans")]
    [InlineData("font-family", "NaN")]
    [InlineData("animation-name", "NaN")]
    [InlineData("animation-name", "infinity")]
    [InlineData("grid-area", "infinity")]
    [InlineData("view-transition-name", "infinity")]
    [InlineData("counter-reset", "NaN 1")]
    public void AnIdentifierIsKept(string property, string value) => Assert.StartsWith(value, Computed(property, value), System.StringComparison.Ordinal);

    [Theory]
    [InlineData("width", "calc(NaN * 1px)", "0px")]
    [InlineData("width", "calc(infinity * 1px)", "3.35544e+07px")]
    [InlineData("animation-duration", "calc(NaN * 1s)", "0s")]
    [InlineData("z-index", "calc(infinity)", "2147483647")]
    // Not a constant: a math function for an integer rounds (CSS Values 4 section 10.9).
    [InlineData("reading-order", "calc(34.5)", "35")]
    public void AConstantIsClamped(string property, string value, string expected) => Assert.Equal(expected, Computed(property, value));
}

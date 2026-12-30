using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Css;

/// <summary>Computed values of registered transform functions: absolute lengths and resolved math (Properties and Values API 1 section 2.4).</summary>
public class RegisteredTransformTests
{
    [Theory]
    [InlineData("<transform-function>", "translateX(2px)", "translateX(2px)")]
    [InlineData("<transform-function>", "translateX(10em)", "translateX(100px)")]
    [InlineData("<transform-function>", "translateX(calc(11em + 10%))", "translateX(calc(10% + 110px))")]
    [InlineData("<transform-function>+", "translateX(10%) scale(2)", "translateX(10%) scale(2)")]
    [InlineData("<transform-list>", "scale(calc(2 + 1)) translateX(calc(3px + 1px))", "scale(3) translateX(4px)")]
    [InlineData("<transform-list>", "rotate(calc(20deg * 2)) translate(1em, 0)", "rotate(40deg) translate(10px, 0)")]
    [InlineData("<transform-function>", "translateX(calc(infinity * 1px))", "translateX(33554400px)")]
    [InlineData("<transform-function>", "translateX(calc(-infinity * 1px))", "translateX(-33554400px)")]
    [InlineData("<transform-function>", "translateX(calc(NaN * 1px))", "translateX(0px)")]
    [InlineData("<transform-function>", "translateX(1e38px)", "translateX(33554400px)")]
    [InlineData("<transform-function>", "translateX(calc(infinity * 1%))", "translateX(33554400%)")]
    [InlineData("<transform-function>", "scale(calc(1 / 0))", "scale(33554400)")]
    [InlineData("<transform-function>", "rotate(calc(NaN * 1deg))", "rotate(0deg)")]
    public void TheFunctionsAreComputed(string syntax, string value, string expected)
    {
        Document doc = Document.Parse("<!DOCTYPE html><style>@property --x{syntax:'" + syntax
            + "';inherits:false;initial-value:scale(1)}</style><div id=t style='font-size:10px;--x:" + value + "'></div>");
        DocumentStyles styles = DocumentStyles.Create(doc, new StyleContext(), new StyleSourceOptions());
        Assert.Equal(expected, styles.GetStyle(doc.GetElementById("t")!).GetComputedValue("--x"));
    }
}

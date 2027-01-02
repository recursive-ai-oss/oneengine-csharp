using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

public class IntegerMathTests
{
    // CSS Values 4 section 10.12: a math function where an integer is wanted is rounded at computed-value time.
    [Theory]
    [InlineData("initial-letter", "initial-letter: 1.23 calc(45.6)", "1.23 46")]
    [InlineData("--n", "--n: calc(2.4)", "2")]
    [InlineData("--n", "--n: calc(2.5)", "3")]
    public void AMathFunctionRounds(string property, string declaration, string expected)
    {
        Document doc = Document.Parse(System.Text.Encoding.UTF8.GetBytes($"<!doctype html><style>@property --n {{ syntax: '<integer>'; inherits: false; initial-value: 0 }}</style><div id=a style='{declaration}'></div>"));
        ComputedStyle s = DocumentStyles.Create(doc).GetStyle(doc.GetElementById("a"));
        Assert.Equal(expected, property[0] == '-' ? s.GetPropertyValue(property) : s.GetComputedValue(property));
    }
}

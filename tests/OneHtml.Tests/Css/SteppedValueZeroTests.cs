using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Css;

/// <summary>Signed zeroes and infinities of round() and mod() (CSS Values 4 section 10.4), read through a division.</summary>
public class SteppedValueZeroTests
{
    [Theory]
    [InlineData("clamp(-1, 1 / sign(mod(-1, -1)), 1)", "-1")]
    [InlineData("clamp(-1, 1 / sign(mod(1, -1)), 1)", "-1")]
    [InlineData("clamp(-1, 1 / sign(mod(-1, 1)), 1)", "1")]
    [InlineData("clamp(-1, 1 / sign(rem(-1, 1)), 1)", "-1")]
    [InlineData("clamp(-1, 1 / sign(round(-1, 10)), 1)", "-1")]
    [InlineData("clamp(-1, 1 / sign(round(down, 1, 10)), 1)", "1")]
    [InlineData("round(infinity, 5)", "2147483647")]
    [InlineData("round(down, -infinity, 5)", "-2147483648")]
    public void TheResultKeepsItsSign(string value, string expected)
    {
        Document doc = Document.Parse("<!DOCTYPE html><div id=t style='z-index:" + value + "'></div>");
        DocumentStyles styles = DocumentStyles.Create(doc, new StyleContext(), new StyleSourceOptions());
        Assert.Equal(expected, styles.GetStyle(doc.GetElementById("t")!).GetComputedValue("z-index"));
    }
}

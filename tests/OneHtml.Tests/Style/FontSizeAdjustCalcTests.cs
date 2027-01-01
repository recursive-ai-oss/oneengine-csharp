using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

public class FontSizeAdjustCalcTests
{
    // CSS Values 4 section 10.12: a math function outside the range of its property is clamped to it, not invalid.
    [Theory]
    [InlineData("cap-height calc(-0.5)", "cap-height 0")]
    [InlineData("calc(-0.5)", "0")]
    [InlineData("CAP-HEIGHT calc(0.5 + 1)", "cap-height 1.5")]
    [InlineData("ch-width min(-1, 2)", "ch-width 0")]
    public void ACalculatedValueIsClampedToTheRange(string value, string expected)
    {
        DocumentStyles s = CascadeTests.Styles("<div id=a style='font-size-adjust:" + value + "'></div>");
        Assert.Equal(expected, s.GetStyle(s.Document.GetElementById("a")).GetComputedValue("font-size-adjust"));
    }
}

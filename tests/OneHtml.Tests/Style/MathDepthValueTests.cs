using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Dom;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

public class MathDepthValueTests
{
    [Theory]
    [InlineData("math-depth: add(1)", "3", 71)]
    [InlineData("math-depth: 4", "4", 50.41)]
    [InlineData("math-depth: auto-add", "2", 100)]
    [InlineData("math-depth: inherit", "2", 100)]
    public void MathSizeFollowsTheChangeOfDepth(string style, string depth, double px)
    {
        Document document = Document.Parse("<!doctype html><div style='math-depth: 2; font-size: 100px'><p id=x style='font-size: math; " + style + "'>a</p></div>");
        ComputedStyle computed = DocumentStyles.Create(document, new StyleContext()).GetStyle(document.GetElementById("x"));
        Assert.Equal(depth, computed.GetComputedValue("math-depth"));
        Assert.Equal(px, computed.FontSizePx, 6);
    }
}

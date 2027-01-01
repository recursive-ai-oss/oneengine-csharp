using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Css;

/// <summary>A range media feature may begin with a math function (Media Queries 4 section 2.4.3).</summary>
public class MediaRangeMathTests
{
    [Theory]
    [InlineData("(calc(10px + 10em) < width)", "1")]
    [InlineData("(calc(10px + 10em) < width < max(30px, 100em))", "1")]
    [InlineData("(calc(100px * 100) < width)", "auto")]
    [InlineData("(min(1px, 2px) >= width)", "auto")]
    public void TheQueryIsEvaluated(string query, string expected)
    {
        Document doc = Document.Parse("<!DOCTYPE html><style>@media " + query + "{#t{z-index:1}}</style><div id=t></div>");
        DocumentStyles styles = DocumentStyles.Create(doc, new StyleContext(), new StyleSourceOptions());
        Assert.Equal(expected, styles.GetStyle(doc.GetElementById("t")!).GetComputedValue("z-index"));
    }
}

using RecursiveAI.OneHtml;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Selectors;

// CSS Syntax 3: the end of the input closes an open string, block or function.
public class UnclosedAtEndTests
{
    [Theory]
    [InlineData("meta[charset=\"utf-8\"")]
    [InlineData("meta[charset=\"utf-8")]
    [InlineData("meta[charset='utf-8")]
    [InlineData("meta:not([class]")]
    [InlineData("meta:not([class")]
    public void AnOpenEndIsClosed(string selector)
    {
        Document d = Document.Parse("<meta charset=utf-8>");
        Assert.False(d.Root.QuerySelector(selector).IsNull);
    }
}

using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Css;

public class FlexShorthandTests
{
    // CSS Values 5, tree-counting functions: sibling-index() is not a substitution function, so the shorthand divides as written.
    [Fact]
    public void A_tree_counting_factor_divides_the_shorthand()
    {
        ShorthandExpansion e = Shorthands.Expand("flex", CssTree.ParseComponentValueList("sign(1em - 1px) sibling-index()").Values);
        Assert.Equal(ShorthandStatus.Expanded, e.Status);
    }
}

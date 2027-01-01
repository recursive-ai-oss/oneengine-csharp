using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Css;

/// <summary>A named argument of a custom function call needs a value (CSS Mixins 1).</summary>
public class DashedFunctionNamedArgumentTests
{
    [Theory]
    [InlineData("--func(--a:)", false)]
    [InlineData("--func( --a : )", false)]
    [InlineData("--func(10px, --a:)", false)]
    [InlineData("--func(--a:, 10px)", false)]
    [InlineData("--func(--a: 10px)", true)]
    [InlineData("--func(50px --a:)", true)]
    [InlineData("--func({--a:})", true)]
    [InlineData("--func(--a)", true)]
    public void TheDeclarationIsValidOrNot(string value, bool valid) =>
        Assert.Equal(valid, VarSubstitution.IsValidSyntax(CssTree.ParseComponentValueList(value).Values));
}

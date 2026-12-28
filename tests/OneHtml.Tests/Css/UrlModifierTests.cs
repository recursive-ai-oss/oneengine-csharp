using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Css;

public class UrlModifierTests
{
    private static ComponentValueList Value(string css) => CssTree.ParseComponentValueList(css).Values;

    [Theory]
    [InlineData("url(\"a.png\")", true)]
    [InlineData("url(\"a.png\" cross-origin(anonymous) integrity(\"\") referrer-policy(no-referrer))", true)]
    [InlineData("image-set(url(\"a.png\" cross-origin(use-credentials)) 1x)", true)]
    [InlineData("url(\"a.png\" cross-origin())", false)]
    [InlineData("url(\"a.png\" cross-origin(anonymous,))", false)]
    [InlineData("url(\"a.png\" cross-origin(anonymous) cross-origin(anonymous))", false)]
    [InlineData("url(\"a.png\" integrity(sha384-foobar))", false)]
    [InlineData("url(\"a.png\" referrer-policy(origin same-origin))", false)]
    [InlineData("url(\"a.png\" foobar(baz))", false)]
    public void DeclarationsWithMalformedModifiersAreNotSupported(string value, bool valid) =>
        Assert.Equal(valid, DeclarationSupport.IsSupported("background-image", Value(value)));

    [Fact]
    public void ModifiersSerializeInCanonicalOrder() =>
        Assert.Equal(
            "url(\"a.png\" cross-origin(anonymous) integrity(\"x\") referrer-policy(origin))",
            SpecifiedValueText.Serialize("background-image", Value("url(\"a.png\" referrer-policy(origin) integrity(\"x\") cross-origin(anonymous))")));

    [Theory]
    [InlineData("@import url(\"a.css\" cross-origin(anonymous));", "a.css")]
    [InlineData("@import url(\"a.css\" cross-origin(anonymous) cross-origin(anonymous));", null)]
    public void AnImportWithMalformedModifiersNamesNothing(string css, string? url)
    {
        CssNode[] rules = [.. Stylesheet.Parse(css, cancellationToken: TestContext.Current.CancellationToken).Rules];
        Assert.Equal(url, rules[0].AsImport()!.Value.Url);
    }
}

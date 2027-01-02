using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Css;

/// <summary>Values with arbitrary substitution functions that are refused when parsed (CSS Values 5).</summary>
public class SubstitutionSyntaxTests
{
    [Theory]
    [InlineData("color", "var(--x) { }", false)]
    [InlineData("color", "{ } var(--x)", false)]
    [InlineData("color", "{ var(--x) } a", false)]
    [InlineData("color", "a { var(--x) }", false)]
    [InlineData("margin", "var(--x) {}", false)]
    [InlineData("color", "{var(--x)}", true)]
    [InlineData("color", " { var(--x) } ", true)]
    [InlineData("color", "attr(", false)]
    [InlineData("color", "attr(data-c type(<color>))", true)]
    [InlineData("--x", "var(--y) { }", true)]
    public void DeclarationIsSupportedOrNot(string property, string value, bool supported) =>
        Assert.Equal(supported, DeclarationSupport.IsSupported(property, CssTree.ParseComponentValueList(value).Values));

    [Fact]
    public void TheCascadeDropsABlockBesideVar()
    {
        Document doc = Document.Parse("<!DOCTYPE html><style>#t{z-index:1;z-index:var(--x) {}}</style><div id=t></div>");
        DocumentStyles styles = DocumentStyles.Create(doc, new StyleContext(), new StyleSourceOptions());
        Assert.Equal("1", styles.GetStyle(doc.GetElementById("t")!).GetComputedValue("z-index"));
    }
}

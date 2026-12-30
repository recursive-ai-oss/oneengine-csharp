using System.Linq;
using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Css;

/// <summary>An <c>@layer</c> rule with an invalid name is ignored whole (CSS Cascade 5 section 6.4.1).</summary>
public class LayerNameTests
{
    [Theory]
    [InlineData("@layer a{p{color:red}}", true)]
    [InlineData("@layer a.b{p{color:red}}", true)]
    [InlineData("@layer {p{color:red}}", true)]
    [InlineData("@layer 123{p{color:red}}", false)]
    [InlineData("@layer a.123{p{color:red}}", false)]
    [InlineData("@layer -{p{color:red}}", false)]
    [InlineData("@layer a . b{p{color:red}}", false)]
    [InlineData("@layer a, b{p{color:red}}", false)]
    [InlineData("@layer initial{p{color:red}}", false)]
    public void ABlockAppliesOnlyWithAValidName(string css, bool applies)
    {
        Document doc = Document.Parse("<!DOCTYPE html><style>" + css + "</style><p id=t></p>");
        DocumentStyles styles = DocumentStyles.Create(doc, new StyleContext(), new StyleSourceOptions());
        Assert.Equal(applies ? "rgb(255, 0, 0)" : "rgb(0, 0, 0)", styles.GetStyle(doc.GetElementById("t")!).GetComputedValue("color"));
    }

    [Theory]
    [InlineData("@layer a, b.c ,d;", true)]
    [InlineData("@layer;", false)]
    [InlineData("@layer a,;", false)]
    [InlineData("@layer A . A;", false)]
    [InlineData("@layer a b;", false)]
    public void AStatementNamesLayers(string css, bool valid) =>
        Assert.Equal(valid, CssTree.ParseStylesheet(css).Nodes.First().AsLayer()!.Value.IsValid);
}

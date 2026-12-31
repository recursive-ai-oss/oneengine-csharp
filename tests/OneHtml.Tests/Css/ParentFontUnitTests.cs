using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Css;

/// <summary>Font-relative units in <c>font-*</c> properties are of the parent's font (CSS Values 4 section 6.1.1).</summary>
public class ParentFontUnitTests
{
    private const string Page = "<!DOCTYPE html><div id=p style='font-size:10px'><div id=t style='font-size:100px;DECL'><span id=c></span></div></div>";

    private static string Computed(string declarations, string property, string id = "t")
    {
        Document doc = Document.Parse(Page.Replace("DECL", declarations, System.StringComparison.Ordinal));
        DocumentStyles styles = DocumentStyles.Create(doc, new StyleContext(), new StyleSourceOptions());
        return styles.GetStyle(doc.GetElementById(id)!).GetComputedValue(property);
    }

    [Theory]
    [InlineData("font-weight:calc(1em / 1px)", "font-weight", "10")]
    [InlineData("font-size-adjust:calc(1em / 1px)", "font-size-adjust", "10")]
    [InlineData("font-style:oblique calc(1em / 1px * 1deg)", "font-style", "oblique 10deg")]
    [InlineData("font-width:calc(1em / 1px * 1%)", "font-width", "10%")]
    [InlineData("font-feature-settings:&quot;swsh&quot; calc(1em / 1px)", "font-feature-settings", "\"swsh\" 10")]
    [InlineData("font-variation-settings:&quot;xhgt&quot; calc(1em / 1px)", "font-variation-settings", "\"xhgt\" 10")]
    public void TheyReadTheParentsFont(string declaration, string property, string expected)
    {
        Assert.Equal(expected, Computed(declaration, property));
        Assert.Equal(expected, Computed(declaration, property, "c"));
    }

    [Fact]
    public void TheRootReadsTheInitialFont()
    {
        Document doc = Document.Parse("<!DOCTYPE html><html style='font-size:40px;font-weight:calc(1em / 1px)'></html>");
        DocumentStyles styles = DocumentStyles.Create(doc, new StyleContext(), new StyleSourceOptions());
        Assert.Equal("16", styles.GetStyle(doc.DocumentElement!).GetComputedValue("font-weight"));
    }

    [Fact]
    public void OneRuleUnderParentsOfDifferentSizesReadsEach()
    {
        Document doc = Document.Parse("<!DOCTYPE html><style>b{font-weight:calc(1em / 1px)}</style>"
            + "<div style='font-size:10px'><b id=a></b></div><div style='font-size:20px'><b id=b></b><b id=c></b></div><div style='font-size:10px'><b id=d></b></div>");
        DocumentStyles styles = DocumentStyles.Create(doc, new StyleContext(), new StyleSourceOptions());
        string Weight(string id) => styles.GetStyle(doc.GetElementById(id)!).GetComputedValue("font-weight");
        Assert.Equal(("10", "20", "20", "10"), (Weight("a"), Weight("b"), Weight("c"), Weight("d")));
    }
}

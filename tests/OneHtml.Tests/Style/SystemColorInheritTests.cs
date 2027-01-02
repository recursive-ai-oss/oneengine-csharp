using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>A system color computes to the color of the element's own scheme (CSS Color 4 section 14), which is what a child inherits.</summary>
public class SystemColorInheritTests
{
    [Theory]
    [InlineData("color")]
    [InlineData("background-color")]
    [InlineData("border-top-color")]
    [InlineData("outline-color")]
    [InlineData("box-shadow")]
    [InlineData("text-shadow")]
    [InlineData("fill")]
    [InlineData("caret-color")]
    public void An_inherited_system_color_keeps_the_parents_scheme(string property)
    {
        string value = property.EndsWith("shadow", System.StringComparison.Ordinal) ? "2px 2px Canvas" : "Canvas";
        Document doc = Document.Parse("<!doctype html><style>#p{color-scheme:light;" + property + ":" + value + "}#c,#o{color-scheme:dark}#c{" + property
            + ":inherit}#o{" + property + ":" + value + "}</style><div id=p><div id=c></div><div id=o></div></div>");
        DocumentStyles styles = DocumentStyles.Create(doc);
        string Read(string id) => styles.GetStyle(doc.GetElementById(id)).GetComputedValue(property);

        Assert.Equal(Read("p"), Read("c"));
        Assert.NotEqual(Read("o"), Read("c"));
    }
}

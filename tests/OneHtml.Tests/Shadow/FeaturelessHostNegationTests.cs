using System.Linq;
using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Shadow;

// Selectors 4, featureless elements: which negations can match a shadow host from inside its shadow tree.
public class FeaturelessHostNegationTests
{
    [Theory]
    [InlineData(":not(:not(:host))", true)]
    [InlineData(":not(.foo:host)", false)]
    [InlineData(":not(:host > .foo)", false)]
    [InlineData(":not(.foo:host, :host)", false)]
    [InlineData(":not(:host(.foo))", true)]
    [InlineData(":not(div, :not(:host))", true)]
    [InlineData(":is(.foo:host, :host)", true)]
    public void A_negation_matches_the_host_only_when_its_argument_can_be_asked_of_it(string selector, bool matches)
    {
        Document doc = Document.Parse("<!doctype html><div id=h><template shadowrootmode=open><style>" + selector + " p{color:rgb(1, 2, 3)}</style><p id=p>x</p></template></div>");
        DocumentStyles styles = DocumentStyles.Create(doc);
        styles.ComputeAll();
        Node p = doc.GetElementById("h")!.ShadowRoot.Descendants.First(n => n.LocalName == "p");
        Assert.Equal(matches, styles.GetStyle(p).GetPropertyValue("color") == "rgb(1, 2, 3)");
    }
}

using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Css;

/// <summary>named-feature() and at-rule() in @supports (CSS Conditional Rules 5).</summary>
public class SupportsFeatureTests
{
    [Theory]
    [InlineData("named-feature(anchor-position-follows-transforms)", "1")]
    [InlineData("named-feature( anchor-position-follows-transforms )", "1")]
    [InlineData("named-feature(single-axis-scroll-container)", "1")]
    [InlineData("named-feature(unknown-feature)", "auto")]
    [InlineData("named-feature(anchor-position-follows-transforms bar)", "auto")]
    [InlineData("at-rule(@swash)", "1")]
    [InlineData("at-rule(@charset)", "auto")]
    public void TheConditionHoldsOrNot(string condition, string expected)
    {
        Document doc = Document.Parse("<!DOCTYPE html><style>@supports " + condition + "{#t{z-index:1}}</style><div id=t></div>");
        DocumentStyles styles = DocumentStyles.Create(doc, new StyleContext(), new StyleSourceOptions());
        Assert.Equal(expected, styles.GetStyle(doc.GetElementById("t")!).GetComputedValue("z-index"));
    }
}

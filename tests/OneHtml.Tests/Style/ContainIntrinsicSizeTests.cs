using System.Linq;
using System.Text;
using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary><c>contain-intrinsic-size</c> (CSS Sizing 4 section 6.1): one or two parts of <c>auto? [ none | &lt;length&gt; ]</c>.</summary>
public class ContainIntrinsicSizeTests
{
    [Theory]
    [InlineData("1px 7px", "1px", "7px")]
    [InlineData("auto 1px", "auto 1px", "auto 1px")]
    [InlineData("auto 3px auto 4px", "auto 3px", "auto 4px")]
    [InlineData("auto none", "auto none", "auto none")]
    [InlineData("none auto 5px", "none", "auto 5px")]
    public void The_shorthand_sets_both_longhands(string value, string width, string height)
    {
        Document doc = Document.Parse(Encoding.UTF8.GetBytes($"<!doctype html><div id=t style=\"contain-intrinsic-size: {value}\"></div>"));
        ComputedStyle style = DocumentStyles.Create(doc, StyleContext.Default).GetStyle(doc.GetElementById("t"));
        Assert.Equal(width, style.GetComputedValue("contain-intrinsic-width"));
        Assert.Equal(height, style.GetComputedValue("contain-intrinsic-height"));
    }

    [Theory]
    [InlineData("auto")]
    [InlineData("1px auto")]
    [InlineData("auto auto 1px")]
    [InlineData("-1px")]
    [InlineData("1px 2px 3px")]
    public void A_value_outside_the_grammar_is_invalid(string value) => Assert.False(SupportsCondition.Parse($"contain-intrinsic-size: {value}").Evaluate());
}

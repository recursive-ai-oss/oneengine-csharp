using System.Text;
using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>Anchor centering with an overflow position, the legacy <c>ruby-overhang: none</c> and the newer <c>self-x-start</c> area names.</summary>
public class AnchorAndRubyValueTests
{
    private static ComputedStyle Style(string html)
    {
        Document doc = Document.Parse(Encoding.UTF8.GetBytes("<!doctype html>" + html));
        return DocumentStyles.Create(doc, StyleContext.Default).GetStyle(doc.GetElementById("t"));
    }

    [Theory]
    [InlineData("align-self", "safe anchor-center", "safe anchor-center")]
    [InlineData("justify-self", "unsafe anchor-center", "unsafe anchor-center")]
    [InlineData("ruby-overhang", "none", "spaces")]
    [InlineData("position-area", "self-x-start self-y-end", "self-x-start self-y-end")]
    public void A_value_is_kept_by_the_cascade(string property, string value, string computed)
    {
        Assert.Equal(computed, Style($"<div id=t style=\"{property}: {value}\"></div>").GetComputedValue(property));
        Assert.True(SupportsCondition.Parse($"{property}: {value}").Evaluate());
    }
}

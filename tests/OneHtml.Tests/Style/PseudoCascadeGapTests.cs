using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>Highlight inheritance across shadow trees and the longhands of <c>vertical-align</c>.</summary>
public class PseudoCascadeGapTests
{
    // CSS Pseudo-Elements 4 section 3.3 with CSS Scoping 1 section 2.2: a highlight inherits along the flat tree.
    [Fact]
    public void A_highlight_reaches_into_a_shadow_tree_and_through_a_slot()
    {
        Document d = Document.Parse(
            "<style>#host::selection{background:rgb(1,2,3)}</style><div id=host><template shadowrootmode=open>" +
            "<style>slot::selection{color:rgb(4,5,6)}</style><span>s</span><slot></slot></template><b id=slotted>b</b></div>");
        DocumentStyles styles = DocumentStyles.Create(d);
        Node span = d.GetElementById("host").ShadowRoot.FirstChild.NextSibling;
        Assert.Equal("span", span.LocalName);

        Assert.Equal("rgb(1,2,3)", styles.GetHighlightStyle(span, "::selection").GetPropertyValue("background-color"));
        ComputedStyle slotted = styles.GetHighlightStyle(d.GetElementById("slotted"), "::selection");
        Assert.Equal("rgb(1,2,3)", slotted.GetPropertyValue("background-color"));
        Assert.Equal("rgb(4,5,6)", slotted.GetPropertyValue("color"));
    }

    // CSS Inline 3 section 4: vertical-align is a shorthand of alignment-baseline, baseline-shift and baseline-source.
    [Theory]
    [InlineData("vertical-align:-3px", "baseline", "-3px")]
    [InlineData("vertical-align:12%", "baseline", "12%")]
    [InlineData("vertical-align:super", "baseline", "super")]
    [InlineData("vertical-align:text-bottom", "text-bottom", "0")]
    [InlineData("vertical-align:first middle 2px", "middle", "2px")]
    [InlineData("baseline-shift:5px;vertical-align:middle", "middle", "0")]
    [InlineData("vertical-align:middle;baseline-shift:5px", "middle", "5px")]
    public void Vertical_align_sets_its_longhands(string css, string alignment, string shift)
    {
        Document d = Document.Parse("<span id=s style='" + css + "'>x</span>");
        ComputedStyle style = DocumentStyles.Create(d).GetStyle(d.GetElementById("s"));

        Assert.Equal(alignment, style.GetPropertyValue("alignment-baseline"));
        Assert.Equal(shift, style.GetPropertyValue("baseline-shift"));
    }
}

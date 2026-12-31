using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Dom;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>The style read for a pseudo-element no rule gives a box (CSSOM section 7.2).</summary>
public class UnstyledPseudoStyleTests
{
    [Theory]
    [InlineData(PseudoElementKind.Before)]
    [InlineData(PseudoElementKind.After)]
    [InlineData(PseudoElementKind.Backdrop)]
    [InlineData(PseudoElementKind.Marker)]
    [InlineData(PseudoElementKind.FirstLine)]
    [InlineData(PseudoElementKind.FirstLetter)]
    public void It_inherits_from_the_element_and_stands_for_no_box(PseudoElementKind kind)
    {
        Document doc = Document.Parse("<!doctype html><p id=p style='color:red;width:9px'>x</p>");
        DocumentStyles styles = DocumentStyles.Create(doc);
        Node p = doc.GetElementById("p");
        Assert.Null(styles.GetPseudoStyle(p, kind));
        ComputedStyle read = styles.GetPseudoStyleToRead(p, kind)!;
        Assert.Equal("rgb(255, 0, 0)", read.GetComputedValue("color"));
        Assert.Equal("auto", read.GetComputedValue("width"));
        Assert.Same(read, styles.GetPseudoStyleToRead(p, kind));
        Assert.Null(styles.GetPseudoStyle(p, kind));
    }

    [Theory]
    [InlineData("@container (min-width:300px){div::before{content:'b'}}")]
    [InlineData(".other::before{content:'b'}")]
    [InlineData("div:hover::before{content:'b'}")]
    public void A_rule_that_does_not_match_leaves_the_unstyled_style(string rule)
    {
        Document doc = Document.Parse("<!doctype html><style>main{container-type:size;width:200px;color:red}" + rule + "</style><main><div id=p>x</div></main>");
        DocumentStyles styles = DocumentStyles.Create(doc);
        ComputedStyle? read = styles.GetPseudoStyleToRead(doc.GetElementById("p"), PseudoElementKind.Before);
        Assert.Equal("rgb(255, 0, 0)", read?.GetComputedValue("color"));
    }

    [Fact]
    public void A_search_result_highlight_reads_the_rules_that_are_not_for_the_current_one()
    {
        Document doc = Document.Parse("<!doctype html><style>p::search-text{color:lime} p::search-text:current{color:red}</style><p id=p>x</p>");
        ComputedStyle read = DocumentStyles.Create(doc).GetHighlightStyle(doc.GetElementById("p"), "::search-text")!;
        Assert.Equal("rgb(0, 255, 0)", read.GetComputedValue("color"));
    }
}

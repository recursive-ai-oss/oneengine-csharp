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
}

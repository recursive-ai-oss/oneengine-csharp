using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Dom;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>The <c>marker</c> shorthand (SVG 2).</summary>
public sealed class SvgShorthandTests
{
    [Fact]
    public void Marker_sets_the_three_marker_properties()
    {
        Document doc = Document.Parse("<!DOCTYPE html><style>path { marker: url(#m) } rect { marker: none }</style><svg><path id=p /></svg>");
        DocumentStyles styles = DocumentStyles.Create(doc);
        ComputedStyle style = styles.GetStyle(doc.GetElementById("p"));
        Assert.Equal("url(#m)", style.GetComputedValue("marker-start"));
        Assert.Equal("url(#m)", style.GetComputedValue("marker-mid"));
        Assert.Equal("url(#m)", style.GetComputedValue("marker-end"));
    }
}

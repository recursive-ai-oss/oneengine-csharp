using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>Sheets share their equal class, id and type selectors, and what a sheet declares for itself stays its own.</summary>
public class SharedSelectorTests
{
    [Fact]
    public void A_default_namespace_of_one_sheet_does_not_narrow_the_same_selector_of_another()
    {
        Document doc = Document.Parse(
            "<style>.x { color: red } rect { width: 1px }</style>" +
            "<style>@namespace url(http://www.w3.org/1999/xhtml); .x { height: 2px } rect { height: 3px }</style>" +
            "<div class=x></div><svg><rect class=x></rect></svg>");
        DocumentStyles styles = DocumentStyles.Create(doc);

        ComputedStyle div = styles.GetStyle(doc.Root.QuerySelector("div"));
        ComputedStyle rect = styles.GetStyle(doc.Root.QuerySelector("rect"));

        Assert.Equal("rgb(255, 0, 0)", div.GetComputedValue("color"));
        Assert.Equal("2px", div.GetComputedValue("height"));
        Assert.Equal("rgb(255, 0, 0)", rect.GetComputedValue("color"));
        Assert.Equal("1px", rect.GetComputedValue("width"));
        Assert.Equal("auto", rect.GetComputedValue("height"));
    }
}

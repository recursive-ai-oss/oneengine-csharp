using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>SVG names with capitals are found by type selectors of an HTML document in any case, as browsers do.</summary>
public class SvgCamelCaseSelectorTests
{
    private const string Page = "<!DOCTYPE html><style>foreignobject{outline-width:7px;outline-style:solid}</style>"
        + "<svg><filter id=f><feImage id=i></feImage></filter><foreignObject id=o></foreignObject></svg>";

    [Theory]
    [InlineData("#f feimage")]
    [InlineData("#f feImage")]
    [InlineData("FEIMAGE")]
    [InlineData("filter > feimage")]
    public void A_selector_finds_the_element(string selector)
    {
        MutableDocument d = MutableDocument.Parse(Page);
        Assert.Equal(d.GetElementById("i"), d.Root.QuerySelector(selector));
        Assert.Single(d.Root.QuerySelectorAll(selector));
        Assert.True(d.GetElementById("i").Matches(selector.Replace("#f ", string.Empty).Replace("filter > ", string.Empty)));
    }

    [Fact]
    public void A_style_sheet_rule_applies_and_other_names_and_XML_documents_keep_their_case()
    {
        Document parsed = Document.Parse(Page);
        Assert.Equal("7px", DocumentStyles.Create(parsed).GetStyle(parsed.GetElementById("o")).GetPropertyValue("outline-width"));

        MutableDocument d = MutableDocument.Parse("<!DOCTYPE html><svg></svg>");
        MutableNode svg = d.Root.QuerySelector("svg");
        svg.AppendChild(d.CreateElementNS("http://www.w3.org/2000/svg", "ownName"));
        Assert.True(d.Root.QuerySelector("ownname").IsNull);
        MutableDocument xml = MutableDocument.ParseXml("<svg xmlns='http://www.w3.org/2000/svg'><feImage/></svg>", "image/svg+xml");
        Assert.True(xml.Root.QuerySelector("feimage").IsNull);
    }
}

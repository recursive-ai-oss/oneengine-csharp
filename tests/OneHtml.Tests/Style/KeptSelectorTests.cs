using System.Linq;
using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>A user sheet handed to many documents keeps the selectors it parsed for the first.</summary>
public class KeptSelectorTests
{
    private static readonly string[] Ids = ["p", "b", "r", "d"];

    [Fact]
    public void The_next_document_takes_the_parsed_selectors_and_styles_the_same()
    {
        Stylesheet sheet = Stylesheet.Parse(
            "@namespace s url(http://www.w3.org/2000/svg); p { color: red; & > b { color: lime } } s|rect { color: blue } div:is(.a, .b) { color: teal } ::bogus { color: red }");
        string Styles()
        {
            Document d = Document.Parse("<p id=p>x<b id=b>y</b></p><svg><rect id=r /></svg><div class=b id=d>z</div>");
            DocumentStyles styles = DocumentStyles.Create(d, StyleContext.Default, new StyleSourceOptions { UserSheets = [sheet] });
            return string.Join("|", Ids.Select(id => styles.GetStyle(d.GetElementById(id)).GetPropertyValue("color")));
        }

        string first = Styles();
        int kept = sheet.KeptSelectors.Count;

        Assert.Equal("red|lime|blue|teal", first);
        Assert.Equal(4, kept);
        Assert.Equal(first, Styles());
        Assert.Equal(kept, sheet.KeptSelectors.Count);
    }
}

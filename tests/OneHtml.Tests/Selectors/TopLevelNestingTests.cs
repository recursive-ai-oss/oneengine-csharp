using System.Linq;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Selectors;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Selectors;

/// <summary><c>&amp;</c> outside a style rule (CSS Nesting 1 section 3).</summary>
public class TopLevelNestingTests
{
    [Fact]
    public void Stands_for_the_scoping_element_in_a_query()
    {
        Document doc = Document.Parse("<!doctype html><div id=p><div class=m id=a><div class=m id=b></div></div></div>");
        Node p = doc.GetElementById("p");
        Assert.Equal(["a", "b"], p.QuerySelectorAll("& .m").Select(n => n.GetAttribute("id")));
        Assert.Equal(["a"], p.QuerySelectorAll("& > .m").Select(n => n.GetAttribute("id")));
        Assert.Equal("& > .m", SelectorList.Parse("& > .m").ToString());
    }

    [Theory]
    [InlineData("&{color:red} :where(&){color:lime}")]
    [InlineData(":root{color:lime} &{color:red}")]
    public void Adds_no_specificity_in_a_style_sheet(string css)
    {
        Document doc = Document.Parse("<!doctype html><style>" + css + "</style>");
        Assert.Equal("rgb(0, 255, 0)", DocumentStyles.Create(doc).GetStyle(doc.DocumentElement).GetComputedValue("color"));
    }
}

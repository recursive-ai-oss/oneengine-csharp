using OneRender.Image;
using OneRender.Interaction;
using OneRender.TestSupport;
using Xunit;

namespace OneRender.Tests;

/// <summary>Multicol 2 section 4.5: <c>columns</c> takes a column-height after a slash.</summary>
public class MulticolColumnsShorthandTests
{
    [Theory]
    [InlineData("2 / 40px")]
    [InlineData("var(--n) / 40px")]
    public void TheHeightAfterTheSlashSetsTheRows(string columns)
    {
        InteractivePage p = Ix.Page("<div id=m style='--n:2;columns:" + columns + ";width:100px;column-gap:0;row-gap:0'>"
            + "<div id=a style='height:160px'></div></div>", 800, 600);
        Assert.Equal(80, p.Layout.GetBoundingClientRect(Ix.Id(p, "m")).Height, 2);
    }
}

/// <summary>Multicol 2: the columns shorthand resets column-wrap, and its longhands compute to absolute lengths.</summary>
public class MulticolColumnsComputedTests
{
    private static RecursiveAI.OneHtml.Css.ComputedStyle Style(string css)
    {
        RecursiveAI.OneHtml.Document doc = RecursiveAI.OneHtml.Document.Parse("<style>#t{font-size:40px;" + css + "}</style><div id=t></div>");
        return OneRender.HtmlPage.CreateStyles(doc, new OneRender.HtmlPageOptions(FontProviders.CreateDefault()), default).GetStyle(doc.GetElementById("t"));
    }

    [Theory]
    [InlineData("columns:0.25em 2 / 2.5em", "columns", "10px 2 / 100px")]
    [InlineData("columns:auto / 2.5em", "columns", "auto / 100px")]
    [InlineData("column-width:calc(10px - 0.5em)", "column-width", "0px")]
    [InlineData("column-wrap:nowrap;columns:2", "column-wrap", "auto")]
    public void ComputedValues(string css, string property, string expected) => Assert.Equal(expected, Style(css).GetComputedValue(property));
}

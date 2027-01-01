using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Css;

/// <summary>A registered <c>&lt;url&gt;</c> computes to an absolute URL against the sheet that declared it.</summary>
public class RegisteredUrlTests
{
    [Theory]
    [InlineData("<url>", "url(foo.jpg)", "url(\"http://a.test/css/foo.jpg\")")]
    [InlineData("<url> | none", "url( \"foo.jpg\" )", "url( \"http://a.test/css/foo.jpg\" )")]
    [InlineData("<image>", "url('../x/foo.svg#f')", "url(\"http://a.test/x/foo.svg#f\")")]
    [InlineData("<url>+", "url(a.png) url(http://b.test/b.png)", "url(\"http://a.test/css/a.png\") url(http://b.test/b.png)")]
    [InlineData("<url>", "url(#part)", "url(#part)")]
    [InlineData("*", "url(foo.jpg)", "url(foo.jpg)")]
    public void AgainstTheDeclaringSheet(string syntax, string declared, string computed)
    {
        ComputedStyle style = Style(syntax, "#t { --u: " + declared + " }", "");
        Assert.Equal(computed, style.GetPropertyValue("--u"));
    }

    [Fact]
    public void VarCarriesTheAbsoluteAddressAndAReferenceKeepsTheSheetThatDeclaredIt()
    {
        // --u is declared in the linked sheet and used from the style attribute; --v is not registered and keeps its text.
        ComputedStyle style = Style("<url>", "#t { --u: url(foo.jpg); --v: url(foo.jpg) }", "background-image: var(--u); --w: var(--u); --x: var(--v)");
        Assert.Contains("http://a.test/css/foo.jpg", style.GetComputedValue("background-image"));
        Assert.Equal("url(\"http://a.test/css/foo.jpg\")", style.GetPropertyValue("--w"));
        Assert.Equal("url(foo.jpg)", style.GetPropertyValue("--x"));
    }

    private static ComputedStyle Style(string syntax, string sheet, string attribute)
    {
        Document document = Document.Parse("<!DOCTYPE html><style>@property --u { syntax: '" + syntax + "'; inherits: false"
            + (syntax == "*" ? "" : "; initial-value: url(data:,)") + " }</style><link rel=stylesheet href=../css/main.css><div id=t style='" + attribute.Replace("'", "&#39;") + "'></div>");
        var styles = DocumentStyles.Create(document, null, new StyleSourceOptions
        {
            BaseUrl = "http://a.test/doc/index.html",
            Resolver = url => url == "http://a.test/css/main.css" ? new StylesheetResource(sheet) : null,
        });
        return styles.GetStyle(document.GetElementById("t"));
    }
}

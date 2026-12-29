using System;
using System.Linq;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Selectors;

public class SelectorConformanceTests
{
    private static string Color(string css, string markup, string id = "t")
    {
        Document document = Document.Parse("<!doctype html><style>" + css + "</style><body>" + markup);
        return DocumentStyles.Create(document).GetStyle(document.GetElementById(id)).GetPropertyValue("color");
    }

    private const string Green = "green";

    [Theory]
    // Selectors 4 §5.3: a compound with no type selector has the default namespace.
    [InlineData(".c", false)]
    [InlineData("*|*.c", true)]
    [InlineData("*|*:is(.c)", true)]
    [InlineData("*|*:is(div.c)", false)]
    [InlineData("*|*:not(.other)", true)]
    public void ADefaultNamespaceAppliesToCompoundsWithoutAType(string selector, bool matches)
    {
        string color = Color("@namespace url(urn:other); " + selector + " { color: green }", "<p id=t class=c>x</p>");
        Assert.Equal(matches, color == Green);
    }

    [Theory]
    [InlineData("a:link { color: green }")]
    [InlineData(":any-link { color: green }")]
    public void AnSvgAnchorWithAnHrefIsALink(string css) => Assert.Equal(Green, Color(css, "<svg><a id=t href='#x'><text>x</text></a></svg>"));

    [Theory]
    [InlineData("<input id=t placeholder=''>", true)]
    [InlineData("<textarea id=t placeholder></textarea>", true)]
    [InlineData("<input id=t>", false)]
    public void AnEmptyPlaceholderIsStillShown(string markup, bool shown) =>
        Assert.Equal(shown, Color(":placeholder-shown { color: green }", markup) == Green);

    [Fact]
    public void ALanguageTagWithAnOverlongSubtagMatchesNoShorterRange() =>
        Assert.NotEqual(Green, Color(":lang(fr) { color: green }", "<p id=t lang=fr-ninechars>x</p>"));

    [Theory]
    [InlineData("::selection:hover", false)]
    [InlineData("::search-text:current", true)]
    [InlineData("::search-text:not(:current)", true)]
    [InlineData("::search-text:past", false)]
    [InlineData("::file-selector-button:is(:hover)", true)]
    [InlineData("::picker(select)::picker(select)", true)]
    [InlineData("::picker(select)::before", true)]
    [InlineData(":dir(lol)", true)]
    public void PseudoSelectorsParseAsTheSpecificationsSay(string selector, bool valid)
    {
        Document document = Document.Parse("<p>x</p>");
        Exception? error = Record.Exception(() => document.DocumentElement.QuerySelectorAll(selector).ToList());
        Assert.Equal(valid, error is null);
    }

    [Fact]
    public void APseudoElementOfThePickerStylesNothingOfTheSelect()
    {
        Document document = Document.Parse("<style>select::picker(select)::before { content: 'x' }</style><select id=s><option>a</select>");
        Assert.Null(DocumentStyles.Create(document).GetPseudoStyle(document.GetElementById("s"), PseudoElementKind.Before));
    }

    [Fact]
    public void TheNoNamespaceFormMatchesElementsWithoutANamespace()
    {
        MutableDocument document = MutableDocument.ParseXml("<r xmlns='urn:a'><e xmlns=''/><e/></r>");
        Assert.Single(document.DocumentElement.QuerySelectorAll("|e"));
    }

    [Fact]
    public void OfTypeTellsNamespacesApart()
    {
        MutableDocument document = MutableDocument.ParseXml("<r><e xmlns='urn:a'/><e xmlns='urn:b'/></r>");
        Assert.Equal(2, document.DocumentElement.QuerySelectorAll("*|e:first-of-type").Count);
    }
}

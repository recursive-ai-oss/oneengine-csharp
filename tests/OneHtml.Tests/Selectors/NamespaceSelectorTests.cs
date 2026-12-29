using System.Collections.Generic;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using RecursiveAI.OneHtml.Selectors;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Selectors;

/// <summary>Type selectors with <c>@namespace</c> (CSS Namespaces 3) over elements in a namespace and in none.</summary>
public class NamespaceSelectorTests
{
    [Theory]
    [InlineData("@namespace foo ''; t{color:red} foo|t{color:lime}", "none")]
    [InlineData("@namespace 'test'; |t{color:lime} t{color:red}", "none")]
    [InlineData("@namespace 'test'; t{color:lime} |t{color:red}", "test")]
    [InlineData("t{color:red} @namespace ''; t{color:red}", "none", "rgb(255, 0, 0)")]
    [InlineData("@namespace ''; t{color:lime}", "none")]
    [InlineData("t{color:lime} ", "test")]
    public void A_type_selector_reads_the_namespace(string css, string which, string expected = "rgb(0, 255, 0)")
    {
        string xml = "<html xmlns='http://www.w3.org/1999/xhtml'><head><style>" + css.Replace("'", "&apos;") + "</style></head><body><t xmlns='"
            + (which == "none" ? "" : which) + "'>x</t></body></html>";
        Document doc = MutableDocument.ParseXml(xml).Snapshot().Document;
        Node t = default;
        foreach (Node n in doc.DocumentElement.Descendants)
        {
            if (n.Kind == NodeKind.Element && n.LocalName == "t")
            {
                t = n;
            }
        }

        Assert.Equal(expected, DocumentStyles.Create(doc).GetStyle(t).GetComputedValue("color"));
    }

    [Theory]
    [InlineData("*|e", false, "e")]
    [InlineData("*|e", true, "*|e")]
    [InlineData("*|*", false, "*")]
    [InlineData("*|*", true, "*|*")]
    [InlineData("*|*.c", false, ".c")]
    [InlineData("*|*.c", true, "*|*.c")]
    [InlineData("*.c", true, ".c")]
    [InlineData("ns|e", true, "ns|e")]
    [InlineData("same|e.c", true, "e.c")]
    [InlineData("same|*", true, "*")]
    public void A_type_selector_is_written_for_the_namespaces_declared(string selector, bool withDefault, string expected)
    {
        var namespaces = new Dictionary<string, string> { ["ns"] = "urn:other", ["same"] = "urn:default" };
        if (withDefault)
        {
            namespaces[""] = "urn:default";
        }

        Assert.True(SelectorList.TryParse(selector, out SelectorList? list, new SelectorParseOptions { Namespaces = namespaces }));
        Assert.Equal(expected, list!.ToString());
    }
}

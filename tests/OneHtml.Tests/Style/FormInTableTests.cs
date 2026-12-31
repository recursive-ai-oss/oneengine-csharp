using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>HTML Rendering "Tables": a form that is a child of a table part is hidden in HTML documents and shown in XML ones.</summary>
public class FormInTableTests
{
    private static string Display(Document doc) => DocumentStyles.Create(doc).GetStyle(doc.GetElementById("f")).GetComputedValue("display");

    [Fact]
    public void It_is_hidden_in_an_HTML_document() =>
        Assert.Equal("none", Display(Document.Parse("<!doctype html><table><form id='f'></form></table>")));

    [Theory]
    [InlineData("table")]
    [InlineData("tr")]
    public void It_is_shown_in_an_XHTML_document(string part)
    {
        MutableDocument md = MutableDocument.ParseXml($"<html xmlns='http://www.w3.org/1999/xhtml'><body><{part}><form id='f'/></{part}></body></html>", "application/xhtml+xml");
        Assert.Equal("block", Display(md.Snapshot().Document));
    }
}

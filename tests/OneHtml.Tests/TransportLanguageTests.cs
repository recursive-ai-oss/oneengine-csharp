using System.Text;
using RecursiveAI.OneHtml.Mutation;
using RecursiveAI.OneHtml.Parsing;
using Xunit;

namespace RecursiveAI.OneHtml.Tests;

/// <summary>A document built by a parser that was told the transport's <c>Content-Language</c> (HTML, the <c>lang</c> attribute).</summary>
public class TransportLanguageTests
{
    private const string Xhtml = "<html xmlns='http://www.w3.org/1999/xhtml'><body><p>x</p></body></html>";

    private static bool IsFrench(MutableDocument document) => document.Snapshot().Document.Root.QuerySelector("p:lang(fr)") is { IsNull: false };

    [Fact]
    public void XmlTakesIt()
    {
        Assert.True(IsFrench(MutableDocument.ParseXml(Xhtml, "application/xhtml+xml", null, " fr ")));
        Assert.False(IsFrench(MutableDocument.ParseXml(Xhtml, "application/xhtml+xml", null, "fr, de")));
        Assert.False(IsFrench(MutableDocument.ParseXml(Xhtml, "application/xhtml+xml")));
    }

    [Fact]
    public void TheSteppingXmlParserTakesIt()
    {
        var parser = new XmlDocumentParser(Xhtml, "application/xhtml+xml", null, "fr");
        while (parser.ParseToNextScript(out _))
        {
        }

        Assert.True(IsFrench(parser.Document));
    }

    [Fact]
    public void TheIncrementalParserTakesIt()
    {
        var parser = new IncrementalParser(new IncrementalParserOptions { ContentLanguage = "fr" });
        parser.Feed("<p>x</p>");
        parser.End();
        parser.Document.Commit();

        Assert.True(IsFrench(parser.Document));
    }
}

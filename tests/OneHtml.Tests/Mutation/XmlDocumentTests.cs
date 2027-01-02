using System.Collections.Generic;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests;

public class XmlDocumentTests
{
    [Fact]
    public void TheParserStopsAtEachScriptAndObserversSeeTheRestArrive()
    {
        var parser = new XmlDocumentParser(
            "<html xmlns='http://www.w3.org/1999/xhtml'><body><script id='s1'>a</script><div id='a'><p>text</p></div><script id='s2'/></body></html>",
            "application/xhtml+xml");
        MutableDocument d = parser.Document;

        Assert.True(parser.ParseToNextScript(out MutableNode script));
        Assert.Equal("s1", script.GetAttribute("id"));
        Assert.Equal("a", script.TextContent);
        Assert.True(d.GetElementById("a").IsNull);
        Assert.Equal(2, parser.OpenElements.Count);

        var records = new List<MutationRecord>();
        var observer = new MutationObserver((list, _) => records.AddRange(list));
        observer.Observe(d.Root, new() { Subtree = true, ChildList = true });

        Assert.True(parser.ParseToNextScript(out script));
        Assert.Equal("s2", script.GetAttribute("id"));
        records.AddRange(observer.TakeRecords());
        Assert.Equal("div p #text script", string.Join(" ", records.ConvertAll(r => r.AddedNodes[0].NodeName.ToLowerInvariant())));

        Assert.False(parser.ParseToNextScript(out script));
        Assert.True(script.IsNull);
        Assert.Null(parser.Error);
    }

    [Fact]
    public void TheStepParserCreatesCustomElementsForTheirTokens()
    {
        var parser = new XmlDocumentParser(
            "<h:html xmlns:h='http://www.w3.org/1999/xhtml' xmlns='http://www.w3.org/1999/xhtml'><div is='x-early' id='e'/><script/><div is='x-div' id='d'/><x-own id='o' a='1'/><h:x-own id='p'/></h:html>",
            "application/xhtml+xml");
        MutableDocument d = parser.Document;
        _ = d.CustomElements;
        Assert.True(parser.ParseToNextScript(out _));
        var early = new Mutation.CustomElementTests.Def("x-early", "div");
        var div = new Mutation.CustomElementTests.Def("x-div", "div");
        var own = new Mutation.CustomElementTests.Def("x-own", observed: ["a"]);
        d.CustomElements.Define(early);
        d.CustomElements.Define(div);
        d.CustomElements.Define(own);
        Assert.False(parser.ParseToNextScript(out _));
        Assert.Null(parser.Error);
        Assert.Equal(CustomElementState.Custom, d.CeStateOf(d.GetElementById("e")));
        Assert.Equal(CustomElementState.Custom, d.CeStateOf(d.GetElementById("d")));
        Assert.Equal(CustomElementState.Custom, d.CeStateOf(d.GetElementById("o")));
        Assert.Equal(CustomElementState.Custom, d.CeStateOf(d.GetElementById("p")));
        Assert.Equal("h", d.GetElementById("p").Prefix);
        Assert.Equal("1", d.GetElementById("o").GetAttribute("a"));
    }

    [Fact]
    public void TheStepParserGoesOnIntoARootThatAScriptAdopted()
    {
        var parser = new XmlDocumentParser(
            "<html xmlns='http://www.w3.org/1999/xhtml'><body><script/><div id='a'>PASS<!--c--><![CDATA[d]]><?p q?></div></body></html>",
            "application/xhtml+xml");
        Assert.True(parser.ParseToNextScript(out _));
        MutableDocument other = MutableDocument.CreateHtmlDocument(null);
        MutableNode root = other.Root.LastChild.AppendChild(parser.Document.DocumentElement);
        Assert.False(parser.ParseToNextScript(out _));
        Assert.Null(parser.Error);
        Assert.Equal("PASSd", other.GetElementById("a").TextContent);
        Assert.Same(other, root.Document);
        Assert.True(parser.Document.DocumentElement.IsNull);
    }

    [Fact]
    public void TheStepParserGivesACustomElementWithARegistryAttributeNone()
    {
        var parser = new XmlDocumentParser(
            "<html xmlns='http://www.w3.org/1999/xhtml'><body><x-one customelementregistry='' id='a'><x-two id='b'/></x-one></body></html>", "application/xhtml+xml");
        MutableDocument d = parser.Document;
        _ = d.CustomElements;
        Assert.False(parser.ParseToNextScript(out _));
        Assert.Null(d.GetElementById("a").CustomElementRegistry);
        Assert.Null(d.GetElementById("b").CustomElementRegistry);
    }

    [Fact]
    public void TheStepParserReportsWhereItStopped()
    {
        var parser = new XmlDocumentParser("<a><script/></b>");
        Assert.False(parser.ParseToNextScript(out _) && parser.ParseToNextScript(out _));
        Assert.NotNull(parser.Error);
    }

    [Fact]
    public void AnErrorAfterAScriptKeepsWhatWasReadAndEndsTheSteps()
    {
        var parser = new XmlDocumentParser("<a xmlns='http://www.w3.org/1999/xhtml'><script id='s1'/><b/><c></d><script id='s2'/></a>");

        Assert.True(parser.ParseToNextScript(out MutableNode script));
        Assert.Equal("s1", script.GetAttribute("id"));
        Assert.Null(parser.Error);

        Assert.False(parser.ParseToNextScript(out script));
        Assert.True(script.IsNull);
        Assert.NotNull(parser.Error);
        Assert.Equal("script b c", string.Join(" ", Names(parser.Document.DocumentElement)));
        Assert.False(parser.ParseToNextScript(out _));

        static List<string> Names(MutableNode parent)
        {
            var names = new List<string>();
            for (MutableNode n = parent.FirstChild; !n.IsNull; n = n.NextSibling)
            {
                names.Add(n.LocalName);
            }

            return names;
        }
    }

    [Fact]
    public void TheStepParserKeepsTheDocumentsLimits()
    {
        Assert.Throws<DomException>(() => new XmlDocumentParser("<a/>", options: new MutableDocumentOptions { MaxXmlInputLength = 3 }));

        var parser = new XmlDocumentParser("<a xmlns='http://www.w3.org/1999/xhtml'><script/><b><c><d/></c></b></a>", options: new MutableDocumentOptions { MaxDepth = 3 });
        Assert.True(parser.ParseToNextScript(out _));
        Assert.Equal(DomExceptionKind.LimitExceeded, Assert.Throws<DomException>(() => parser.ParseToNextScript(out _)).Kind);
        Assert.False(parser.ParseToNextScript(out _));
    }

    [Fact]
    public void ASheetOnAPrologInstructionStylesTheDocument()
    {
        MutableDocument d = MutableDocument.ParseXml("<?xml-stylesheet href='a.css' type='text/css'?><html xmlns='http://www.w3.org/1999/xhtml'><head><style>html { z-index: 4 }</style></head><body/></html>", "application/xhtml+xml");
        MutableNode instruction = d.Root.FirstChild;
        instruction.OwnSheet = ElementSheet.FromText("html { z-index: 3; order: 3 }");
        DocumentCommit commit = d.Commit();
        DocumentStyles styles = DocumentStyles.Create(commit.Snapshot.Document, null, d.CreateStyleSourceOptions(commit.Snapshot));
        styles.ComputeAll();
        Assert.Equal("3", Value(styles, commit, d, "order"));
        Assert.Equal("4", Value(styles, commit, d, "z-index"));

        d.Root.RemoveChild(instruction);
        commit = d.Commit();
        styles = styles.Restyle(commit).Styles;
        Assert.NotEqual("3", Value(styles, commit, d, "order"));

        static string Value(DocumentStyles styles, DocumentCommit commit, MutableDocument d, string name) =>
            styles.GetStyle(commit.Snapshot.ToNode(d.DocumentElement)).GetValue(name)!.Text;
    }

    [Fact]
    public void AdoptingTemplateContentsChangesTheirNodeDocument()
    {
        MutableDocument d = MutableDocument.Parse("<template id=t><span></span></template>");
        MutableNode template = d.GetElementById("t");
        MutableNode content = template.TemplateContent;
        MutableDocument other = MutableDocument.Parse("");

        Assert.Equal(content, other.AdoptNode(content));
        Assert.Same(other, d.NodeDocumentOf(content.FirstChild));
        Assert.Equal(content, d.AdoptNode(content));
        Assert.Same(d, d.NodeDocumentOf(content));
        Assert.Equal(content, template.TemplateContent);
        Assert.Same(d, d.NodeDocumentOf(template));
    }

    [Theory]
    [InlineData(":soh\u0001", false)]
    [InlineData("_a.b-1", true)]
    [InlineData("a$", true)]
    [InlineData("_$", false)]
    public void CreateElementFollowsTheValidElementLocalNameRule(string name, bool valid)
    {
        MutableDocument d = MutableDocument.Parse("");
        System.Exception? error = Record.Exception(() => d.CreateElementDom(name));
        Assert.Equal(valid, error is null);
    }

    [Theory]
    [InlineData("-webkit-radial-gradient(1px 2px, 3% 4%, red, blue)", true)]
    [InlineData("-webkit-radial-gradient(-1px 2px, 0% 4%, red, blue)", true)]
    [InlineData("-webkit-radial-gradient(1px 2px, -3% 4%, red, blue)", false)]
    [InlineData("-webkit-repeating-radial-gradient(center, 3px -4px, red -5px, blue)", false)]
    public void LegacyRadialGradientsTakeNoNegativeRadii(string value, bool supported) =>
        Assert.Equal(supported, System.Linq.Enumerable.FirstOrDefault(CssTree.ParseDeclaration("background-image:" + value).Root.Children) is { Kind: CssNodeKind.Declaration } declaration && DeclarationSupport.IsSupported("background-image", declaration.Value));
}

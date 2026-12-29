using System.Text;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary><c>@scope</c> (CSS Cascade 6 section 3.5).</summary>
public class ScopeTests
{
    private const string Tree = "<div class=a id=a><span id=s1></span><div class=b id=b><span id=s2></span></div></div><span id=s3></span>";

    private static string Color(string css, string id, string html = Tree)
    {
        Document doc = Document.Parse(Encoding.UTF8.GetBytes($"<!doctype html><style>{css}</style>{html}"));
        return DocumentStyles.Create(doc, StyleContext.Default).GetStyle(doc.GetElementById(id)).GetComputedValue("color");
    }

    private const string Green = "rgb(0, 128, 0)";
    private const string Black = "rgb(0, 0, 0)";

    [Theory]
    [InlineData("@scope (.a) { span { color: green } }", "s1", Green)]
    [InlineData("@scope (.a) { span { color: green } }", "s3", Black)]
    [InlineData("@scope (.a) to (.b) { span { color: green } }", "s1", Green)]
    [InlineData("@scope (.a) to (.b) { span { color: green } }", "s2", Black)]
    [InlineData("@scope (.a) to (:scope > .b) { span { color: green } }", "s2", Black)]
    [InlineData("@scope (.a) { .a { color: green } }", "a", Black)]
    [InlineData("@scope (.a) { :scope { color: green } }", "a", Green)]
    [InlineData("@scope (.a) { & { color: green } }", "a", Green)]
    [InlineData("@scope (.a) { color: green }", "a", Green)]
    [InlineData("@scope (.a) { > span { color: green } }", "s1", Green)]
    [InlineData("@scope (.a) { > span { color: green } }", "s2", Black)]
    [InlineData("@scope (.a) { .b { span { color: green } } }", "s2", Green)]
    [InlineData("@scope (.a) { @media screen { span { color: green } } }", "s2", Green)]
    [InlineData("@scope (.a) { @scope (.b) { span { color: green } } }", "s2", Green)]
    [InlineData("@scope (.a) { @scope (.b) { span { color: green } } }", "s1", Black)]
    [InlineData("@scope (.a) { @scope (:scope > .b) { :scope > span { color: green } } }", "s2", Green)]
    // Proximity comes after specificity and before order.
    [InlineData("@scope (.b) { span { color: green } } @scope (.a) { span { color: red } }", "s2", Green)]
    [InlineData("@scope (.a) { span { color: green } } span { color: red }", "s1", Green)]
    [InlineData("#s1 { color: green } @scope (.a) { span { color: red } }", "s1", Green)]
    public void A_scoped_rule_styles_what_is_in_its_scope(string css, string id, string expected) => Assert.Equal(expected, Color(css, id));

    [Fact]
    public void Without_a_scope_start_the_root_is_the_parent_of_the_style_element()
    {
        const string Html = "<div><style>@scope { p { color: green } :scope { color: green } }</style><p id=in></p></div><p id=out></p>";
        Assert.Equal(Green, Color(string.Empty, "in", Html));
        Assert.Equal(Black, Color(string.Empty, "out", Html));
    }

    [Theory]
    [InlineData("@scope { .a { color: green } }")]
    [InlineData("@scope (:host) { .a { color: green } }")]
    [InlineData("@scope (:host) { :scope .a { color: green } }")]
    public void In_a_shadow_tree_the_host_can_be_the_scoping_root(string css)
    {
        Document doc = Document.Parse(Encoding.UTF8.GetBytes($"<!doctype html><div id=host><template shadowrootmode=open><style>{css}</style><div class=a></div></template></div>"));
        Node inner = doc.GetElementById("host").ShadowRoot.FirstElementChild.NextElementSibling;
        Assert.Equal(Green, DocumentStyles.Create(doc, StyleContext.Default).GetStyle(inner).GetComputedValue("color"));
    }

    [Fact]
    public void Shadow_trees_with_the_same_sheets_keep_their_own_implicit_roots()
    {
        const string Tree = "<template shadowrootmode=open><div><style>@scope { div { color: green } }</style><div class=a></div></div></template>";
        Document doc = Document.Parse(Encoding.UTF8.GetBytes($"<!doctype html><div id=one>{Tree}</div><div id=two>{Tree}</div>"));
        DocumentStyles styles = DocumentStyles.Create(doc, StyleContext.Default);
        foreach (string id in (string[])["one", "two"])
        {
            Assert.Equal(Green, styles.GetStyle(doc.GetElementById(id).ShadowRoot.QuerySelector(".a")).GetComputedValue("color"));
        }
    }

    [Fact]
    public void A_change_to_what_makes_a_root_or_a_limit_restyles_what_is_below()
    {
        var d = MutableDocument.Parse("<style>@scope (.on) to (.stop) { span { color: green } }</style><div id=r><p id=p><span id=t></span></p></div>");
        var before = d.Snapshot();
        DocumentStyles styles = DocumentStyles.Create(before.Document, StyleContext.Default);
        foreach ((string id, string name, string expected) in new[] { ("r", "on", Green), ("p", "stop", Black), ("p", "", Green), ("r", "", Black) })
        {
            Mutation.MutableDocumentTests.Find(d, id).SetAttribute("class", name);
            var commit = d.Commit();
            styles = styles.Restyle(commit).Styles;
            Assert.Equal(expected, styles.GetStyle(commit.Snapshot.Document.GetElementById("t")).GetComputedValue("color"));
        }
    }

    [Theory]
    [InlineData(":scope { color: green }", "a")]
    [InlineData(":scope .b { color: green }", "b")]
    [InlineData(".b { color: green }", "b")]
    public void Hovering_a_root_restyles_what_is_in_its_scope(string rule, string id)
    {
        Document doc = Document.Parse(Encoding.UTF8.GetBytes($"<!doctype html><style>@scope (.a:hover) {{ {rule} }}</style><div class=a id=a><div class=b id=b>x</div></div>"));
        LiveDocumentStyles live = LiveDocumentStyles.Create(DocumentStyles.Create(doc, StyleContext.Default));
        live.ApplyState(ElementStateChange.Hover(doc.GetElementById("b")));
        Assert.Equal(Green, live.GetStyle(doc.GetElementById(id)).GetComputedValue("color"));
        live.ApplyState(ElementStateChange.Hover(default));
        Assert.Equal(Black, live.GetStyle(doc.GetElementById(id)).GetComputedValue("color"));
    }

    [Theory]
    [InlineData("@scope (:host) { :scope { color: green } }")]
    [InlineData("@scope (:host) { :is(:scope, .a) { color: green } }")]
    [InlineData("@scope { :scope { color: green } }")]
    public void The_host_as_scoping_root_is_styled_by_scope(string css)
    {
        Document doc = Document.Parse(Encoding.UTF8.GetBytes($"<!doctype html><div id=host><template shadowrootmode=open><style>{css}</style><div class=a></div></template></div>"));
        DocumentStyles styles = DocumentStyles.Create(doc);
        Assert.Equal("rgb(0, 128, 0)", styles.GetStyle(doc.GetElementById("host")).GetComputedValue("color"));
    }
}

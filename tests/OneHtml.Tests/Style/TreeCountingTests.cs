using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>sibling-index() and sibling-count() (CSS Values 5, tree-counting functions) are numbers at computed-value time.</summary>
public class TreeCountingTests
{
    private const string Page =
        "<!DOCTYPE html><style>i{display:block;width:calc(sibling-index() * 10px);z-index:sibling-count()}i::before{content:'';width:calc(sibling-index() * 1px)}</style>"
        + "<div id=list><i id=a></i> <i id=b></i> text <i id=c></i></div>";

    private static string Value(DocumentStyles styles, string id, string property) =>
        styles.GetStyle(styles.Document.GetElementById(id)).GetComputedValue(property);

    [Fact]
    public void Each_element_counts_its_element_siblings()
    {
        DocumentStyles styles = DocumentStyles.Create(Document.Parse(Page));
        styles.ComputeAll();
        Assert.Equal("calc(10px)".Replace("calc(", "").TrimEnd(')'), Value(styles, "a", "width"));
        Assert.Equal("20px", Value(styles, "b", "width"));
        Assert.Equal("30px", Value(styles, "c", "width"));
        Assert.Equal("3", Value(styles, "c", "z-index"));
    }

    [Fact]
    public void Removing_and_adding_a_sibling_restyles_the_rest()
    {
        MutableDocument doc = MutableDocument.Parse(Page);
        WorkingSnapshot first = doc.Commit().Snapshot;
        DocumentStyles styles = DocumentStyles.Create(first.Document, StyleContext.Default, doc.CreateStyleSourceOptions(first));
        styles.ComputeAll();

        doc.GetElementById("a").Remove();
        styles = styles.Restyle(doc.Commit()).Styles;
        Assert.Equal("10px", Value(styles, "b", "width"));
        Assert.Equal("2", Value(styles, "c", "z-index"));

        doc.GetElementById("list").AppendChild(doc.CreateElement("i"));
        styles = styles.Restyle(doc.Commit()).Styles;
        Assert.Equal("3", Value(styles, "b", "z-index"));
        Assert.Equal("20px", Value(styles, "c", "width"));
    }

    [Fact]
    public void A_registered_property_computes_them_and_an_unregistered_one_keeps_them_for_its_use()
    {
        DocumentStyles styles = DocumentStyles.Create(Document.Parse(
            "<style>@property --r{syntax:'<integer>';inherits:false;initial-value:0}#t{--r:sibling-index();z-index:var(--r)}</style><div></div><div id=t></div>"));
        Assert.Equal("2", Value(styles, "t", "--r"));
        Assert.Equal("2", Value(styles, "t", "z-index"));
    }

    [Fact]
    public void Keyframes_keep_them_for_the_host_that_knows_the_element()
    {
        DocumentStyles styles = DocumentStyles.Create(Document.Parse(
            "<style>@keyframes k{from{top:calc(1px * sibling-index())}}#t{animation:k 1s}</style><div id=t></div>"));
        ResolvedKeyframes frames = styles.ResolveKeyframes(styles.GetStyle(styles.Document.GetElementById("t")), "k")!;
        Assert.Contains(frames.Keyframes[0].Values, v => v.Property == "top" && v.Value.Contains("sibling-index()"));
    }

    [Fact]
    public void An_override_with_attr_reads_its_element()
    {
        DocumentStyles styles = DocumentStyles.Create(Document.Parse("<div id=t data-n=42></div>"));
        Node t = styles.Document.GetElementById("t");
        var overrides = new CustomPropertyOverrides();
        overrides.Set(t, "--n", "attr(data-n type(<number>))");
        Assert.True(styles.GetStyle(t, overrides).TryGetCustomProperty("--n", out string value));
        Assert.Equal("42", value);
    }

    [Fact]
    public void In_a_container_condition_they_count_the_query_container()
    {
        MutableDocument doc = MutableDocument.Parse(
            "<style>@property --len{syntax:'<length>';inherits:false;initial-value:0px}"
            + ".c{container-type:inline-size;--len:200px}"
            + "@container style(--len: calc(100px * sibling-index())){span{--style:yes}}"
            + "@container style(--len = calc(100px * sibling-count())){span{--range:yes}}</style>"
            + "<div id=list><i id=gone></i><i></i><div class=c><span id=t></span></div></div>");
        WorkingSnapshot first = doc.Commit().Snapshot;
        DocumentStyles styles = DocumentStyles.Create(first.Document, StyleContext.Default, doc.CreateStyleSourceOptions(first));
        styles.ComputeAll();
        Assert.Equal(string.Empty, Value(styles, "t", "--style"));
        Assert.Equal(string.Empty, Value(styles, "t", "--range"));

        doc.GetElementById("gone").Remove();
        styles = styles.Restyle(doc.Commit()).Styles;
        Assert.Equal("yes", Value(styles, "t", "--style"));
        Assert.Equal("yes", Value(styles, "t", "--range"));
    }

    [Theory]
    [InlineData("<style>@property --x{syntax:'<length>';inherits:false;initial-value:3px}#t{--x:3em;--y:var(--x);font-size:var(--y);--zx:var(--x,5px);--zy:var(--y,5px)}</style>")]
    [InlineData("<style>@property --x{syntax:'<length>';inherits:false;initial-value:3px}#t{--u:3em;--x:var(--u);--y:var(--x);font-size:var(--none,var(--y));--zx:var(--x,5px);--zy:var(--y,5px)}</style>")]
    public void A_font_size_that_reads_a_registered_property_in_its_own_units_is_a_cycle(string style)
    {
        DocumentStyles styles = DocumentStyles.Create(Document.Parse(style + "<div id=t></div>"));
        Assert.Equal("16px", Value(styles, "t", "font-size"));
        Assert.Equal("3px", Value(styles, "t", "--zx"));
        Assert.Equal("5px", Value(styles, "t", "--zy"));
    }

    [Fact]
    public void A_reference_to_a_registered_property_in_a_cycle_reads_its_initial_value()
    {
        const string Register = "syntax:'<length>';inherits:false";
        DocumentStyles styles = DocumentStyles.Create(Document.Parse(
            $"<style>@property --a{{{Register};initial-value:1px}}@property --b{{{Register};initial-value:2px}}@property --c{{{Register};initial-value:3px}}"
            + "#t{--a:var(--b,10px);--b:var(--a,20px);--c:var(--b,30px);--u:var(--a,40px)}</style><div id=t></div>"));
        Assert.Equal("1px", Value(styles, "t", "--a"));
        Assert.Equal("2px", Value(styles, "t", "--c"));
        Assert.Equal("1px", Value(styles, "t", "--u"));
    }
}

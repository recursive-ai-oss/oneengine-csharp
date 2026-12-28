using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary><c>@starting-style</c> (CSS Transitions 2 §3.2): its rules are part of the starting style only.</summary>
public class StartingStyleTests
{
    private static string? Starting(DocumentStyles s, Document d, string id, string property = "color", PseudoElementKind? pseudo = null) =>
        s.GetStartingStyle(d.GetElementById(id), pseudo)?.GetPropertyValue(property);

    [Theory]
    [InlineData("#t{color:green} @starting-style{#t{color:red}}")]
    [InlineData("#t{color:green; @starting-style{color:red}}")]
    [InlineData("#t{color:green} #t{@starting-style{&{color:red}}}")]
    [InlineData("#t{color:green} @layer a{@starting-style{#t{color:red !important}}}")]
    [InlineData("#t{color:green} @media all{@starting-style{@media all{#t{color:red}}}}")]
    public void Its_rules_apply_to_the_starting_style_only(string css)
    {
        Document d = Document.Parse($"<style>{css}</style><p id=t>x</p>");
        DocumentStyles s = DocumentStyles.Create(d);
        Assert.Equal("green", s.GetStyle(d.GetElementById("t")).GetPropertyValue("color"));
        Assert.Equal("red", Starting(s, d, "t"));
        Assert.Equal("red", LiveDocumentStyles.Create(DocumentStyles.Create(d)).GetStartingStyle(d.GetElementById("t"))?.GetPropertyValue("color"));
    }

    [Fact]
    public void No_answer_where_none_of_its_rules_match_or_the_rule_has_a_prelude()
    {
        Document d = Document.Parse("<style>@starting-style{.a{color:red}} @starting-style p{#t{color:red}} #t{color:green}</style><p id=t>x</p>");
        DocumentStyles s = DocumentStyles.Create(d);
        Assert.Null(s.GetStartingStyle(d.GetElementById("t")));
        Assert.Null(s.GetStartingStyle(d.GetElementById("t"), PseudoElementKind.Before));
    }

    [Fact]
    public void It_inherits_from_the_parents_ordinary_style_and_reaches_pseudo_elements()
    {
        Document d = Document.Parse(
            "<style>#p{color:green} #t{color:blue} #t::before{content:'a';width:1px} @starting-style{#p{color:red} #t{color:inherit} #t::before{width:2px}}</style><div id=p><p id=t>x</p></div>");
        DocumentStyles s = DocumentStyles.Create(d);
        // Its rules have no precedence of their own: written after, they win; and `inherit` reads the parent's ordinary style.
        Assert.Equal("green", Starting(s, d, "t"));
        Assert.Equal("2px", Starting(s, d, "t", "width", PseudoElementKind.Before));
        Assert.Equal("1px", s.GetPseudoStyle(d.GetElementById("t"), PseudoElementKind.Before)!.GetPropertyValue("width"));
    }

    [Fact]
    public void Name_defining_rules_inside_it_apply_everywhere_and_container_queries_still_gate_it()
    {
        Document d = Document.Parse(
            "<style>@starting-style{@layer first;} @layer second{#t{color:green}} @layer first{#t{color:red}} "
            + "#c{container-type:inline-size} @container (width > 100px){@starting-style{#t{width:5px}}}</style><div id=c><p id=t>x</p></div>");
        DocumentStyles s = DocumentStyles.Create(d);
        Assert.Equal("green", s.GetStyle(d.GetElementById("t")).GetPropertyValue("color"));
        Assert.Null(s.GetStartingStyle(d.GetElementById("t")));
    }
}

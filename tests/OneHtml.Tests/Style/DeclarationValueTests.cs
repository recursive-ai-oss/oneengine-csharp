using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Dom;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

// A custom property's value, and a value that waits for substitution, is a <declaration-value> (CSS Variables 1 section 2).
public class DeclarationValueTests
{
    [Theory]
    [InlineData("--a: green; --a: red)")]
    [InlineData("--a: green; --a: {)} x")]
    [InlineData("--a: green; --a: red]")]
    [InlineData("--a: green; --a: red !")]
    [InlineData("--a: green; --a: var(--b) !important !important")]
    [InlineData("--a: green; --a: var(--b,!important)")]
    [InlineData("--a: green; --a: var()")]
    [InlineData("color: green; color: var(--a, red) !important !important")]
    [InlineData("color: green; color: var(--a, red))")]
    public void A_value_that_would_end_a_declaration_drops_it(string declarations)
    {
        ComputedStyle style = Style("color: var(--a, green); --b: red; " + declarations);
        Assert.Equal("rgb(0, 128, 0)", style.GetComputedValue("color"));
    }

    [Theory]
    [InlineData("--a: (!;)", "(!;)")]
    [InlineData("--a: {!} x", "{!} x")]
    [InlineData("--a: x !important", "x")]
    [InlineData("--a:", "")]
    public void The_same_tokens_inside_a_block_are_kept(string declaration, string value) =>
        Assert.Equal(value, Style(declaration).GetComputedValue("--a"));

    private static ComputedStyle Style(string declarations)
    {
        DocumentStyles styles = DocumentStyles.Create(Document.Parse("<style>p { " + declarations + " }</style><p id=x>"));
        return styles.GetStyle(styles.Document.GetElementById("x"));
    }
}

// sibling-index() in an if() condition (CSS Values 5) counts the element even where the property keeps the function as written.
public class IfTreeCountingTests
{
    [Theory]
    [InlineData("style(sibling-index() = 2)")]
    [InlineData("style(mod(sibling-index(), 2) = 0)")]
    [InlineData("style(--len: calc(100px * sibling-index()))")]
    public void A_condition_in_an_unregistered_property_counts_the_element(string condition)
    {
        DocumentStyles styles = DocumentStyles.Create(Document.Parse(
            "<style>@property --len { syntax: '<length>'; inherits: false; initial-value: 0px } li { --len: 200px; --x: if(" + condition + ": yes; else: no) }</style><ul><li id=a></li><li id=b></li></ul>"));
        Assert.Equal("yes", styles.GetStyle(styles.Document.GetElementById("b")).GetComputedValue("--x").Trim());
        Assert.Equal("no", styles.GetStyle(styles.Document.GetElementById("a")).GetComputedValue("--x").Trim());
    }
}

// The end of a value closes what it left open (CSS Syntax 3), and its math functions simplify.
public class UnclosedMathTests
{
    [Theory]
    [InlineData("calc(calc(2) * calc(50px)", "calc(100px)")]
    [InlineData("calc(calc(150px*2/3)", "calc(100px)")]
    [InlineData("calc(1px + 2px", "calc(3px)")]
    [InlineData("12px", "12px")]
    [InlineData("var(--a, [(x", "var(--a, [(x)])")]
    public void It_is_written_closed_and_simplified(string value, string expected) =>
        Assert.Equal(expected, SpecifiedValueText.Serialize("left", CssTree.ParseComponentValueList(value).Values));

    [Fact]
    public void A_wide_keyword_from_a_var_fallback_acts_as_written()
    {
        DocumentStyles styles = DocumentStyles.Create(Document.Parse(
            "<style>#o{color:red;width:7px}#t{color:var(--none,initial);width:var(--none,inherit)}</style><div id=o><div id=t></div></div>"));
        ComputedStyle t = styles.GetStyle(styles.Document.GetElementById("t"));
        Assert.Equal("rgb(0, 0, 0)", t.GetComputedValue("color"));
        Assert.Equal("7px", t.GetComputedValue("width"));
    }
}

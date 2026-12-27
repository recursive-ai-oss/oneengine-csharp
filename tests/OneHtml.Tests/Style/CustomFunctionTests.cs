using System.Linq;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Parsing;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Css;

/// <summary><c>@function</c> and <c>&lt;dashed-function&gt;</c>, CSS Mixins 1.</summary>
public class CustomFunctionTests
{
    private static string? Computed(string rules, string declarations)
    {
        Document doc = Document.Parse("<style>" + rules + "#t{" + declarations + "}</style><div><div id=t data-a=7>t</div></div>");
        DocumentStyles styles = DocumentStyles.Create(doc, null, new StyleSourceOptions());
        Node target = doc.Root.DescendantElements.Last();
        return styles.GetStyle(target).TryGetCustomProperty("--out", out string value) ? value.Trim() : null;
    }

    [Theory]
    [InlineData("@function --f(){result:12px}", "--out:--f()", "12px")]
    [InlineData("@function --f(--x){result:1px}", "--out:--f()", null)]
    [InlineData("@function --f(){result:inherit}", "--out:--f()", null)]
    [InlineData("@function --f(--x: a){--x:var(--none, initial);result:var(--x)}", "--out:--f()", "a")]
    [InlineData("@function --f(--c <color>){result:if(style(--c: red): yes; else: no)}", "--out:--f(#f00)", "yes")]
    [InlineData("@function --f(){--x:ok;result:if(style(--t: 1): var(--x))}", "--t:1;--x:no;--out:--f()", "ok")]
    [InlineData("@function --f(){}", "--out:--f()", null)]
    [InlineData("", "--out:--f()", null)]
    [InlineData("", "--out:var(--none, --f())", null)]
    [InlineData("@function --f(){result:1;result:2}", "--out:a --f() b", "a 2 b")]
    [InlineData("@function --f(--x,--y:2px){result:var(--x) var(--y)}", "--out:--f(1px)", "1px 2px")]
    [InlineData("@function --f(--x){result:var(--x)}", "--out:--f(1px, 2px)", null)]
    [InlineData("@function --f(--x){result:var(--x)}", "--out:--f({1px, 2px})", "1px, 2px")]
    [InlineData("@function --f(--x <length>){result:var(--x)}", "--out:--f(calc(100px + 1px))", "101px")]
    [InlineData("@function --f(--x <length>: 3px){result:var(--x)}", "--out:--f(red)", "3px")]
    [InlineData("@function --f(--x type(<length> | auto)){result:var(--x)}", "--out:--f(auto)", "auto")]
    [InlineData("@function --f() returns <length>{result:12s}", "--out:--f()", null)]
    [InlineData("@function --f(--x <length>) returns <length>{result:var(--x)}", "--out:--f(2em)", "2em")]
    [InlineData("@function --f(--x, --y:var(--x)){--x:17px;result:var(--x) var(--y)}", "--x:no;--out:--f(5px)", "17px 5px")]
    [InlineData("@function --f(--x: inherit){result:var(--x)}", "--x:outer;--out:--f()", "outer")]
    [InlineData("@function --f(--x){result:var(--x, gone)}", "--x:outer;--out:--f(var(--none))", "gone")]
    [InlineData("@function --f(){result:var(--g)}", "--g:global;--out:--f()", "global")]
    [InlineData("@function --f(){--l:var(--g);result:var(--l)}", "--g:global;--out:--f()", "global")]
    [InlineData("@function --f(){--g:local;result:--h()} @function --h(){result:var(--g)}", "--g:global;--out:--f()", "local")]
    [InlineData("@function --f(--x){result:var(--x)}", "--a:1px;--out:--f(calc(2px + var(--a)))", "calc(2px + 1px)")]
    [InlineData("@function --f(){result:attr(data-a)}", "--out:--f()", "\"7\"")]
    [InlineData("@function --f(){result:no;@media screen{result:yes}@media print{result:no}@supports (display:block){--x:1}}", "--out:--f()", "yes")]
    [InlineData("@function --f(){result:if(style(--g: 1): yes; else: no)}", "--g:1;--out:--f()", "yes")]
    [InlineData("@layer a{@function --f(){result:layered}} @function --f(){result:unlayered}", "--out:--f()", "unlayered")]
    public void Computes_a_call(string rules, string declarations, string? expected) => Assert.Equal(expected, Computed(rules, declarations));

    [Theory]
    [InlineData("--f()", true)]
    [InlineData("--f( )", true)]
    [InlineData("--f({a, b}, c)", true)]
    [InlineData("--f(a,)", false)]
    [InlineData("--f(a,,b)", false)]
    [InlineData("--f(,)", false)]
    [InlineData("--f({})", false)]
    [InlineData("--f(})", false)]
    [InlineData("--f({a !b})", false)]
    [InlineData("--f({a} b)", false)]
    public void Checks_the_arguments_at_parse_time(string value, bool valid) =>
        Assert.Equal(valid, DeclarationSupport.IsSupported("top", CssTree.ParseComponentValueList(value).Values));

    [Theory]
    [InlineData("@function --f(){result:if(style(--c: red): yes; else: no)} @function --g(--c <color>){result:--f()}", "--out:--g(#f00)", "yes")]
    [InlineData("@function --f(){--x:attr(data-a type(*));result:--g()} @function --g(){--x:inherit;result:var(--x)}", "--out:--f()", "7")]
    public void Calls_read_what_their_caller_has(string rules, string declarations, string? expected) => Assert.Equal(expected, Computed(rules, declarations));

    [Theory]
    [InlineData("@function --f(){result:--f()}", "--t:--f()")]
    [InlineData("@function --f(){result:--g()} @function --g(){result:--f()}", "--t:--g()")]
    [InlineData("@function --f(){--unused:--f();result:no}", "--t:--f()")]
    [InlineData("@function --f(--x, --y:--f(1px)){result:no}", "--t:--f(2px)")]
    [InlineData("@function --f(){result:var(--g)}", "--g:--f();--t:--f()")]
    [InlineData("@function --f(){result:var(--t)}", "--t:--f()")]
    [InlineData("@function --f(){--x:var(--x);result:var(--x)}", "--t:--f()")]
    public void A_cycle_is_guaranteed_invalid(string rules, string declarations) =>
        Assert.Equal("ok", Computed(rules, declarations + ";--out:var(--t, ok)"));

    [Fact]
    public void A_function_in_a_property_computes_and_the_declaration_waits_for_it()
    {
        Document doc = Document.Parse("<style>@function --w(--n <number>){result:calc(var(--n) * 10px)} p{width:--w(3);height:--none()}</style><p>p</p>");
        DocumentStyles styles = DocumentStyles.Create(doc, null, new StyleSourceOptions());
        ComputedStyle style = styles.GetStyle(doc.Root.DescendantElements.Last());
        Assert.Equal("30px", style.GetComputedValue("width"));
        Assert.Equal("auto", style.GetComputedValue("height"));
    }

    [Fact]
    public void Container_rules_of_a_body_ask_the_containers_of_the_calling_element()
    {
        Document doc = Document.Parse(
            "<style>@function --f(){result:none;@container style(--k: 1){result:one}@container style(--k: 2){result:two}} p{--out:--f()}</style>" +
            "<div style='--k:1'><p>a</p></div><div style='--k:2'><p>b</p></div><p>c</p>");
        DocumentStyles styles = DocumentStyles.Create(doc, null, new StyleSourceOptions());
        string[] actual = [.. doc.Root.DescendantElements.Where(e => e.LocalName == "p").Select(e => styles.GetStyle(e).TryGetCustomProperty("--out", out string v) ? v.Trim() : "")];
        Assert.Equal(["one", "two", "none"], actual);
        Assert.True(DeclarationSupport.IsSupported("top", CssTree.ParseComponentValueList("--f(1px)").Values));
    }

    [Fact]
    public void A_shadow_tree_sees_its_own_functions_and_the_outer_ones()
    {
        Document doc = Document.Parse(
            "<style>@function --a(){result:outer} @function --b(){result:outer}</style><div><template shadowrootmode=open>" +
            "<style>@function --a(){result:inner} p{--out:--a() --b()}</style><p>p</p></template></div>");
        DocumentStyles styles = DocumentStyles.Create(doc, null, new StyleSourceOptions());
        Node p = doc.Root.DescendantElements.Last(e => e.LocalName == "div").ShadowRoot.DescendantElements.Last();
        Assert.True(styles.GetStyle(p).TryGetCustomProperty("--out", out string value));
        Assert.Equal("inner outer", value.Trim());
    }

    [Fact]
    public void Functions_that_call_one_another_many_times_over_are_bounded()
    {
        string rules = "";
        for (int i = 0; i < 40; i++)
        {
            rules += "@function --f" + i + "(){result:--f" + (i + 1) + "() --f" + (i + 1) + "()}";
        }

        Assert.Null(Computed(rules + "@function --f40(){result:x}", "--out:--f0()"));
        Assert.Null(Computed("@function --f(--x){result:var(--x)}", "--out:" + string.Concat(Enumerable.Repeat("--f(", 2000)) + "1" + new string(')', 2000)));
    }
}

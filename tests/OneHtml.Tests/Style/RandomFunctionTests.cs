using System.Linq;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Parsing;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Css;

/// <summary><c>random()</c> and <c>random-item()</c>, CSS Values 5 "Randomness".</summary>
public class RandomFunctionTests
{
    private static (ComputedStyle A, ComputedStyle B) Styles(string rules)
    {
        Document doc = Document.Parse("<style>" + rules + "</style><div id=a></div><div id=b></div>");
        DocumentStyles styles = DocumentStyles.Create(doc, null, new StyleSourceOptions());
        Node[] divs = doc.Root.DescendantElements.Where(e => e.LocalName == "div").ToArray();
        return (styles.GetStyle(divs[0]), styles.GetStyle(divs[1]));
    }

    private static string? Out(ComputedStyle style, string name = "--out") => style.TryGetCustomProperty(name, out string value) ? value.Trim() : null;

    private const string Registered = "@property --out{syntax:'<number>';inherits:false;initial-value:-1}";

    [Theory]
    [InlineData("random(fixed 0, 10, 20)", "10")]
    [InlineData("random(fixed 0.5, 10, 20)", "15")]
    [InlineData("random(fixed calc(1 / 4), 0, 100)", "25")]
    [InlineData("random(fixed 1, 0, 100, 30)", "90")]
    [InlineData("random(fixed 1, 0, 90, 30)", "90")]
    [InlineData("random(-10, -100)", "-10")]
    [InlineData("calc(1 + random(fixed 0.5, 2, 4))", "4")]
    [InlineData("random(fixed 0.5, random(fixed 0, 2, 4), 4)", "3")]
    [InlineData("random-item(fixed 0.5, 1, 2, 3)", "2")]
    [InlineData("random-item(fixed 1, {1}, 3)", "3")]
    [InlineData("random-item(var(--zero), 4, 5)", "4")]
    [InlineData("random-item(fixed 0.5, 1, , 3)", "-1")]
    public void Draws_from_a_fixed_base(string value, string expected) =>
        Assert.Equal(expected, Out(Styles(Registered + "#a{--zero:fixed 0;--out:" + value + "}").A));

    [Fact]
    public void Keys_say_which_draws_are_shared()
    {
        const string rules = "@property --x{syntax:'<number>';inherits:false;initial-value:0}@property --y{syntax:'<number>';inherits:false;initial-value:0}";
        (string?, string?, string?, string?) Draw(string key)
        {
            (ComputedStyle a, ComputedStyle b) = Styles(rules + "div{--x:random(" + key + "0, 1000000);--y:random(" + key + "0, 1000000)}");
            return (Out(a, "--x"), Out(a, "--y"), Out(b, "--x"), Out(b, "--y"));
        }

        var (ax, ay, bx, by) = Draw("");
        Assert.True(ax != ay && ax != bx && ay != by);
        (ax, ay, bx, by) = Draw("--k, ");
        Assert.True(ax == ay && ax == bx && ax == by);
        (ax, ay, bx, by) = Draw("element-scoped, ");
        Assert.True(ax == ay && ax != bx);
        (ax, ay, bx, by) = Draw("property-scoped, ");
        Assert.True(ax == bx && ax != ay);
        Assert.Equal(Draw(""), Draw(""));
    }

    [Fact]
    public void Longhands_of_a_shorthand_share_its_name_and_custom_properties_draw_where_used()
    {
        ComputedStyle a = Styles("#a{margin:random(property-scoped, 1px, 9999px);--k:random(1px, 9999px);width:var(--k)}").A;
        Assert.Equal(a.GetPropertyValue("margin-top"), a.GetPropertyValue("margin-left"));
        Assert.StartsWith("random(", Out(a, "--k"), System.StringComparison.Ordinal);
        Assert.StartsWith("random(fixed ", a.GetPropertyValue("width"), System.StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("random(1px, 2px)", true)]
    [InlineData("random(--a element-scoped ua-x, 1px, 2px, 1px)", true)]
    [InlineData("random(fixed 0.5, 1px, 50%)", true)]
    [InlineData("random-item(auto, 1px, )", true)]
    [InlineData("random-item(var(--k), 1px)", true)]
    [InlineData("random()", false)]
    [InlineData("random(1px)", false)]
    [InlineData("random(1px, 2px,)", false)]
    [InlineData("random(10deg, 20deg)", false)]
    [InlineData("random(foo, 1px, 2px)", false)]
    [InlineData("random(fixed -1, 1px, 2px)", false)]
    [InlineData("random(fixed calc(random(fixed 0, 0, 1)), 1px, 2px)", false)]
    [InlineData("random(property-scoped ua-width-1, 1px, 2px)", false)]
    [InlineData("random-item()", false)]
    [InlineData("random-item(auto)", false)]
    [InlineData("random-item(, 1px)", false)]
    [InlineData("random-item(auto, {1px} 2px)", false)]
    public void Checks_the_arguments_at_parse_time(string value, bool valid)
    {
        string width = Styles("#a{width:7px;width:" + value + "}").A.GetPropertyValue("width");
        Assert.Equal(valid, width != "7px");
        Assert.Equal(valid, DeclarationSupport.IsSupported("width", CssTree.ParseComponentValueList(value).Values));
    }

    [Theory]
    [InlineData("random(0px, 100px)", "random(element-scoped ua-width-1, 0px, 100px)")]
    [InlineData("random(property-scoped --a element-scoped, 10 * 100px, 200em / 2)", "random(--a element-scoped ua-width, 1000px, 100em)")]
    [InlineData("calc(random(--a, 1px, 2px) + random(property-index-scoped, 1px, 2px))", "calc(random(--a, 1px, 2px) + random(ua-width-2, 1px, 2px))")]
    [InlineData("random(fixed calc(2 / 4), 0%, 100%)", "random(fixed calc(0.5), 0%, 100%)")]
    public void Writes_the_key_out_in_a_specified_value(string value, string expected) =>
        Assert.Equal(expected, SpecifiedValueText.Serialize("width", CssTree.ParseComponentValueList(value).Values));

    [Fact]
    public void A_typed_function_draws_inside_and_an_untyped_one_where_it_is_used()
    {
        const string rules = "@property --x{syntax:'<number>';inherits:false;initial-value:0}@property --y{syntax:'<number>';inherits:false;initial-value:0}"
            + "@function --typed() returns <number>{result:random(element-scoped, 0, 1000000)}@function --untyped(){result:random(element-scoped, 0, 1000000)}";
        ComputedStyle typed = Styles(rules + "#a{--x:--typed();--y:--typed()}").A;
        Assert.NotEqual(Out(typed, "--x"), Out(typed, "--y"));
        ComputedStyle untyped = Styles(rules + "#a{--x:--untyped();--y:--untyped()}").A;
        Assert.Equal(Out(untyped, "--x"), Out(untyped, "--y"));
    }

    [Fact]
    public void A_condition_draws_where_it_is_written() =>
        Assert.Equal("yes", Out(Styles("#a{--out:if(style(random(1, 10) < random(11, 30)): yes; else: no)}").A));

    [Fact]
    public void Deep_and_long_values_stay_bounded()
    {
        string deep = string.Concat(Enumerable.Repeat("random(fixed calc(", 3000)) + "1" + string.Concat(Enumerable.Repeat("), 1, 2)", 3000));
        string items = string.Concat(Enumerable.Repeat("random-item(", 3000)) + "a" + string.Concat(Enumerable.Repeat(", b)", 3000));
        string keys = string.Concat(Enumerable.Repeat("random-item(var(--z), ", 3000)) + "1" + new string(')', 3000);
        Styles("#a{width:" + deep + ";--z:fixed 0;height:" + items + ";top:" + keys + "}");
    }
}

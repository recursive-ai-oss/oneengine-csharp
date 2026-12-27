using System.Linq;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Parsing;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Css;

/// <summary><c>if()</c>, the conditional substitution function of CSS Values 5.</summary>
public class IfSubstitutionTests
{
    private static string? Computed(string declarations, string rules = "", StyleContext? context = null)
    {
        Document doc = Document.Parse(
            "<style>" + rules + "div{--x:3;--y:red}#t{--out:" + declarations + "}</style><div><div id=t data-a=5>t</div></div>");
        DocumentStyles styles = DocumentStyles.Create(doc, context, new StyleSourceOptions());
        Node target = doc.Root.DescendantElements.Last();
        return styles.GetStyle(target).TryGetCustomProperty("--out", out string value) ? value : null;
    }

    [Theory]
    [InlineData("if(style(--x: 3): yes)", "yes")]
    [InlineData("if(style(--x: 0): yes; else: no;)", "no")]
    [InlineData("if(style(--x): yes)", "yes")]
    [InlineData("if(style(--none): yes)", "")]
    [InlineData("if( style( --x: 0 ) : yes ;  else :  no )", "no")]
    [InlineData("a if(else: b) c", "a b c")]
    [InlineData("if(else: if(style(--y: red): deep))", "deep")]
    [InlineData("if(not style(--x: 0): yes; else: no)", "yes")]
    [InlineData("if(style(--x: 3) and style(--y: red): yes; else: no)", "yes")]
    [InlineData("if(style(--x: 0) or (style(--y: red) and style(--x: 3)): yes; else: no)", "yes")]
    [InlineData("if(style((--x: 3) and (not (--y: red))): yes; else: no)", "no")]
    [InlineData("if(style(5 > 3): yes; else: no)", "yes")]
    [InlineData("if(style(--x >= 4): yes; else: no)", "no")]
    [InlineData("if(style(--x: var(--x)): yes; else: no)", "yes")]
    [InlineData("if(var(--none): a; else: b)", "b")]
    [InlineData("if(invalid or style(--x): a; else: b)", "b")]
    [InlineData("if(supports(display: table-cell): a; else: b)", "a")]
    [InlineData("if(supports(display: nothing): a; else: b)", "b")]
    [InlineData("if(media(width > 1px): a; else: b)", "a")]
    [InlineData("if(media(screen): a; else: b)", "b")]
    public void Chooses_the_first_true_branch(string value, string expected) => Assert.Equal(expected, Computed(value)?.Trim());

    [Theory]
    [InlineData("if(style(--x: 3) yes)")]
    [InlineData("if()")]
    [InlineData("if(: a)")]
    public void A_malformed_function_drops_the_declaration(string value) => Assert.Null(Computed(value));

    [Fact]
    public void A_branch_that_leads_back_is_a_cycle_and_an_untaken_one_is_not()
    {
        Assert.Null(Computed("if(else: var(--out))"));
        Assert.Equal("ok", Computed("if(style(--x: 3): ok; else: var(--out))")?.Trim());
    }

    [Theory]
    [InlineData("if(style(--out): a; else: b)")]
    [InlineData("if(style(not (--out)): a; else: b)")]
    [InlineData("if(style(--out: 3): a; else: b)")]
    public void A_condition_that_asks_for_the_property_itself_is_a_cycle(string value) => Assert.Null(Computed(value));

    [Theory]
    [InlineData("--p:if(style(--x: 3): url(a.png); else: none)", "url(a.png)")]
    [InlineData("--p:if(style(--a: 5): url(a.png); else: none)", null)]
    [InlineData("--p:if(style(--x: attr(data-a type(*))): none; else: url(a.png))", null)]
    public void What_a_tainted_condition_chooses_cannot_be_a_url(string custom, string? image)
    {
        Document doc = Document.Parse("<style>p{--x:3;--a:attr(data-a type(*));" + custom + ";background-image:var(--p)}</style><p data-a=5>a</p>");
        DocumentStyles styles = DocumentStyles.Create(doc, null, new StyleSourceOptions());
        string actual = styles.GetStyle(doc.Root.DescendantElements.Last()).GetComputedValue("background-image");
        Assert.Equal(image is null, actual == "none");
    }

    [Fact]
    public void Ordinary_properties_take_the_chosen_value_and_follow_the_media()
    {
        Document doc = Document.Parse("<style>p{width:if(media(width >= 500px): 10px; else: 20px)}</style><p>a</p><p>b</p>");
        var wide = new StyleContext { Media = MediaFeatures.Default with { Width = 800 } };
        DocumentStyles styles = DocumentStyles.Create(doc, wide, new StyleSourceOptions());
        Node p = doc.Root.DescendantElements.Last();
        Assert.Equal("10px", styles.GetStyle(p).GetComputedValue("width"));
        DocumentStyles narrow = styles.WithContext(wide with { Media = MediaFeatures.Default with { Width = 400 } });
        Assert.Equal("20px", narrow.GetStyle(p).GetComputedValue("width"));
    }

    [Fact]
    public void Deeply_nested_conditions_are_bounded()
    {
        string value = "yes";
        for (int i = 0; i < 40; i++)
        {
            value = "if(" + value + ": a)";
        }

        Assert.Null(Computed(value));
    }
}

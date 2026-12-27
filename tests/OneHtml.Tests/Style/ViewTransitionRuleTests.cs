using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>The <c>@view-transition</c> rule (CSS View Transitions 2 section 8.3).</summary>
public class ViewTransitionRuleTests
{
    private static ViewTransitionRule? Winner(string html) => DocumentStyles.Create(Document.Parse(html)).GetViewTransitionRule();

    [Theory]
    [InlineData("@view-transition{navigation:auto}", "auto")]
    [InlineData("@view-transition{navigation:AUTO;navigation:foo;navigation:none !important;other:1}", "auto")]
    [InlineData("@view-transition{navigation:auto}@view-transition{navigation:none}", "none")]
    [InlineData("@view-transition{navigation:auto}@view-transition{types:a}", "")]
    [InlineData("@layer x,y;@layer y{@view-transition{navigation:auto}}@layer x{@view-transition{navigation:none}}", "auto")]
    [InlineData("@view-transition{navigation:auto}@layer x{@view-transition{navigation:none}}", "auto")]
    [InlineData("@media (min-width:1px){@view-transition{navigation:auto}}@media print{@view-transition{navigation:none}}", "auto")]
    [InlineData("@view-transition{navigation:auto}@view-transition foo{navigation:none}div{@view-transition{navigation:none}}", "auto")]
    public void TheLastRuleOfTheHighestLayerWins(string css, string navigation) =>
        Assert.Equal(navigation, Winner("<style>" + css + "</style>")!.Navigation);

    [Fact]
    public void NoRuleInTheDocumentTreeIsNone()
    {
        Assert.Null(Winner("<style>p{}</style>"));
        Assert.Null(Winner("<div><template shadowrootmode=open><style>@view-transition{navigation:auto}</style></template></div>"));
    }

    [Theory]
    [InlineData("nOnE", "")]
    [InlineData("abc", "abc")]
    [InlineData("   abc \t xyz abc ", "abc|xyz|abc")]
    [InlineData("abc\\ xyz", "abc xyz")]
    [InlineData("abc -uA-something", "abc|-uA-something")]
    [InlineData("abc none", null)]
    [InlineData("abc, def", null)]
    [InlineData("dEfAuLt", null)]
    [InlineData("abc -ua-something", null)]
    [InlineData("123", null)]
    [InlineData("*", null)]
    public void TypesAreIdentifiers(string value, string? types)
    {
        ViewTransitionRule rule = Winner("<style>@view-transition{types: " + value + "}</style>")!;
        Assert.Equal(types, rule.Types is null ? null : string.Join('|', rule.Types));
    }
}

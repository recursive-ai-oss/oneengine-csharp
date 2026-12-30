using OneRender.Image;
using OneRender.Interaction;
using OneRender.TestSupport;
using RecursiveAI.OneHtml.Mutation;

namespace OneRender.Tests;

/// <summary>Computed values of font and inline properties: what a declaration resolves to on an element.</summary>
public class FontAndInlineValueTests
{
    private static string? Computed(string declarations, string property)
    {
        var md = MutableDocument.Parse("<!DOCTYPE html><body><div id=a></div></body>");
        InteractivePage page = InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300 });
        page.Flush();
        MutableNode a = md.GetElementById("a");
        a.SetAttribute("style", declarations);
        page.Flush();
        return page.GetResolvedValue(a, property);
    }

    [Theory]
    [InlineData("baseline-source:first; vertical-align:baseline", "baseline-source", "auto")]
    [InlineData("baseline-source:first; vertical-align:inherit", "baseline-source", "auto")]
    [InlineData("vertical-align:middle; baseline-source:last", "baseline-source", "last")]
    [InlineData("font-family:Ahem; font-family:cursive serif", "font-family", "Ahem")]
    [InlineData("font-family:Ahem; font:16px default", "font-family", "Ahem")]
    [InlineData("font-family:Ahem; font:16px initial", "font-family", "Ahem")]
    [InlineData("initial-letter:1.23 calc(45.6)", "initial-letter", "1.23 46")]
    [InlineData("font-language-override:' en '", "font-language-override", "\" en\"")]
    public void ADeclarationComputesAs(string declarations, string property, string expected) => Assert.Equal(expected, Computed(declarations, property));

    // The value half way, or at the point the easing holds, between two keyframes.
    private static string? At(string property, string from, string to, string progress)
    {
        InteractivePage page = InteractivePage.Create(
            $"<style>@keyframes k{{from{{{property}:{from}}}to{{{property}:{to}}}}} #t{{animation:k 100s linear({progress},{progress}) -50s paused}}</style><div id=t>x</div>",
            new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 200, ViewportHeight = 100 });
        return page.GetResolvedValue(Ix.Id(page, "t"), property);
    }

    [Theory]
    [InlineData("font-palette", "light", "dark", "0.3", "palette-mix(in oklab, light 70%, dark 30%)")]
    [InlineData("font-palette", "normal", "--a", "0.5", "palette-mix(in oklab, normal, --a)")]
    [InlineData("font-palette", "light", "dark", "-2", "light")]
    [InlineData("font-palette", "light", "dark", "1.5", "dark")]
    [InlineData("text-indent", "0px hanging", "50px hanging", "0.3", "15px hanging")]
    [InlineData("tab-size", "0", "10", "-0.3", "0")]
    [InlineData("initial-letter", "normal", "123", "0.5", "123")]
    public void AnAnimationPassesThrough(string property, string from, string to, string progress, string expected) =>
        Assert.Equal(expected, At(property, from, to, progress));
}

using OneRender.Image;
using OneRender.Interaction;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary><c>anchored(fallback)</c> container queries against the position option each box uses (CSS Anchor Positioning 2 §2).</summary>
public class AnchoredQueryTests
{
    private static readonly OneRender.Text.TextFontProvider Fonts = FontProviders.CreateDefault();

    private static InteractivePage Page(out MutableDocument document, string css, string body)
    {
        document = MutableDocument.Parse("<!DOCTYPE html><style>body{margin:0}#a{anchor-name:--a;width:100px;height:100px}"
            + ".c{container-type:anchored;position:absolute;position-anchor:--a;width:100px;height:100px}" + css + "</style><div id=a></div>" + body);
        InteractivePage page = InteractivePage.Create(document, new HtmlPageOptions(Fonts) { ViewportWidth = 600, ViewportHeight = 600 });
        page.Flush();
        return page;
    }

    private static string Read(InteractivePage page, string id, string name)
    {
        DocumentStyles styles = page.FlushStyles();
        ComputedStyle style = styles.GetStyle(styles.Document.GetElementById(id));
        return name.StartsWith('-') ? style.GetPropertyValue(name) : style.GetComputedValue(name);
    }

    [Theory]
    [InlineData("flip-block", "flip-block", true)]
    [InlineData("flip-block", "flip-inline", false)]
    [InlineData("flip-inline flip-block", "flip-inline flip-block", true)]
    [InlineData("flip-inline flip-block", "flip-block flip-inline", false)]
    [InlineData("--b", "--b", true)]
    [InlineData("--b flip-inline", "--b", false)]
    [InlineData("bottom", "bottom", true)]
    [InlineData("bottom", "block-end span-all", true)]
    [InlineData("bottom", "any", true)]
    [InlineData("bottom", "any span-all", true)]
    [InlineData("bottom", "right", false)]
    [InlineData("span-bottom", "span-end any", true)]
    [InlineData("bottom", "flip-block", false)]
    public void TheFallbackInUseAnswers(string fallbacks, string asked, bool matches)
    {
        InteractivePage page = Page(out _, "@position-try --b{position-area:bottom}.c{position-area:top;position-try-fallbacks:" + fallbacks + "}"
            + "#t{--got:no}@container anchored(fallback:" + asked + "){#t{--got:yes}}", "<div class=c><div id=t></div></div>");
        Assert.Equal(matches ? "yes" : "no", Read(page, "t", "--got"));
    }

    [Fact]
    public void TheAnswerFollowsTheOptionAsTheLayoutChanges()
    {
        InteractivePage page = Page(out MutableDocument document, "#a{margin-top:200px}.c{position-area:top;position-try-fallbacks:flip-block}"
            + "#t{--got:unknown}@container anchored(fallback:none){#t{--got:none}}@container anchored(fallback){#t{--got:applied}}",
            "<div class=c><div id=t></div></div>");
        Assert.Equal("none", Read(page, "t", "--got"));
        document.GetElementById("a").SetAttribute("style", "margin-top:0");
        Assert.Equal("applied", Read(page, "t", "--got"));
        document.GetElementById("a").RemoveAttribute("style");
        page.Flush();
    }

    // Anchor Positioning 1 §6: a name comes before its tactics, a position area is in its short form, and a normal order is left out.
    [Theory]
    [InlineData("position-try-fallbacks", "flip-inline flip-x --b, top left, start start", "--b flip-inline flip-x, left top, start")]
    [InlineData("position-try", "normal --b", "--b")]
    [InlineData("position-try", "most-width flip-y", "most-width flip-y")]
    [InlineData("container-type", "anchored size", "size anchored")]
    public void TheComputedValueIsCanonical(string property, string specified, string computed)
    {
        InteractivePage page = Page(out _, "#s{" + property + ":" + specified + "}", "<div id=s></div>");
        Assert.Equal(computed, Read(page, "s", property));
    }
}

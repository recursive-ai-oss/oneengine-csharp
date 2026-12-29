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
    [InlineData("position-try", "most-width none", "most-width none")]
    [InlineData("position-try-order", "normal", "normal")]
    [InlineData("position-try", "most-width flip-y", "most-width flip-y")]
    [InlineData("container-type", "anchored size", "size anchored")]
    public void TheComputedValueIsCanonical(string property, string specified, string computed)
    {
        InteractivePage page = Page(out _, "#s{" + property + ":" + specified + "}", "<div id=s></div>");
        Assert.Equal(computed, Read(page, "s", property));
    }

    [Fact]
    public void TheAnswerFollowsAScroll()
    {
        InteractivePage page = Page(out MutableDocument document, "#a{margin-top:100px}.c{position:fixed;position-area:top;position-try-fallbacks:flip-block}"
            + "#t{--got:unknown}@container anchored(fallback:none){#t{--got:none}}@container anchored(fallback:flip-block){#t{--got:flipped}}",
            "<div class=c><div id=t></div></div><div style=height:3000px></div>");
        page.Advance(0);
        Assert.Equal("none", Read(page, "t", "--got"));
        page.ScrollTo(document.DocumentElement, new ScrollToOptions { Top = 100 });
        page.Advance(16);
        page.Advance(32);
        Assert.Equal("flipped", Read(page, "t", "--got"));
    }

    // A logical keyword of the query is read in the writing mode of the containing block, a self- one in the positioned box's own.
    [Theory]
    [InlineData("bottom right")]
    [InlineData("self-inline-start self-block-end")]
    [InlineData("inline-end block-end")]
    public void TheQueryIsReadInTheFramesOfTheOption(string asked)
    {
        InteractivePage page = Page(out _, "#p{writing-mode:vertical-lr;position:absolute;width:400px;height:400px}#b{direction:rtl;anchor-name:--b;width:100px;height:100px}"
            + ".c{writing-mode:horizontal-tb;direction:rtl;position-anchor:--b;position-area:left;position-try-fallbacks:self-block-end self-inline-start}"
            + "#t{--got:no}@container anchored(fallback:" + asked + "){#t{--got:yes}}", "<div id=p><div id=b></div><div class=c id=c><div id=t></div></div></div>");
        Assert.Equal("yes", Read(page, "t", "--got"));
    }

    // Anchor Positioning 1 §2.3: an anchor in the same containing block is acceptable whether or not that block, itself absolutely
    // positioned, has been placed yet.
    [Theory]
    [InlineData("vertical-lr", 100)]
    [InlineData("vertical-rl", 400)]
    [InlineData("horizontal-tb", 100)]
    public void AnAnchorInAPositionedContainingBlockIsFound(string writingMode, double x)
    {
        InteractivePage page = Page(out _, "#p{position:absolute;width:400px;height:400px;writing-mode:" + writingMode + "}#b{anchor-name:--b;width:100px;height:100px}"
            + "#q{position:absolute;writing-mode:horizontal-tb;width:100px;height:100px;left:anchor(--b right);top:anchor(--b bottom)}", "<div id=p><div id=b></div><div id=q></div></div>");
        var box = page.Layout.GetBoundingClientRect(page.FlushStyles().Document.GetElementById("q"));
        Assert.Equal((x, 200.0), (box.X, box.Y));
    }
}

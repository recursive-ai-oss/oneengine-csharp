using OneRender.Image;
using OneRender.Interaction;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>What animations take from below them: neutral keyframes, sums with the underlying value, and the root's font size.</summary>
public class AnimationUnderlyingValueTests
{
    private static InteractivePage Page(string body) => InteractivePage.Create(
        "<!DOCTYPE html><html><head></head><body>" + body + "</body></html>",
        new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300, AnimationTime = 0 });

    private static PageAnimation Paused(InteractivePage page, AnimationComposite composite, params AnimationKeyframe[] frames)
    {
        PageAnimation a = page.Animate(Ix.Id(page, "t"), frames, new AnimationTiming { Duration = 3000, Fill = AnimationFill.Both }, composite);
        a.Pause();
        return a;
    }

    private static AnimationKeyframe Frame(string property, string value) => new AnimationKeyframe().Set(property, value);

    [Fact]
    public void RemFollowsAnAnimatedRootFontSize()
    {
        InteractivePage p = Page("<style>@keyframes a { from { font-size: 10px } to { font-size: 20px } } :root { font-size: 1px; animation: a steps(2, end) 1000s -500s } #t { width: 1rem }</style><div id=t></div>");
        p.Advance(10);
        Assert.Equal("15px", p.GetResolvedValue(Ix.Id(p, "t"), "width"));
    }

    [Fact]
    public void RemStaysOnTheAnimatedRootFontSizeWhenADescendantIsRestyled()
    {
        var md = RecursiveAI.OneHtml.Mutation.MutableDocument.Parse("<!DOCTYPE html><style>@keyframes a { from { font-size: 10px } to { font-size: 20px } } :root { font-size: 1px; animation: a steps(2, end) 1000s -500s } #t { width: 1rem }</style><div id=t></div>");
        var p = InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300 });
        p.Flush();
        var t = md.GetElementById("t");
        Assert.Equal("15px", p.GetResolvedValue(t, "width"));
        t.SetAttribute("style", "height: 2rem");
        Assert.Equal("15px", p.GetResolvedValue(t, "width"));
        Assert.Equal("30px", p.GetResolvedValue(t, "height"));
    }

    [Fact]
    public void NeutralKeyframeIsWhatTheEffectsBelowLeft()
    {
        InteractivePage p = Page("<div id=t></div>");
        Paused(p, AnimationComposite.Replace, Frame("transform", "translateX(200px)"), Frame("transform", "translateX(200px)"));
        PageAnimation a = Paused(p, AnimationComposite.Replace, Frame("transform", "none"), new AnimationKeyframe());
        a.CurrentTime = 0;
        Assert.Equal("matrix(1, 0, 0, 1, 0, 0)", p.GetAnimatedValue(Ix.Id(p, "t"), "transform"));
        a.CurrentTime = 1500;
        Assert.Equal("matrix(1, 0, 0, 1, 100, 0)", p.GetAnimatedValue(Ix.Id(p, "t"), "transform"));
    }

    [Theory]
    [InlineData("text-emphasis-color", "rgb(128, 128, 128)", "rgb(255, 0, 0)", "rgb(255, 128, 128)")]
    [InlineData("column-rule-color", "rgb(128, 128, 128)", "rgb(255, 0, 0)", "rgb(255, 128, 128)")]
    [InlineData("flood-color", "rgb(128, 128, 128)", "rgb(255, 0, 0)", "rgb(255, 128, 128)")]
    [InlineData("flood-opacity", "0.3", "0.3", "0.6")]
    [InlineData("stroke-linecap", "butt", "square", "square")]
    public void AddedToTheValueBelow(string property, string under, string added, string expected)
    {
        InteractivePage p = Page("<div id=t></div>");
        Paused(p, AnimationComposite.Replace, Frame(property, under), Frame(property, under));
        Paused(p, AnimationComposite.Add, Frame(property, added), Frame(property, added));
        Assert.Equal(expected, p.GetAnimatedValue(Ix.Id(p, "t"), property));
    }

    [Fact]
    public void TransitionGivenAForwardsFillStaysInEffectAfterItsEnd()
    {
        var md = MutableDocument.Parse("<!DOCTYPE html><style>#t { transition: opacity 1s; opacity: 0 } #t.on { opacity: 0.5 }</style><div id=t></div>");
        var page = InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300 });
        page.Flush();
        page.Advance(0);
        MutableNode t = md.GetElementById("t");
        t.SetAttribute("class", "on");
        page.Flush();
        PageAnimation a = page.GetAnimations(t, false)[0];
        a.SetTiming(new AnimationTiming { Duration = 1000, Fill = AnimationFill.Forwards, Easing = "linear" });
        a.CurrentTime = 1000;
        page.Advance(5000);
        Assert.Single(page.GetAnimations(t, false));
        Assert.Equal(AnimationFill.Both, a.GetTiming().Fill);
    }
}

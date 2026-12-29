using OneRender.Image;
using OneRender.Interaction;
using RecursiveAI.OneHtml;
using Xunit;

namespace OneRender.Tests;

/// <summary>
/// Resolved values (CSSOM §9) include the effect of running animations: Web Animations 1 §5.4 and CSS Animations 1 §3 put animated values
/// in the cascade's animation origin, so <c>getComputedStyle()</c> sees them at the page's current animation time.
/// </summary>
public class AnimatedResolvedValueTests
{
    private static InteractivePage Page(string css, string body)
    {
        string html = Ix.Head.Replace("</style>", css + "</style>", StringComparison.Ordinal) + body + "</body></html>";
        return InteractivePage.Create(html, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300, AnimationTime = 0 });
    }

    private static string Opacity(InteractivePage p, string id) => p.GetResolvedValue(Ix.Id(p, id), "opacity")!;

    [Fact]
    public void ASeekedPausedScriptAnimationShowsItsValue()
    {
        InteractivePage p = Page("#box{width:80px;height:80px;opacity:1}", "<div id=box></div>");
        PageAnimation a = p.Animate(Ix.Id(p, "box"),
            [new AnimationKeyframe().Set("opacity", "0"), new AnimationKeyframe().Set("opacity", "1")],
            new AnimationTiming { Duration = 1000, Fill = AnimationFill.Both });
        p.Advance(10);
        a.Pause();
        p.Advance(20);
        a.CurrentTime = 250;
        Assert.Equal("0.25", Opacity(p, "box"));
        a.CurrentTime = 500;
        Assert.Equal("0.5", Opacity(p, "box"));
        a.Cancel();
        Assert.Equal("1", Opacity(p, "box"));
    }

    [Fact]
    public void ACssAnimationShowsItsValueAtTheHostTime()
    {
        InteractivePage p = Page("@keyframes f{from{opacity:0}to{opacity:1}} #a{width:10px;height:10px;animation:f 1s linear both}", "<div id=a></div>");
        p.Advance(0);
        p.Advance(250);
        Assert.Equal("0.25", Opacity(p, "a"));
        p.Advance(750);
        Assert.Equal("0.75", Opacity(p, "a"));
    }

    [Fact]
    public void ACssTransitionShowsItsValueAtTheHostTime()
    {
        InteractivePage p = Page("#a{width:50px;height:50px;opacity:1;transition:opacity 1s linear}#a:hover{opacity:0}", "<div id=a></div>");
        p.HandlePointer(Ix.Move(10, 10, 100));
        p.Advance(100);
        p.Advance(350);
        Assert.Equal("0.75", Opacity(p, "a"));
    }

    [Fact]
    public void GetAnimatedValueNamesOnlyThePropertiesAnEffectDrives()
    {
        InteractivePage p = Page("#box{width:80px;height:80px;opacity:1;color:red}", "<div id=box><span id=in>x</span></div><div id=other></div>");
        Node box = Ix.Id(p, "box");
        Assert.Null(p.GetAnimatedValue(box, "opacity"));
        PageAnimation a = p.Animate(box,
            [new AnimationKeyframe().Set("opacity", "0").Set("color", "rgb(0, 0, 0)"), new AnimationKeyframe().Set("opacity", "1").Set("color", "rgb(100, 100, 100)")],
            new AnimationTiming { Duration = 1000, Fill = AnimationFill.Both });
        p.Advance(10);
        a.Pause();
        p.Advance(20);
        a.CurrentTime = 250;
        Assert.Equal("0.25", p.GetAnimatedValue(box, "OPACITY"));
        Assert.Null(p.GetAnimatedValue(box, "width"));
        Assert.Null(p.GetAnimatedValue(Ix.Id(p, "other"), "opacity"));
        // color inherits: the text inside follows the animated value; opacity does not.
        Assert.Equal("rgb(25, 25, 25)", p.GetAnimatedValue(Ix.Id(p, "in"), "color"));
        Assert.Null(p.GetAnimatedValue(Ix.Id(p, "in"), "opacity"));
        Assert.Null(p.GetAnimatedValue(box, "--x"));
        a.Cancel();
        Assert.Null(p.GetAnimatedValue(box, "opacity"));
    }

    [Fact]
    public void AnAnimatedTransformResolvesToItsMatrix()
    {
        InteractivePage p = Page("#a{width:10px;height:10px}", "<div id=a></div>");
        PageAnimation a = p.Animate(Ix.Id(p, "a"),
            [new AnimationKeyframe().Set("transform", "translateX(0px)"), new AnimationKeyframe().Set("transform", "translateX(100px)")],
            new AnimationTiming { Duration = 1000, Fill = AnimationFill.Both });
        p.Advance(10);
        a.Pause();
        p.Advance(20);
        a.CurrentTime = 500;
        Assert.Equal("matrix(1, 0, 0, 1, 50, 0)", p.GetResolvedValue(Ix.Id(p, "a"), "transform"));
    }

    private static PageAnimation Fade(InteractivePage p, string id, double from = 0, double to = 1)
    {
        PageAnimation a = p.Animate(Ix.Id(p, id),
            [new AnimationKeyframe().Set("opacity", from.ToString(System.Globalization.CultureInfo.InvariantCulture)), new AnimationKeyframe().Set("opacity", to.ToString(System.Globalization.CultureInfo.InvariantCulture))],
            new AnimationTiming { Duration = 1000, Fill = AnimationFill.Both });
        p.Advance(10);
        a.Pause();
        p.Advance(20);
        return a;
    }

    [Fact]
    public void ChangingTheTargetMovesTheEffectToTheNewElement()
    {
        InteractivePage p = Page("div{width:10px;height:10px;opacity:1}", "<div id=a></div><div id=b></div>");
        PageAnimation a = Fade(p, "a");
        a.CurrentTime = 250;
        Assert.Equal("0.25", Opacity(p, "a"));
        Assert.Equal("1", Opacity(p, "b"));
        a.Target = Ix.Id(p, "b");
        Assert.Equal("1", Opacity(p, "a"));
        Assert.Equal("0.25", Opacity(p, "b"));
        Assert.Equal(Ix.Id(p, "b"), a.Target);
        Assert.Single(p.GetAnimations(Ix.Id(p, "b")));
        a.Target = default;
        Assert.Equal("1", Opacity(p, "b"));
        Assert.True(a.Target.IsNull);
        a.Target = Ix.Id(p, "a");
        Assert.Equal("0.25", Opacity(p, "a"));
    }

    [Fact]
    public void ChangingTheTimelineKeepsTheStartTimeOnTheNewTimeline()
    {
        InteractivePage p = Page("div{width:10px;height:10px;opacity:1}", "<div id=a></div>");
        PageAnimation a = p.Animate(Ix.Id(p, "a"),
            [new AnimationKeyframe().Set("opacity", "0"), new AnimationKeyframe().Set("opacity", "1")],
            new AnimationTiming { Duration = 1000, Fill = AnimationFill.Both });
        p.Advance(100);
        p.Advance(600);
        Assert.Equal("0.5", Opacity(p, "a"));
        // The start time (100) stays; the new timeline reads 400 at the host time 600, so 300 ms of the animation are behind it (§4.4.3).
        PageTimeline late = p.CreateTimeline(200);
        a.Timeline = late;
        Assert.Same(late, a.Timeline);
        Assert.Equal(100, a.StartTime);
        Assert.Equal(300, a.CurrentTime, 6);
        Assert.Equal("0.3", Opacity(p, "a"));
        Assert.Throws<ArgumentNullException>(() => a.Timeline = null!);
    }

    [Fact]
    public void CommitStylesGivesTheValueOfTheStackUpToThisAnimation()
    {
        InteractivePage p = Page("div{width:10px;height:10px;opacity:1}", "<div id=a></div>");
        PageAnimation low = Fade(p, "a", 0, 1);
        low.CurrentTime = 250;
        PageAnimation high = Fade(p, "a", 1, 0);
        high.CurrentTime = 250;
        Assert.Equal("0.75", Opacity(p, "a"));
        // The higher animation covers the lower one on the element, but each commits the stack up to itself.
        Assert.Equal([new KeyValuePair<string, string>("opacity", "0.25")], low.ComputeCommitStyles());
        Assert.Equal([new KeyValuePair<string, string>("opacity", "0.75")], high.ComputeCommitStyles());
        Assert.Equal("0.75", Opacity(p, "a"));
        high.Cancel();
        low.Cancel();
        Assert.Empty(low.ComputeCommitStyles());
    }

    [Theory]
    [InlineData("translateX(0px)", "translateX(50px)", "translateX(25px)", "translate(25px, 0px)")]
    [InlineData("translateX(0%)", "translateX(50%)", "translateX(25%)", "translate(25%, 0px)")]
    [InlineData("translateY(0%)", "translateX(50%)", "translate(25%)", "translate(25%, 0px)")]
    [InlineData("translateX(50px)", "translateY(50px)", "translate(25px, 25px)", "translate(25px, 25px)")]
    [InlineData("translateX(50px)", "translateZ(50px)", "translate3d(25px, 0px, 25px)", "translate3d(25px, 0px, 25px)")]
    [InlineData("translateZ(50px)", "translateX(50px)", "translate3d(25px, 0px, 25px)", "translate3d(25px, 0px, 25px)")]
    [InlineData("translateZ(-50px)", "translateZ(50px)", "translateZ(0px)", "translate3d(0px, 0px, 0px)")]
    [InlineData("translate(0%)", "translate(50%)", "translate(25%)", "translate(25%, 0px)")]
    [InlineData("translate(50%)", "translate(100%, 50%)", "translate(75%, 25%)", "translate(75%, 25%)")]
    [InlineData("translate(0%, 50%)", "translate(50%, 100%)", "translate(25%, 75%)", "translate(25%, 75%)")]
    [InlineData("translate3d(0,0,-50px)", "translateZ(50px)", "translate3d(0px, 0px, 0px)", "translate3d(0px, 0px, 0px)")]
    [InlineData("translate(50px, 0px)", "translate(100px, 0px)", "translate(75px)", "translate(75px, 0px)")]
    [InlineData("translate(50px, -50px)", "translate(100px, 50px)", "translate(75px)", "translate(75px, 0px)")]
    [InlineData("rotate(30deg)", "rotate(90deg)", "rotate(60deg)", "rotate(60deg)")]
    [InlineData("rotateZ(30deg)", "rotateZ(90deg)", "rotateZ(60deg)", "rotate3d(0, 0, 1, 60deg)")]
    [InlineData("rotate(0deg)", "rotateZ(90deg)", "rotate3d(0, 0, 1, 45deg)", "rotate3d(0, 0, 1, 45deg)")]
    [InlineData("rotateX(0deg)", "rotateX(90deg)", "rotateX(45deg)", "rotate3d(1, 0, 0, 45deg)")]
    [InlineData("rotate(0deg)", "rotateX(90deg)", "rotate3d(1, 0, 0, 45deg)", "rotate3d(1, 0, 0, 45deg)")]
    [InlineData("scale(1)", "scale(2)", "scale(1.5)", "scale(1.5, 1.5)")]
    [InlineData("scale(1, 3)", "scale(2)", "scale(1.5, 2.5)", "scale(1.5, 2.5)")]
    [InlineData("scaleX(1)", "scaleX(2)", "scaleX(1.5)", "scale(1.5, 1)")]
    [InlineData("scaleY(1)", "scaleY(2)", "scaleY(1.5)", "scale(1, 1.5)")]
    [InlineData("scaleZ(1)", "scaleZ(2)", "scaleZ(1.5)", "scale3d(1, 1, 1.5)")]
    [InlineData("scaleX(2)", "scaleY(2)", "scale(1.5)", "scale(1.5, 1.5)")]
    [InlineData("scaleX(2)", "scaleY(3)", "scale(1.5, 2)", "scale(1.5, 2)")]
    [InlineData("scaleZ(1)", "scale(2)", "scale3d(1.5, 1.5, 1)", "scale3d(1.5, 1.5, 1)")]
    [InlineData("scale(1, 2)", "scale(3, 4)", "scale(2, 3)", "scale(2, 3)")]
    [InlineData("scale3d(1, 2, 3)", "scale3d(4, 5, 6)", "scale3d(2.5, 3.5, 4.5)", "scale3d(2.5, 3.5, 4.5)")]
    [InlineData("scale3d(1, 2, 3)", "scale(4, 5)", "scale3d(2.5, 3.5, 2)", "scale3d(2.5, 3.5, 2)")]
    [InlineData("scale(1, 2)", "scale3d(3, 4, 5)", "scale3d(2, 3, 3)", "scale3d(2, 3, 3)")]
    [InlineData("skewX(0deg)", "skewX(60deg)", "skewX(30deg)", "skewX(30deg)")]
    [InlineData("skewX(0deg)", "skewX(90deg)", "skewX(45deg)", "skewX(45deg)")]
    [InlineData("skewX(0deg)", "skewX(180deg)", "skewX(90deg)", "skewX(90deg)")]
    [InlineData("skew(0deg, 0deg)", "skew(60deg, 60deg)", "skew(30deg, 30deg)", "skew(30deg, 30deg)")]
    [InlineData("skew(45deg, 0deg)", "skew(0deg, 45deg)", "skew(22.5deg, 22.5deg)", "skew(22.5deg, 22.5deg)")]
    [InlineData("perspective(10px)", "perspective(2.5px)", "perspective(4px)", "perspective(4px)")]
    [InlineData("perspective(10px)", "perspective(none)", "perspective(20px)", "perspective(20px)")]
    [InlineData("perspective(none)", "perspective(none)", "perspective(none)", "perspective(none)")]
    [InlineData("matrix(2, 0, 0, 2, 10, 30)", "matrix(4, 0, 0, 6, 14, 10)", "matrix(3, 0, 0, 4, 12, 20)", "matrix(3, 0, 0, 4, 12, 20)")]
    [InlineData("matrix3d(1, 0, 0, 0, 0, 4, 0, 0, 0, 0, 1, 0, 5, 10, 4, 1)", "matrix3d(3, 0, 0, 0, 0, 2, 0, 0, 0, 0, 3, 0, -11, 2, 2, 1)", "matrix3d(2, 0, 0, 0, 0, 3, 0, 0, 0, 0, 2, 0, -3, 6, 3, 1)", "matrix3d(2, 0, 0, 0, 0, 3, 0, 0, 0, 0, 2, 0, -3, 6, 3, 1)")]
    [InlineData("matrix3d(1, 0, 0, 3, 0, 1, 0, 2, 0, 0, 1, 8, 0, 0, 0, 1)", "matrix3d(1, 0, 0, 5, 0, 1, 0, 8, 0, 0, 1, 14, 0, 0, 0, 1)", "matrix3d(1, 0, 0, 4, 0, 1, 0, 5, 0, 0, 1, 11, 0, 0, 0, 1)", "matrix3d(1, 0, 0, 4, 0, 1, 0, 5, 0, 0, 1, 11, 0, 0, 0, 1)")]
    public void AnAnimatedTransformKeepsTheFunctionNames(string from, string to, string committed, string computed)
    {
        InteractivePage p = Page("div{width:10px;height:10px}", "<div id=a></div>");
        PageAnimation a = p.Animate(Ix.Id(p, "a"), [new AnimationKeyframe().Set("transform", from), new AnimationKeyframe().Set("transform", to)], new AnimationTiming { Duration = 1000 });
        a.CurrentTime = 500;
        Assert.Equal([new KeyValuePair<string, string>("transform", committed)], a.ComputeCommitStyles());
        Assert.Equal(computed, p.GetAnimatedComputedValue(Ix.Id(p, "a"), "transform"));
    }

    [Fact]
    public void CommitStylesRefusesATargetThatIsNotRendered()
    {
        InteractivePage p = Page("#a{display:none;opacity:1}", "<div id=a></div>");
        PageAnimation a = p.Animate(Ix.Id(p, "a"), [new AnimationKeyframe().Set("opacity", "0"), new AnimationKeyframe().Set("opacity", "1")], new AnimationTiming { Duration = 1000 });
        Assert.Throws<AnimationStateException>(() => a.ComputeCommitStyles());
    }

    private const string Generated = "@keyframes f{from{opacity:0}to{opacity:1}} #a{width:50px;height:50px} #a::before{content:'x';display:block;opacity:1;animation:f 1s linear both} #a::after{content:'y';opacity:1}";

    private static string Pseudo(InteractivePage p, string id, PseudoElementTarget which) => p.GetResolvedValue(Ix.Id(p, id), "opacity", which)!;

    [Fact]
    public void ACssAnimationOnAGeneratedBoxRunsAndOnlyThatBox()
    {
        InteractivePage p = Page(Generated, "<div id=a></div>");
        p.Advance(0);
        p.Advance(250);
        Assert.Equal("0.25", Pseudo(p, "a", PseudoElementTarget.Before));
        Assert.Equal("1", Pseudo(p, "a", PseudoElementTarget.After));
        Assert.Equal("1", Opacity(p, "a"));
        Assert.Equal("0.25", p.GetAnimatedValue(Ix.Id(p, "a"), "opacity", PseudoElementTarget.Before));
        Assert.Null(p.GetAnimatedValue(Ix.Id(p, "a"), "opacity"));
        // Listed under the element's subtree, not under the element alone.
        Assert.Empty(p.GetAnimations(Ix.Id(p, "a")));
        PageAnimation anim = Assert.Single(p.GetAnimations(Ix.Id(p, "a"), subtree: true));
        Assert.Equal(PseudoElementTarget.Before, anim.PseudoElement);
        Assert.Equal(Ix.Id(p, "a"), anim.Target);
    }

    [Fact]
    public void AScriptAnimationCanTargetAGeneratedBox()
    {
        InteractivePage p = Page(Generated.Replace("animation:f 1s linear both", string.Empty, StringComparison.Ordinal), "<div id=a></div>");
        PageAnimation a = p.Animate(Ix.Id(p, "a"), PseudoElementTarget.After,
            [new AnimationKeyframe().Set("opacity", "0"), new AnimationKeyframe().Set("opacity", "1")],
            new AnimationTiming { Duration = 1000, Fill = AnimationFill.Both });
        p.Advance(10);
        a.Pause();
        p.Advance(20);
        a.CurrentTime = 500;
        Assert.Equal("0.5", Pseudo(p, "a", PseudoElementTarget.After));
        Assert.Equal("1", Pseudo(p, "a", PseudoElementTarget.Before));
        Assert.Equal(PseudoElementTarget.After, a.PseudoElement);
        Assert.Equal([new KeyValuePair<string, string>("opacity", "0.5")], a.ComputeCommitStyles());
        a.SetTarget(Ix.Id(p, "a"), PseudoElementTarget.Before);
        Assert.Equal("1", Pseudo(p, "a", PseudoElementTarget.After));
        Assert.Equal("0.5", Pseudo(p, "a", PseudoElementTarget.Before));
    }

    [Fact]
    public void EventsOfAGeneratedBoxNameTheBox()
    {
        InteractivePage p = Page(Generated, "<div id=a></div>");
        var seen = new List<string>();
        p.Events.AddEventListener(EventTarget.Of(Ix.Id(p, "a")), "animationend", e => seen.Add(((AnimationEvent)e).AnimationName + "|" + ((AnimationEvent)e).PseudoElement + "|" + e.Target));
        p.Advance(0);
        p.Advance(1500);
        Assert.Single(seen);
        Assert.StartsWith("f|::before|", seen[0], StringComparison.Ordinal);
    }
}

/// <summary>An animated font width answers under its name and its legacy name, font-stretch (CSS Fonts 4 section 2.3).</summary>
public class AnimatedFontWidthTests
{
    [Theory]
    [InlineData("font-width")]
    [InlineData("font-stretch")]
    public void AnAnimatedFontWidthAnswersUnderEitherName(string name)
    {
        string html = Ix.Head.Replace("</style>", "@keyframes f{from{font-stretch:100%}to{font-stretch:200%}} #a{animation:f 1s linear both}</style>", StringComparison.Ordinal)
            + "<div id=a>x</div></body></html>";
        InteractivePage p = InteractivePage.Create(html, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300, AnimationTime = 0 });
        p.Advance(0);
        p.Advance(500);
        Assert.Equal("150%", p.GetAnimatedValue(Ix.Id(p, "a"), name));
    }
}

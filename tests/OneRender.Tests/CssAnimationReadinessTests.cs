using OneRender.Image;
using OneRender.Interaction;
using Xunit;

namespace OneRender.Tests;

/// <summary>
/// CSS animations and transitions as script sees them (CSS Animations 2 §2, CSS Transitions 2, Web Animations 1 §4.5.6): pending until
/// the next frame, and listed only while current or in effect.
/// </summary>
public class CssAnimationReadinessTests
{
    private static InteractivePage Page(string css)
    {
        string html = Ix.Head.Replace("</style>", "@keyframes f{from{opacity:0}to{opacity:1}}" + css + "</style>", StringComparison.Ordinal)
            + "<div id=a tabindex=0>x</div></body></html>";
        return InteractivePage.Create(html, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300, AnimationTime = 0 });
    }

    [Fact]
    public void ANewCssAnimationIsPendingUntilTheNextFrame()
    {
        InteractivePage p = Page("#a{animation:f 1s linear}");
        PageAnimation a = Assert.Single(p.GetAnimations());
        Assert.True(a.Pending);
        Assert.Equal("Running", a.PlayState.ToString());
        Assert.True(double.IsNaN(a.StartTime));
        p.Advance(100);
        Assert.False(a.Pending);
        Assert.False(double.IsNaN(a.StartTime));
    }

    [Fact]
    public void ANewTransitionHasNoStartTimeYet()
    {
        InteractivePage p = Page("#a{opacity:1;transition:opacity 1s}#a:focus{opacity:0}");
        p.Advance(0);
        p.Focus(p.Page.Document.GetElementById("a"));
        PageAnimation a = Assert.Single(p.GetAnimations());
        Assert.True(a.Pending);
        Assert.True(double.IsNaN(a.StartTime));
        p.Advance(100);
        Assert.False(a.Pending);
    }

    [Fact]
    public void AStylePauseReplacesAPendingPlay()
    {
        InteractivePage p = Page("#a{animation:f 100s}#a:focus{animation-play-state:paused}");
        PageAnimation a = Assert.Single(p.GetAnimations());
        p.Focus(p.Page.Document.GetElementById("a"));
        p.GetAnimations();
        Assert.Equal("Paused", a.PlayState.ToString());
        Assert.True(a.Pending);
        p.Advance(100);
        Assert.False(a.Pending);
        Assert.Equal("Paused", a.PlayState.ToString());
    }

    // Web Animations 1 section 4.4.8: a play that cancels a pending pause keeps the ready promise, so the animation stays pending.
    [Fact]
    public void AStylePlayBeforeThePauseTookPlaceKeepsTheAnimationPending()
    {
        InteractivePage p = Page("#a{animation:f 100s}#a:focus{animation-play-state:paused}");
        p.Advance(0);
        PageAnimation a = Assert.Single(p.GetAnimations());
        Assert.False(a.Pending);
        p.Focus(p.Page.Document.GetElementById("a"));
        p.GetAnimations();
        Assert.True(a.Pending);
        p.Blur();
        p.GetAnimations();
        Assert.True(a.Pending);
        Assert.Equal("Running", a.PlayState.ToString());
        p.Advance(100);
        Assert.False(a.Pending);
    }

    [Theory]
    [InlineData("scroll(nearest)")]
    [InlineData("scroll(self)")]
    public void AnAnimationOnAnInactiveTimelineStaysPendingAndAsksForNoFrames(string timeline)
    {
        InteractivePage p = Page("#a{animation:f linear;animation-timeline:" + timeline + "}");
        for (int time = 16; time <= 64; time += 16)
        {
            p.Advance(time);
        }

        Assert.True(Assert.Single(p.GetAnimations()).Pending);
        Assert.False(p.IsAnimating);
    }

    [Fact]
    public void AFinishedAnimationThatDoesNotFillIsNotListed()
    {
        InteractivePage p = Page("#a{animation:f 1s linear}");
        p.Advance(0);
        Assert.Single(p.GetAnimations());
        p.Advance(2000);
        Assert.Empty(p.GetAnimations());
    }

    [Fact]
    public void APauseFromStyleLeavesACancelledAnimationIdle()
    {
        InteractivePage p = Page("#a{animation:f 100s}#a:focus{animation-play-state:paused}");
        PageAnimation a = Assert.Single(p.GetAnimations());
        a.Cancel();
        p.Focus(p.Page.Document.GetElementById("a"));
        p.Advance(100);
        Assert.Equal("Idle", a.PlayState.ToString());
    }

    [Fact]
    public void AFinishedTransitionPlayedAgainStartsOver()
    {
        InteractivePage p = Page("#a{opacity:1;transition:opacity 100s linear}#a:focus{opacity:0}");
        p.Advance(0);
        p.Focus(p.Page.Document.GetElementById("a"));
        PageAnimation a = Assert.Single(p.GetAnimations());
        a.Finish();
        p.Advance(100);
        a.Play();
        Assert.Equal("1", p.GetResolvedValue(Ix.Id(p, "a"), "opacity"));
        Assert.Single(p.GetAnimations());
    }
}

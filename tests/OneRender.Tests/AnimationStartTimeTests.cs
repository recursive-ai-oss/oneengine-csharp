using OneRender.Image;
using OneRender.Interaction;
using Xunit;

namespace OneRender.Tests;

/// <summary>
/// Start times of animations that waited for a frame (Web Animations 1 §4.4.8): the start is the time of the frame that made the
/// animation ready, whether that is the first frame of the page or the update whose callbacks made the animation.
/// </summary>
public class AnimationStartTimeTests
{
    private const string Keyframes = "@keyframes s{to{transform:translateX(100px)}}";

    private static InteractivePage Page(string css, double? animationTime = null)
    {
        string html = Ix.Head.Replace("</style>", Keyframes + css + "</style>", StringComparison.Ordinal)
            + "<div id=a tabindex=0 style='width:50px;height:50px'></div><div id=b style='width:50px;height:50px'></div></body></html>";
        return InteractivePage.Create(html, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300, AnimationTime = animationTime });
    }

    private static AnimationKeyframe[] Move() => [new AnimationKeyframe().Set("transform", "translateX(0px)"), new AnimationKeyframe().Set("transform", "translateX(200px)")];

    private static PageAnimation Animate(InteractivePage p, string id) => p.Animate(Ix.Id(p, id), Move(), new AnimationTiming { Duration = 1000 });

    [Fact]
    public void AnAnimationOfTheFirstLoadStartsAtTheFirstFrame()
    {
        InteractivePage p = Page("#a{animation:s 1s linear 1s forwards}");
        p.Advance(400);
        Assert.Equal(400, Assert.Single(p.GetAnimations()).StartTime);
        Assert.Equal(1400, p.NextAnimationFrameTime, 2);
    }

    [Fact]
    public void ATransitionMadeBeforeTheFirstFrameStartsAtIt()
    {
        InteractivePage p = Page("#a{opacity:1;transition:opacity 1s linear}#a:focus{opacity:0}");
        p.Focus(p.Page.Document.GetElementById("a"));
        PageAnimation a = Assert.Single(p.GetAnimations());
        p.Advance(3000);
        Assert.Equal(3000, a.StartTime);
        Assert.Equal(0, a.CurrentTime);
        p.Advance(3500);
        Assert.Equal("0.5", p.GetResolvedValue(Ix.Id(p, "a"), "opacity"));
    }

    [Fact]
    public void AChangeBetweenFramesStartsAtTheNextFrame()
    {
        InteractivePage p = Page("#a{opacity:1;transition:opacity 1s linear}#a:focus{opacity:0}");
        p.Advance(100);
        p.Focus(p.Page.Document.GetElementById("a"));
        PageAnimation a = Assert.Single(p.GetAnimations());
        p.Advance(700);
        Assert.Equal(700, a.StartTime);
    }

    [Fact]
    public void AnAnimationMadeInTheCallbacksOfAFrameStartsAtThatFrame()
    {
        InteractivePage p = Page("#a:focus{animation:s 1s linear}");
        p.Advance(100);
        p.Focus(p.Page.Document.GetElementById("a"));
        PageAnimation script = Animate(p, "b");
        p.StartPendingAnimations();
        Assert.All(p.GetAnimations(), a => Assert.False(a.Pending));
        Assert.All(p.GetAnimations(), a => Assert.Equal(100, a.StartTime));
        Assert.Equal(100, script.StartTime);
        p.Advance(600);
        Assert.Equal(500, script.CurrentTime);
    }

    [Fact]
    public void ARestartInACallbackHearsTheCancelBeforeTheStart()
    {
        InteractivePage p = Page("#a{animation:s 100s linear}");
        var log = new List<string>();
        foreach (string type in (string[])["animationstart", "animationcancel"])
        {
            p.Events.AddEventListener(EventTarget.Of(Ix.Id(p, "a")), type, e => log.Add(e.Type));
        }

        p.Advance(100);
        PageAnimation a = Assert.Single(p.GetAnimations());
        a.Cancel();
        a.Play();
        p.StartPendingAnimations();
        p.Advance(200);
        Assert.Equal(["animationstart", "animationcancel", "animationstart"], log);
    }

    [Fact]
    public void AnimationsStartedTogetherStayTogether()
    {
        InteractivePage p = Page("");
        p.Advance(100);
        PageAnimation first = Animate(p, "a"), second = Animate(p, "b");
        first.Pause();
        second.Pause();
        first.CurrentTime = 500;
        first.Play();
        p.Advance(200);
        second.StartTime = first.StartTime;
        p.Advance(300);
        Assert.Equal(-300, first.StartTime);
        Assert.Equal(first.CurrentTime, second.CurrentTime);
        Assert.Equal(p.GetResolvedValue(Ix.Id(p, "a"), "transform"), p.GetResolvedValue(Ix.Id(p, "b"), "transform"));
    }

    [Fact]
    public void APageRenderedOnceAtALaterTimeIsThatFarIntoItsAnimations()
    {
        InteractivePage p = Page("#a{animation:s 1s linear forwards}", animationTime: 500);
        Assert.Equal("matrix(1, 0, 0, 1, 50, 0)", p.GetResolvedValue(Ix.Id(p, "a"), "transform"));
    }

    [Fact]
    public void AFrameWithNothingWaitingAllocatesNothing()
    {
        InteractivePage p = Page("#a{animation:s 100s linear}");
        p.Advance(16);
        for (int i = 2; i < 10; i++)
        {
            p.Advance(16 * i);
            p.StartPendingAnimations();
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 10; i < 40; i++)
        {
            p.StartPendingAnimations();
        }

        Assert.Equal(before, GC.GetAllocatedBytesForCurrentThread());
    }
}

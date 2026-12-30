using OneRender.Image;
using OneRender.Interaction;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>
/// Animation and transition events are read from what changed between two frames (CSS Animations 1 section 4.2, CSS Transitions 2 section 5),
/// so what script seeks to and back again within one is not told of.
/// </summary>
public class MotionEventFrameTests
{
    private static (InteractivePage Page, MutableNode Target, List<string> Log) Make(string style)
    {
        var md = MutableDocument.Parse("<!DOCTYPE html><style>@keyframes a { to { margin-left: 10px } }</style><div id=t></div>");
        var page = InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300 });
        page.Flush();
        page.Advance(0);
        MutableNode t = md.GetElementById("t");
        var log = new List<string>();
        foreach (string type in new[] { "animationstart", "animationend", "transitionrun", "transitionstart", "transitionend" })
        {
            page.Events.AddEventListener(page.Page.Document.GetElementById("t"), type, e => log.Add(e.Type));
        }

        t.SetAttribute("style", style);
        page.Flush();
        return (page, t, log);
    }

    [Theory]
    [InlineData(150_000)]
    [InlineData(250_000)]
    public void SeekingThereAndBackWithinAFrameTellsNothing(double there)
    {
        (InteractivePage page, MutableNode t, List<string> log) = Make("animation: a 100s 100s");
        page.Advance(16);
        PageAnimation a = page.GetAnimations(t, false)[0];
        a.CurrentTime = there;
        page.Flush();
        a.CurrentTime = 50_000;
        page.Flush();
        page.Advance(32);
        Assert.Empty(log);
    }

    [Fact]
    public void SeekingBeforeTheStartAgainEndsTheAnimationAndItCanStartAgain()
    {
        (InteractivePage page, MutableNode t, List<string> log) = Make("animation: a 100s 100s");
        PageAnimation a = page.GetAnimations(t, false)[0];
        foreach (double time in new double[] { 150_000, 50_000, 150_000 })
        {
            a.CurrentTime = time;
            page.Advance(16);
            page.Advance(32);
        }

        Assert.Equal(["animationstart", "animationend", "animationstart"], log);
    }

    [Fact]
    public void ATransitionFinishedBeforeItsFirstFrameRunsStartsAndEndsInThatOrder()
    {
        (InteractivePage page, MutableNode t, List<string> log) = Make("transition: margin-left 100s 100s");
        t.SetAttribute("style", "transition: margin-left 100s 100s; margin-left: 100px");
        page.Flush();
        page.GetAnimations(t, false)[0].Finish();
        page.Flush();
        page.Advance(16);
        Assert.Equal(["transitionrun", "transitionstart", "transitionend"], log);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CancellingOrDroppingTheTimelineIsNeverAnEnd(bool timeline)
    {
        (InteractivePage page, MutableNode t, List<string> log) = Make("animation: a 100s");
        page.Events.AddEventListener(page.Page.Document.GetElementById("t"), "animationcancel", e => log.Add(e.Type));
        page.Advance(16);
        PageAnimation a = page.GetAnimations(t, false)[0];
        a.CurrentTime = 50;
        if (timeline)
        {
            a.ClearTimeline();
        }
        else
        {
            a.Cancel();
        }

        page.Flush();
        page.Advance(32);
        page.Advance(48);
        Assert.Equal(["animationstart", "animationcancel"], log);
    }
}

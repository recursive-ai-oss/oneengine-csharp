using System.Linq;
using OneRender.Image;
using OneRender.Interaction;
using OneRender.TestSupport;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>
/// What script sees around a seek and right after a style change: a seek of a transition makes no style change event, pending and start
/// time follow the style, and events of a seek backwards keep their listed order and report the boundary crossed.
/// </summary>
public class MotionSeekAndReadTests
{
    private static (InteractivePage Page, MutableDocument Doc, MutableNode Target) Make(string css, string style)
    {
        var md = MutableDocument.Parse("<!DOCTYPE html><style>" + css + "</style><div id=t style='" + style + "'></div>");
        var page = InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300 });
        page.Flush();
        page.Advance(0);
        return (page, md, md.GetElementById("t"));
    }

    private static List<string> Record(InteractivePage page, params string[] types)
    {
        var log = new List<string>();
        foreach (string type in types)
        {
            page.Events.AddEventListener(page.Page.Document.GetElementById("t"), type, e => log.Add(e switch
            {
                AnimationEvent a => FormattableString.Invariant($"{e.Type} {a.ElapsedTime}"),
                TransitionEvent t => FormattableString.Invariant($"{e.Type} {t.ElapsedTime}"),
                _ => e.Type,
            }));
        }

        return log;
    }

    [Fact]
    public void SeekingATransitionLeavesTheStyleChangeToTheNextRead()
    {
        // CSS Transitions 2 section 3: the seek, the change of left and the second seek are one style change, so left reverses from the
        // value the other transition holds after its seek.
        (InteractivePage page, _, MutableNode t) = Make("#t { position: relative }", "left:100px;top:100px;transition:left 100s linear,top 100s linear");
        const string Moving = "transition:left 100s linear,top 100s linear;";
        t.SetAttribute("style", Moving + "left:200px;top:200px");
        PageAnimation[] two = [.. page.GetAnimations(t, false)];
        Assert.Equal(["left", "top"], two.Select(a => a.TransitionProperty));
        two[0].SetKeyframes([]);
        two[1].SetKeyframes([new AnimationKeyframe().Set("left", "100px").Set("top", "100px"), new AnimationKeyframe().Set("left", "400px").Set("top", "200px")]);
        page.Flush();

        two[0].CurrentTime = 50_000;
        t.SetAttribute("style", Moving + "left:100px;top:200px");
        two[1].CurrentTime = 60_000;

        PageAnimation reversed = page.GetAnimations(t, false)[1];
        Assert.Equal("left", reversed.TransitionProperty);
        Assert.Equal(50_000, reversed.GetComputedTiming().ActiveDuration, 1.0);
        Assert.Equal("280px", reversed.GetKeyframes()[0].Values.Single(v => v.Key == "left").Value);
    }

    [Fact]
    public void PendingIsTrueAsSoonAsTheStylePausesTheAnimation()
    {
        // CSS Animations 1 section 3.9 and Web Animations 1 section 4.4.9: the pause is pending until the next frame or a seek.
        (InteractivePage page, _, MutableNode t) = Make("@keyframes a { to { margin-left: 10px } }", "animation: a 100s");
        page.Advance(16);
        PageAnimation a = page.GetAnimations(t, false)[0];
        Assert.False(a.Pending);
        t.SetAttribute("style", "animation: a 100s paused");
        Assert.True(a.Pending);
        Assert.Equal(AnimationPlayState.Paused, a.PlayState);
        a.CurrentTime = 5000;
        Assert.False(a.Pending);
        Assert.True(double.IsNaN(a.StartTime));
        Assert.Equal(5000, a.CurrentTime);
    }

    [Fact]
    public void ReadingPendingAndStartTimeOnASteadyFrameAllocatesNothing()
    {
        (InteractivePage page, _, MutableNode t) = Make("@keyframes a { to { opacity: 0 } }", "width:10px;height:10px;animation: a 10000s");
        page.Advance(16);
        PageAnimation a = page.GetAnimations(t, false)[0];
        double time = 16;
        bool pending = true;
        double start = double.NaN;

        void Frame()
        {
            time += 16;
            page.Advance(time);
            pending = a.Pending;
            start = a.StartTime;
        }

        Allocation.AssertZero(Frame, "advance and read of pending and start time", warmup: 20, iterations: 100);
        Assert.False(pending);
        Assert.False(double.IsNaN(start));
    }

    [Fact]
    public void SeekingAnAnimationBackOverItsWholeEffectListsTheStartFirst()
    {
        (InteractivePage page, _, MutableNode t) = Make("@keyframes a { to { margin-left: 10px } }", "animation: a 100s 100s paused");
        List<string> log = Record(page, "animationstart", "animationend");
        PageAnimation a = page.GetAnimations(t, false)[0];
        a.Finish();
        page.Advance(16);
        log.Clear();
        a.CurrentTime = 0;
        page.Advance(32);
        Assert.Equal(["animationstart 100", "animationend 0"], log);
    }

    [Fact]
    public void SeekingATransitionBackOverItsWholeEffectListsTheStartFirst()
    {
        (InteractivePage page, _, MutableNode t) = Make(string.Empty, "transition: margin-left 100s 100s");
        List<string> log = Record(page, "transitionstart", "transitionend");
        t.SetAttribute("style", "transition: margin-left 100s 100s; margin-left: 100px");
        PageAnimation a = page.GetAnimations(t, false)[0];
        a.CurrentTime = 250_000;
        page.Advance(16);
        log.Clear();
        a.CurrentTime = 0;
        page.Advance(32);
        Assert.Equal(["transitionstart 100", "transitionend 0"], log);
    }

    [Fact]
    public void AnIterationEventGoingBackReportsTheBoundaryCrossed()
    {
        (InteractivePage page, _, MutableNode t) = Make("@keyframes a { to { margin-left: 10px } }", "animation: a 100s 100s 3 paused");
        List<string> log = Record(page, "animationiteration");
        PageAnimation a = page.GetAnimations(t, false)[0];
        a.CurrentTime = 300_000;
        page.Advance(16);
        log.Clear();
        a.CurrentTime = 200_000;
        page.Advance(32);
        Assert.Equal(["animationiteration 200"], log);
    }

    [Fact]
    public void ColumnHeightTransitionsAsALength()
    {
        (InteractivePage page, _, MutableNode t) = Make("#t { column-count: 2 }", "column-height:100px;transition:column-height 100s linear");
        t.SetAttribute("style", "column-height:200px;transition:column-height 100s linear");
        PageAnimation a = page.GetAnimations(t, false)[0];
        a.CurrentTime = 50_000;
        page.Flush();
        Assert.Equal("150px", page.GetResolvedValue(page.Page.Document.GetElementById("t"), "column-height"));
    }
}

using System.Collections.Generic;
using System.Linq;
using OneRender.Image;
using OneRender.Interaction;
using OneRender.Style;
using RecursiveAI.OneEngine.Layout;
using RecursiveAI.OneHtml;

namespace OneRender.Tests;

// Animation Triggers 1: CSS animations played by timeline triggers.
public class TimelineTriggerTests
{
    private const string Head = "<style>body{margin:0}@keyframes grow{from{width:100px}to{width:200px}}" +
        "#s{overflow:hidden;width:200px;height:100px;position:relative}.sp{height:200px}#v{height:20px}.t{height:10px;width:50px}";

    private static InteractivePage Page(string css, string body)
    {
        var page = InteractivePage.Create("<!DOCTYPE html>" + Head + css + "</style>" + body,
            new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 800, ViewportHeight = 600, AnimationTime = 0 });
        page.Advance(16);
        page.Advance(32);
        return page;
    }

    private const string Scroller = "<div id=s><div class=sp></div><div id=v></div><div class=sp></div></div>";

    private static string Width(InteractivePage page, string id = "t") =>
        ComputedStyleSerializer.Get(page.Page.Styled.FindBySource(page.Page.Document.GetElementById(id).Index), "width")!;

    // Runs until the animations of 100 ms have ended.
    private static void Scroll(InteractivePage page, double y)
    {
        page.ScrollElementTo(page.Page.Document.GetElementById("s"), 0, y);
        for (int i = 0; i < 12; i++)
        {
            page.Advance(page.AnimationTime + 16);
        }
    }

    private static AnimationPlayState State(InteractivePage page) => Assert.Single(page.GetAnimations()).PlayState;

    [Fact]
    public void EnteringTheRangePlaysForwardsAndLeavingItPlaysBackwards()
    {
        using var page = Page("#v{timeline-trigger:--g view() contain}.t{animation:grow 100ms linear both;animation-trigger:--g play-forwards play-backwards}",
            Scroller + "<div id=t class=t></div>");
        Assert.Equal(AnimationPlayState.Paused, State(page));
        Assert.Equal("100px", Width(page));
        Assert.False(page.IsAnimating);
        Scroll(page, 160);
        Assert.Equal("200px", Width(page));
        Assert.False(page.IsAnimating);
        Scroll(page, 0);
        Assert.Equal("100px", Width(page));
        Assert.False(page.IsAnimating);
        Scroll(page, 160);
        Assert.Equal("200px", Width(page));
    }

    [Theory]
    [InlineData("", "50px")]
    [InlineData("both", "100px")]
    public void BeforeItsTriggerAnAnimationShowsOnlyABackwardsFill(string fill, string width)
    {
        using var page = Page(".t{animation:grow 100ms linear " + fill + ";animation-trigger:--none play}", "<div id=t class=t></div>");
        Assert.Equal(AnimationPlayState.Paused, State(page));
        Assert.Equal(width, Width(page));
        Assert.False(page.IsAnimating);
    }

    [Fact]
    public void ATriggerDeclaredLaterStartsTheAnimationThatWaitsForIt()
    {
        using var page = Page(".on{timeline-trigger:--g auto}.t{animation:grow 100ms linear both;animation-trigger:--g play-once}", "<div id=v></div><div id=t class=t></div>");
        Assert.Equal(AnimationPlayState.Paused, State(page));
        page.SetAttribute(page.Page.Document.GetElementById("v"), "class", "on");
        for (int i = 0; i < 12; i++)
        {
            page.Advance(page.AnimationTime + 16);
        }

        Assert.Equal("200px", Width(page));
        Assert.Equal(AnimationPlayState.Finished, State(page));
    }

    [Fact]
    public void TriggerScopeKeepsAnOutsideAnimationFromANameDeclaredInside()
    {
        using var page = Page("#w{trigger-scope:--g}#v{timeline-trigger:--g auto}.t{animation:grow 100ms linear both;animation-trigger:--g play}",
            "<div id=w><div id=v></div><div id=in class=t></div></div><div id=out class=t></div>");
        for (int i = 0; i < 12; i++)
        {
            page.Advance(page.AnimationTime + 16);
        }

        Assert.Equal("200px", Width(page, "in"));
        Assert.Equal("100px", Width(page, "out"));
    }

    [Theory]
    [InlineData("--g view()", "view()", "normal", "auto")]
    [InlineData("--g view() contain 0% contain 100% / cover", "view()", "contain", "cover")]
    [InlineData("--g scroll() 10px 20px / auto 30px", "scroll()", "20px", "30px")]
    public void TheShorthandSetsItsLonghands(string value, string source, string end, string activeEnd)
    {
        using var page = Page("#v{timeline-trigger:" + value + "}", "<div id=v></div>");
        string Read(string property) => ComputedStyleSerializer.Get(page.Page.Styled.FindBySource(page.Page.Document.GetElementById("v").Index), property)!;
        Assert.Equal("--g", Read("timeline-trigger-name"));
        Assert.Equal(source, Read("timeline-trigger-source"));
        Assert.Equal(end, Read("timeline-trigger-activation-range-end"));
        Assert.Equal(activeEnd, Read("timeline-trigger-active-range-end"));
    }

    [Fact]
    public void ATriggerWithNoSourceNeverStartsItsAnimation()
    {
        using var page = InteractivePage.Create("<!DOCTYPE html><style>@keyframes anim{from{width:100px}to{width:200px}}#t{width:100px;height:50px;animation:anim 1s both;timeline-trigger:--trigger none;animation-trigger:--trigger play}</style><div id=t></div>",
            new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 800, ViewportHeight = 600, AnimationTime = 0 });
        string use = ComputedStyleSerializer.Get(page.Page.Styled.FindBySource(page.Page.Document.GetElementById("t").Index), "animation-trigger")!;
        Assert.Equal("--trigger play", use);
        PageAnimation animation = Assert.Single(page.GetAnimations());
        Assert.Equal(AnimationPlayState.Paused, animation.PlayState);
        page.Advance(16);
        page.Advance(32);
        Assert.Equal(AnimationPlayState.Paused, animation.PlayState);
    }

    [Fact]
    public void TheAnimationShorthandLeavesTheTriggerAlone()
    {
        using var page = Page(".t{animation-trigger:--g play;animation:grow 100ms linear both}", "<div id=t class=t></div>");
        Assert.Equal("--g play", ComputedStyleSerializer.Get(page.Page.Styled.FindBySource(page.Page.Document.GetElementById("t").Index), "animation-trigger"));
    }

    private static string List(int count, Func<int, string> item) => string.Join(',', Enumerable.Range(0, count).Select(item));

    // More triggers than a page may follow: the ones past the bound never start their animations.
    [Theory]
    [InlineData("--g play --h pause")]
    [InlineData("--g play --g play")]
    public void AnAnimationTakesOneTrigger(string value)
    {
        using var page = Page(".t{animation:grow 100ms linear both;animation-trigger:" + value + "}", "<div id=t class=t></div>");
        Assert.Equal("none", ComputedStyleSerializer.Get(page.Page.Styled.FindBySource(page.Page.Document.GetElementById("t").Index), "animation-trigger"));
    }

    [Fact]
    public void APageFollowsABoundedNumberOfTriggers()
    {
        const int Names = 64, Groups = 170;
        string css = ".w{trigger-scope:all}.d{timeline-trigger:" + List(Names, i => "--g" + i + " auto") + "}"
            + ".t{animation:" + List(Names, _ => "grow 100ms linear both") + ";animation-trigger:" + List(Names, i => "--g" + i + " play") + "}";
        using var page = Page(css, string.Concat(Enumerable.Repeat("<div class=w><div class=d></div><div class=t></div></div>", Groups)));
        for (int i = 0; i < 12; i++)
        {
            page.Advance(page.AnimationTime + 16);
        }

        IReadOnlyList<PageAnimation> animations = page.GetAnimations();
        Assert.Equal(Names * Groups, animations.Count);
        Assert.Equal(10_000, animations.Count(a => a.PlayState == AnimationPlayState.Finished));
        Assert.Equal(Names * Groups - 10_000, animations.Count(a => a.PlayState == AnimationPlayState.Paused));
        Assert.False(page.IsAnimating);
    }

    // Many names that nothing declares, asked from deep in the tree: the search has a bound and nothing runs.
    [Fact]
    public void SearchingForUndeclaredTriggersIsBounded()
    {
        const int Names = 64, Depth = 400, Leaves = 300;
        var body = new System.Text.StringBuilder();
        for (int i = 0; i < Depth; i++)
        {
            body.Append("<div>");
        }

        for (int i = 0; i < Leaves; i++)
        {
            // Its own names, so that no search answers another.
            body.Append("<i style=\"animation-trigger:").Append(List(Names, n => "--n" + i + "-" + n + " play")).Append("\"></i>");
        }

        using var page = Page("i{animation:" + List(Names, _ => "grow 100ms linear") + "}", body.ToString());
        IReadOnlyList<PageAnimation> animations = page.GetAnimations();
        Assert.Equal(Names * Leaves, animations.Count);
        Assert.All(animations, a => Assert.Equal(AnimationPlayState.Paused, a.PlayState));
        Assert.False(page.IsAnimating);
    }

    // A state belongs to a name, not to its place in the list.
    [Fact]
    public void ARenamedTriggerDoesNotInheritAnActiveState()
    {
        using var page = Page("#v{timeline-trigger:--a view() contain 0% contain 100% / cover}#v.b{timeline-trigger-name:--b}#u{animation:grow 100ms linear both;animation-trigger:--a play}.t{animation:grow 100ms linear both;animation-trigger:--b play}",
            Scroller + "<div id=t class=t></div><div id=u></div>");

        // Inside the activation range under the old name, then in the active range only.
        Scroll(page, 160);
        Assert.Equal("200px", Width(page, "u"));
        Scroll(page, 210);
        page.SetAttribute(page.Page.Document.GetElementById("v"), "class", "b");
        Scroll(page, 210);
        Assert.Equal("100px", Width(page));
    }

    private static void Frames(InteractivePage page, int count = 3)
    {
        for (int i = 0; i < count; i++)
        {
            page.Advance(page.AnimationTime + 16);
        }
    }

    [Fact]
    public void PlayForwardsDoesNotStartAFinishedAnimationOver()
    {
        using var page = Page("#v{timeline-trigger:--g view() contain}.t{animation:grow 100ms linear both;animation-trigger:--g play-forwards}",
            Scroller + "<div id=t class=t></div>");
        Scroll(page, 160);
        Assert.Equal(AnimationPlayState.Finished, State(page));
        Scroll(page, 0);
        page.ScrollElementTo(page.Page.Document.GetElementById("s"), 0, 160);
        Frames(page, 1);
        Assert.Equal(AnimationPlayState.Finished, State(page));
        Assert.Equal("200px", Width(page));
    }

    [Fact]
    public void ResetShowsTheStartAndCountsAsNotBegun()
    {
        using var page = Page("#v{timeline-trigger:--g view() contain}.t{animation:grow 100ms linear both;animation-trigger:--g play-forwards reset}",
            Scroller + "<div id=t class=t></div>");
        var events = new List<string>();
        Node target = page.Page.Document.GetElementById("t");
        foreach (string type in new[] { "animationstart", "animationend" })
        {
            page.Events.AddEventListener(EventTarget.Of(target), type, e => events.Add(e.Type));
        }

        Scroll(page, 160);
        Assert.Equal(["animationstart", "animationend"], events);
        events.Clear();
        Scroll(page, 0);
        Assert.Equal(["animationstart", "animationend"], events);
        Assert.Equal("100px", Width(page));
        Assert.False(page.IsAnimating);
        events.Clear();
        Scroll(page, 160);
        Assert.Equal(["animationstart", "animationend"], events);
    }

    [Fact]
    public void AScrollPausesBeforeItsListenersRun()
    {
        using var page = Page("#v{timeline-trigger:--g view() contain}.t{animation:grow 1s linear both;animation-trigger:--g play pause}",
            Scroller + "<div id=t class=t></div>");
        page.DeferScrollEvents = true;
        page.ScrollElementTo(page.Page.Document.GetElementById("s"), 0, 160);
        page.DispatchPendingScrollEvents();
        Frames(page, 5);
        page.ScrollElementTo(page.Page.Document.GetElementById("s"), 0, 0);
        page.DispatchPendingScrollEvents();
        string paused = Width(page);
        Assert.Equal(AnimationPlayState.Paused, State(page));
        Frames(page, 5);
        Assert.Equal(paused, Width(page));
    }

    [Fact]
    public void ACancelledAnimationGivenATriggerInsideItsRangeRuns()
    {
        using var page = Page(
            "#w{timeline-scope:--view}#v{view-timeline:--view}.t{animation:grow 100ms linear forwards;timeline-trigger:--g 150px 200px}",
            "<div id=w>" + Scroller + "<div id=t class=t></div></div>");
        PageAnimation animation = Assert.Single(page.GetAnimations());
        animation.Cancel();
        page.ScrollElementTo(page.Page.Document.GetElementById("s"), 0, 275);
        Frames(page, 5);
        Node target = page.Page.Document.GetElementById("t");
        page.SetAttribute(target, "style", "animation-trigger:--g play-once;timeline-trigger-source:--view");
        Frames(page, 12);
        Assert.Equal("Finished 200px", $"{animation.PlayState} {Width(page)}");
    }

    [Theory]
    [InlineData("--a, --b", "--a, --b")]
    [InlineData("view()", "view()")]
    [InlineData("--a --t / contain", "--a --t / contain")]
    [InlineData("--a none", "--a none")]
    [InlineData("--a view() contain 0% contain 100% / cover 0% cover 100%", "--a view() contain / cover")]
    [InlineData("--a 150px 200px", "--a 150px 200px")]
    [InlineData("--a view() normal normal / cover auto", "--a view() / cover")]
    [InlineData("--a view() entry 0% entry 100%", "--a view() entry")]
    public void TheShorthandTakesANameASourceOrBoth(string value, string written)
    {
        using var page = Page("#v{timeline-trigger:" + value + "}", "<div id=v></div>");
        Assert.Equal(written, ComputedStyleSerializer.Get(page.Page.Styled.FindBySource(page.Page.Document.GetElementById("v").Index), "timeline-trigger"));
    }
}

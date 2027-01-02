using System.Collections.Generic;
using OneRender.Image;
using OneRender.Interaction;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>What script reads and hears of an animation that has finished.</summary>
public class FinishedAnimationChangeTests
{
    [Fact]
    public void AFinishedCssAnimationGivenALongerDurationStartsAgain()
    {
        InteractivePage p = Page("@keyframes k{from{left:0}to{left:10px}}");
        var seen = new List<string>();
        MutableNode a = p.MutableDocument!.GetElementById("a");
        p.Events.AddEventListener(EventTarget.Of(Ix.Id(p, "a")), "animationstart", e => seen.Add(e.Type));
        p.Events.AddEventListener(EventTarget.Of(Ix.Id(p, "a")), "animationend", e => seen.Add(e.Type));
        a.SetAttribute("style", "animation:k 100s");
        PageAnimation animation = p.GetAnimations()[0];
        animation.Finish();
        p.Advance(16);
        p.Advance(32);
        Assert.Equal(["animationstart", "animationend"], seen);
        seen.Clear();
        AnimationTiming timing = animation.GetTiming();
        timing.Duration = 200_000;
        animation.SetTiming(timing);
        p.Advance(48);
        p.Advance(64);
        Assert.Equal(["animationstart"], seen);
    }

    [Fact]
    public void AFinishedTransitionHasNoProgress()
    {
        InteractivePage p = Page("#a{left:0;transition:left 1s}");
        MutableNode a = p.MutableDocument!.GetElementById("a");
        _ = p.GetResolvedValue(a, "left");
        a.SetAttribute("style", "left:10px");
        PageAnimation transition = p.GetAnimations()[0];
        transition.Finish();
        ComputedAnimationTiming timing = transition.GetComputedTiming();
        Assert.True(double.IsNaN(timing.Progress));
        Assert.True(double.IsNaN(timing.CurrentIteration));
    }

    private static InteractivePage Page(string css)
    {
        InteractivePage p = InteractivePage.Create(MutableDocument.Parse("<!DOCTYPE html><style>" + css + "</style><div id=a></div>"), new HtmlPageOptions(FontProviders.CreateDefault()));
        p.Advance(0);
        return p;
    }
}

using System;
using OneRender.Image;
using OneRender.Interaction;
using RecursiveAI.OneEngine.Layout;
using RecursiveAI.OneHtml;

namespace OneRender.Tests;

// Animation Triggers 1 section 6: timeline triggers made by script.
public class ScriptTriggerTests
{
    private const string Html = """
        <!doctype html><style>body{margin:0}#scroller{width:200px;height:200px;overflow:hidden}#content{height:1200px}#box{width:10px;height:10px}</style>
        <div id="scroller"><div id="content"></div></div><div id="box"></div>
        """;

    [Theory]
    [InlineData("abc")]
    [InlineData("10px, 20px")]
    [InlineData("auto")]
    [InlineData("")]
    public void AValueThatIsNoRangeOffsetIsRefusedWhenSet(string value)
    {
        using InteractivePage page = Load();
        PageTimelineTrigger trigger = page.CreateTimelineTrigger();
        Assert.Throws<ArgumentException>(() => trigger.Ranges = [new PageTriggerRange { ActivationStart = value }]);
        Assert.Empty(trigger.Ranges);
    }

    [Fact]
    public void ATriggerTakesOneRangeAndSoManyAnimations()
    {
        using InteractivePage page = Load();
        PageTimelineTrigger trigger = page.CreateTimelineTrigger();
        Assert.Throws<ArgumentException>(() => trigger.Ranges = [new PageTriggerRange(), new PageTriggerRange()]);
        for (int i = 0; i < PageTimelineTrigger.MaxAnimations; i++)
        {
            trigger.AddAnimation(Make(page), AnimationTriggerAction.Play);
        }

        Assert.Throws<AnimationStateException>(() => trigger.AddAnimation(Make(page), AnimationTriggerAction.Play));
        Assert.Equal(PageTimelineTrigger.MaxAnimations, trigger.GetAnimations().Count);
    }

    [Fact]
    public void AnAnimationWaitsPausedAndPlaysWhenTheRangeIsEntered()
    {
        using InteractivePage page = Load();
        PageTimelineTrigger trigger = Trigger(page);
        PageAnimation animation = Make(page);
        trigger.AddAnimation(animation, AnimationTriggerAction.PlayForwards, AnimationTriggerAction.Reset);
        page.Advance(10);
        Assert.Equal(AnimationPlayState.Paused, animation.PlayState);
        Assert.Equal(0, animation.CurrentTime);

        ScrollTo(page, 500);
        page.Advance(20);
        page.Advance(120);
        Assert.Equal(AnimationPlayState.Running, animation.PlayState);
        Assert.True(animation.CurrentTime > 0);

        ScrollTo(page, 0);
        page.Advance(130);
        page.Advance(140);
        Assert.Equal(AnimationPlayState.Paused, animation.PlayState);
        Assert.Equal(0, animation.CurrentTime);
    }

    [Fact]
    public void ASecondTriggerIsRefusedAndCancellingDisarms()
    {
        using InteractivePage page = Load();
        PageTimelineTrigger first = Trigger(page), second = Trigger(page);
        PageAnimation animation = Make(page);
        first.AddAnimation(animation, AnimationTriggerAction.Play);
        Assert.Throws<AnimationStateException>(() => second.AddAnimation(animation, AnimationTriggerAction.Play));
        animation.Cancel();
        Assert.Empty(first.GetAnimations());
        second.AddAnimation(animation, AnimationTriggerAction.Play);
        Assert.Single(second.GetAnimations());
    }

    [Fact]
    public void FramesWithAnUnchangedTriggerAllocateNothing()
    {
        using InteractivePage page = Load();
        PageTimelineTrigger trigger = Trigger(page);
        trigger.AddAnimation(Make(page), AnimationTriggerAction.Play, AnimationTriggerAction.Pause);
        double now = 10;
        for (int i = 0; i < 50; i++)
        {
            page.Advance(now += 16);
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 50; i++)
        {
            page.Advance(now += 16);
        }

        Assert.Equal(before, GC.GetAllocatedBytesForCurrentThread());
    }

    [Fact]
    public void ADisposedPagesTriggerIsRefused()
    {
        InteractivePage page = Load();
        PageTimelineTrigger trigger = Trigger(page);
        PageAnimation animation = Make(page);
        page.Dispose();
        Assert.Throws<ObjectDisposedException>(() => trigger.AddAnimation(animation, AnimationTriggerAction.Play));
        Assert.Throws<ObjectDisposedException>(() => trigger.Ranges = []);
    }

    private static PageTimelineTrigger Trigger(InteractivePage page)
    {
        PageTimelineTrigger trigger = page.CreateTimelineTrigger();
        trigger.Ranges = [new PageTriggerRange { Timeline = page.CreateScrollTimeline(ById(page, "scroller")), ActivationStart = "400px", ActivationEnd = "600px" }];
        return trigger;
    }

    private static InteractivePage Load() => InteractivePage.Create(Html, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 800, ViewportHeight = 600, AnimationTime = 0 });

    private static Node ById(InteractivePage page, string id) => page.Page.Document.GetElementById(id);

    private static PageAnimation Make(InteractivePage page) => page.Animate(
        ById(page, "box"), [new AnimationKeyframe().Set("opacity", "0"), new AnimationKeyframe().Set("opacity", "1")], new AnimationTiming { Duration = 100_000, Fill = AnimationFill.Both }, play: false);

    private static void ScrollTo(InteractivePage page, double y) => page.ScrollElementTo(ById(page, "scroller"), 0, y);
}

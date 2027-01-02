using OneRender.Image;
using OneRender.Interaction;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>Keyframe values in font-relative units follow the animated element to where script moves it (Web Animations 1 section 5.3.3).</summary>
public class MovedAnimationTargetTests
{
    [Fact]
    public void EmKeyframesFollowTheFontSizeOfEachNewParent()
    {
        var md = MutableDocument.Parse("<!DOCTYPE html><div id=a style='font-size:10px'></div><div id=c style='font-size:20px'></div>");
        var page = InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300 });
        page.Flush();
        page.Advance(0);
        MutableNode moved = md.CreateElement("div");
        PageAnimation a = page.Animate(moved, [new AnimationKeyframe().Set("margin-left", "10em"), new AnimationKeyframe().Set("margin-left", "20em")],
            new AnimationTiming { Duration = 1000 });
        a.Pause();
        a.CurrentTime = 500;
        md.GetElementById("a").AppendChild(moved);
        Assert.Equal("150px", page.GetResolvedValue(moved, "margin-left"));
        md.GetElementById("c").AppendChild(moved);
        Assert.Equal("300px", page.GetResolvedValue(moved, "margin-left"));
    }

    // Web Animations 1: setting an effect's target makes no style change event, so a transition starting later runs from the style before it.
    [Fact]
    public void SettingTheTargetMakesNoStyleChangeEvent()
    {
        var md = MutableDocument.Parse("<!DOCTYPE html><div id=a></div><div id=b></div><div id=c></div>");
        using var page = InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300, AnimationTime = 0 });
        page.Advance(16);
        PageAnimation a = page.Animate(md.GetElementById("a"), [new AnimationKeyframe().Set("opacity", "0"), new AnimationKeyframe().Set("opacity", "1")],
            new AnimationTiming { Duration = 1000 });
        page.Advance(32);
        MutableNode b = md.GetElementById("b");
        b.SetAttribute("style", "opacity:.5");
        a.SetTargetElement(md.GetElementById("c"));
        b.SetAttribute("style", "transition:opacity 10s linear;opacity:0");
        page.Advance(48);
        Assert.Equal("1", page.GetResolvedValue(b, "opacity"));
        Assert.Equal(2, page.GetAnimations().Count);
    }
}

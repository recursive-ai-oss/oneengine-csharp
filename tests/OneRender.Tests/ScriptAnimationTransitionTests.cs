using OneRender.Image;
using OneRender.Interaction;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>Transitions beside script animations (CSS Transitions 1 section 3, Web Animations 1 section 6.2).</summary>
public class ScriptAnimationTransitionTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void NoTransitionStartsUnderAScriptAnimation(int made)
    {
        var md = MutableDocument.Parse("<!DOCTYPE html><body><div id=log></div></body>");
        InteractivePage page = InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300 });
        page.Flush();
        page.Advance(0);
        MutableNode t = md.CreateElement("div");
        md.GetElementById("log").AppendChild(t);
        t.SetAttribute("style", "transition: opacity 100s");
        Assert.Equal("1", page.GetResolvedValue(t, "opacity"));
        var kf = new[] { new AnimationKeyframe().Set("opacity", "0"), new AnimationKeyframe().Set("opacity", "1") };
        PageAnimation? cover = null;
        if (made == 0)
        {
            page.Animate(t, kf, new AnimationTiming { Duration = 100000 });
            page.Advance(16);
        }
        else if (made == 1)
        {
            cover = page.Animate(t, kf, new AnimationTiming { Duration = 100000 }, play: false);
        }

        t.SetAttribute("style", "transition: opacity 100s; opacity: 0.5");
        if (made == 2)
        {
            cover = page.Animate(t, kf, new AnimationTiming { Duration = 100000 }, play: false);
        }

        cover?.Play();
        page.Advance(32);
        page.Flush();
        page.Advance(48);
        Assert.Equal(AnimationOrigin.Script, Assert.Single(page.GetAnimations(t, false)).Origin);
    }
}

using OneRender.Image;
using OneRender.Interaction;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>A running discrete transition ends when a new value arrives and discrete transitions are no longer allowed (CSS Transitions 1 section 3).</summary>
public class TransitionBehaviorChangeTests
{
    [Fact]
    public void ANewValueUnderNormalBehaviorCancelsTheDiscreteTransition()
    {
        var md = MutableDocument.Parse("<!DOCTYPE html><div id=t style='transition: position 1s allow-discrete; position: relative'></div>");
        var page = InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300 });
        page.Flush();
        page.Advance(0);
        MutableNode t = md.GetElementById("t");
        page.GetResolvedValue(t, "position");
        t.SetAttribute("style", "transition: position 1s allow-discrete; position: static");
        Assert.Single(page.GetAnimations(t, false));
        t.SetAttribute("style", "transition: position 1s; position: absolute");
        Assert.Equal("absolute", page.GetResolvedValue(t, "position"));
        Assert.Empty(page.GetAnimations(t, false));
    }
}

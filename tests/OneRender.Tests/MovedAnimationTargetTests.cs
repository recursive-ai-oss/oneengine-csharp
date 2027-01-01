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
}

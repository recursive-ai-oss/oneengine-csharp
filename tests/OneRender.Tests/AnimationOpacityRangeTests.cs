using OneRender.Image;
using OneRender.Interaction;
using Xunit;

namespace OneRender.Tests;

/// <summary>Opacities outside 0 to 1 in keyframes are interpolated as written and clamped where the value is used.</summary>
public class AnimationOpacityRangeTests
{
    [Theory]
    [InlineData("-0.5", "2")]
    [InlineData("-50%", "200%")]
    public void InterpolatesBeforeItClamps(string from, string to)
    {
        InteractivePage page = InteractivePage.Create("<!DOCTYPE html><div id=t></div>",
            new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300, AnimationTime = 0 });
        PageAnimation a = page.Animate(Ix.Id(page, "t"), [new AnimationKeyframe().Set("opacity", from), new AnimationKeyframe().Set("opacity", to)],
            new AnimationTiming { Duration = 1000, Fill = AnimationFill.Both });
        a.Pause();
        a.CurrentTime = 500;
        Assert.Equal("0.75", page.GetAnimatedValue(Ix.Id(page, "t"), "opacity"));
        a.CurrentTime = 0;
        Assert.Equal("0", page.GetAnimatedValue(Ix.Id(page, "t"), "opacity"));
        a.CurrentTime = 1000;
        Assert.Equal("1", page.GetAnimatedValue(Ix.Id(page, "t"), "opacity"));
    }
}

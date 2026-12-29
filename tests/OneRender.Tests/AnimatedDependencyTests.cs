using System;
using OneRender.Image;
using OneRender.Interaction;
using Xunit;

namespace OneRender.Tests;

/// <summary>Values that are worked out from an animated value follow it: var() in a shorthand, registered properties, em and lh.</summary>
public class AnimatedDependencyTests
{
    private static InteractivePage Page(string css) => InteractivePage.Create(
        "<style>" + css + "</style><div id=target></div>",
        new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300, AnimationTime = 0 });

    private static string? Read(InteractivePage p, string property) => p.GetResolvedValue(Ix.Id(p, "target"), property);

    [Theory]
    [InlineData("<length>", "20px)")]
    [InlineData("*", "var(--x))")]
    [InlineData("<length>", "calc-size(max-content, size * em))")]
    public void AKeyframeValueWithAnUnmatchedBracketIsIgnored(string syntax, string value)
    {
        InteractivePage p = Page($"@property --length{{syntax:'{syntax}';inherits:false;initial-value:5px}}@keyframes a{{from{{--length:{value}}}to{{--length:{value}}}}}#target{{animation:a 10s -5s linear paused}}");
        Assert.Equal("5px", Read(p, "--length"));
    }

    [Fact]
    public void AnAnimationOfTheReservedNameDoesNotFail()
    {
        InteractivePage p = Page("@keyframes a{from{--:1;--length:1px}to{--:2;--length:3px}}#target{--:0;width:var(--length);animation:a 10s -5s linear paused}");
        Assert.NotNull(Read(p, "width"));
    }

    [Fact]
    public void AShorthandWithVarFollowsAnAnimatedProperty()
    {
        InteractivePage p = Page("@property --angle{syntax:'<angle>';inherits:false;initial-value:0deg}@keyframes a{from{--angle:0deg}to{--angle:180deg}}"
            + "#target{animation:a 1000s linear -500s paused;background:linear-gradient(var(--angle), black, white)}");
        Assert.Equal("linear-gradient(90deg, rgb(0, 0, 0), rgb(255, 255, 255))", Read(p, "background-image"));
    }

    [Fact]
    public void ALengthInEmFollowsAnAnimatedFontSize()
    {
        InteractivePage p = Page("@property --length{syntax:'<length>';inherits:false;initial-value:0px}"
            + "@keyframes f{from{font-size:10px;width:10em;--length:10em}to{font-size:20px;width:20em;--length:20em}}#target{font-size:1px;animation:f 10s -5s linear paused}");
        Assert.Equal(Read(p, "width"), Read(p, "--length"));
    }

    [Fact]
    public void AVarInOneAnimationFollowsAnotherAnimation()
    {
        InteractivePage p = Page("@property --test{syntax:'<number>';inherits:false;initial-value:0}@property --static{syntax:'<number>';inherits:false;initial-value:0}"
            + "@property --animated{syntax:'<number>';inherits:false;initial-value:0}#target{--static:100}");
        PageAnimation a = p.Animate(Ix.Id(p, "target"), [new AnimationKeyframe().Set("--test", "var(--static)"), new AnimationKeyframe().Set("--test", "var(--animated)")], new AnimationTiming { Duration = 100 });
        PageAnimation b = p.Animate(Ix.Id(p, "target"), [new AnimationKeyframe().Set("--animated", "200"), new AnimationKeyframe().Set("--animated", "300")], new AnimationTiming { Duration = 100 });
        a.Pause();
        b.Pause();
        b.CurrentTime = 25;
        a.CurrentTime = 25;
        Assert.Equal("131.25", Read(p, "--test"));
        b.CurrentTime = 75;
        Assert.Equal("143.75", Read(p, "--test"));
    }

    [Fact]
    public void ALengthInLhFollowsATransitioningLineHeight()
    {
        InteractivePage p = Page("#target{width:20lh;line-height:10px;transition:line-height 1s linear}#target.lh{line-height:20px}");
        p.SetAttribute(Ix.Id(p, "target"), "class", "lh");
        p.Advance(0);
        p.Advance(500);
        Assert.Equal("300px", Read(p, "width"));
    }
}

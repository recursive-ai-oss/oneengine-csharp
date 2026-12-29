using OneRender.Image;
using OneRender.Interaction;
using Xunit;

namespace OneRender.Tests;

/// <summary>SVG properties whose animated values do not add.</summary>
public class SvgPropertyMotionTests
{
    private static InteractivePage Page(string body) => InteractivePage.Create(
        Ix.Head + body + "</body></html>",
        new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300, AnimationTime = 0 });

    [Fact]
    public void DashArraysDoNotAdd()
    {
        var p = Page("<div id=box style='stroke-dasharray: 5 5'></div>");
        PageAnimation a = p.Animate(Ix.Id(p, "box"),
            [new AnimationKeyframe().Set("stroke-dasharray", "0 5"), new AnimationKeyframe().Set("stroke-dasharray", "10 15")],
            new AnimationTiming { Duration = 1000, Fill = AnimationFill.Both });
        a.Composite = OneRender.Interaction.AnimationComposite.Add;
        p.Advance(10);
        a.Pause();
        p.Advance(20);
        a.CurrentTime = 500;
        Assert.Equal("5px, 10px", p.GetAnimatedValue(Ix.Id(p, "box"), "stroke-dasharray"));
    }
}

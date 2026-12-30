using OneRender.Interaction;
using Xunit;

namespace OneRender.Tests;

/// <summary>
/// Values that reach an element through a running animation: font-relative lengths under an ancestor's running font size, and the
/// paint properties of SVG drawing elements.
/// </summary>
public class InheritedMotionValueTests
{
    [Theory]
    [InlineData("")]
    [InlineData("transition:width 1s linear")]
    public void AFontRelativeLengthFollowsAnAncestorsRunningFontSize(string own)
    {
        InteractivePage p = Ix.Page(
            "<style>#a{font-size:20px;transition:font-size 1s linear}#a.go{font-size:30px}#b{width:1.1em;height:1px;" + own + "}</style>" +
            "<div id=a><div id=b></div></div>");
        p.Advance(0);
        p.SetAttribute(Ix.Id(p, "a"), "class", "go");
        p.Flush();
        p.Advance(0);
        p.Advance(500);
        Assert.Equal("27.5px", p.GetResolvedValue(Ix.Id(p, "b"), "width"));
        p.Advance(2000);
        Assert.Equal("33px", p.GetResolvedValue(Ix.Id(p, "b"), "width"));
    }

    [Theory]
    [InlineData("flood-color", "<filter><feFlood id=a /></filter>")]
    [InlineData("lighting-color", "<filter><feDiffuseLighting id=a /></filter>")]
    [InlineData("stop-color", "<linearGradient><stop id=a /></linearGradient>")]
    public void ADrawingElementAnimatesItsPaintProperties(string property, string drawing)
    {
        InteractivePage p = Ix.Page(
            "<style>@keyframes k{from{" + property + ":rgb(0,0,0)}to{" + property + ":rgb(200,0,0)}}#a{animation:k 1s linear both}</style>" +
            "<svg width=20 height=20>" + drawing + "</svg>");
        p.Advance(0);
        p.Advance(500);
        Assert.Equal("rgb(100, 0, 0)", p.GetAnimatedValue(Ix.Id(p, "a"), property));
    }
}

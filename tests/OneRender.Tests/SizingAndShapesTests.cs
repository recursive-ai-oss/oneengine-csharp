using OneRender.Interaction;
using OneRender.Layout;
using Xunit;

namespace OneRender.Tests;

/// <summary>Stretched block sizes, size containment of controls and images, margin trimming and basic shape text.</summary>
public class SizingAndShapesTests
{
    private const string Reset = "<!DOCTYPE html><style>body{margin:0}div{box-sizing:content-box}</style>";

    private static InteractivePage Page(string body) => Ix.Page(Reset + body, 400, 600);

    private static Rect Box(InteractivePage p, string id) => p.Layout.GetBoundingClientRect(Ix.Id(p, id));

    // CSS Sizing 4 §4.2 and csswg-drafts issue 11044: margins at edges the containing block lets through are ignored.
    [Theory]
    [InlineData("", "", "<i></i>", 100)]
    [InlineData("", "<i style='display:block;overflow:hidden'></i>", "<i style='display:block;overflow:hidden'></i>", 100)]
    [InlineData("border-bottom:5px solid", "", "", 90)]
    [InlineData("padding-top:5px", "", "", 90)]
    [InlineData("display:flow-root", "", "<i style='display:block'></i>", 80)]
    public void AStretchedHeightIgnoresMarginsTheParentLetsThrough(string parent, string before, string after, double expected)
    {
        InteractivePage p = Page("<div style='height:100px;" + parent + "'>" + before + "<div id=t style='height:stretch;margin:10px'></div>" + after + "</div>");
        Assert.Equal(expected, Box(p, "t").Height);
    }

    [Fact]
    public void AStretchedOrthogonalBoxFollowsTheSameRule()
    {
        InteractivePage p = Page("<div style='height:50px;width:50px;border-top:5px solid'><div id=t style='writing-mode:vertical-rl;width:20px;height:stretch;margin:1px 3px 5px 7px'></div></div>");
        Assert.Equal(49, Box(p, "t").Height);
    }

    // CSS Box 4 §3.3.1: a box trimmed whole collapses through, so what is inside it is trimmed too.
    [Fact]
    public void TrimmingReachesInsideSelfCollapsingBoxesOfNoHeight()
    {
        InteractivePage p = Page("<div style='margin-trim:block'><div style='height:50px'></div><div style='height:0;margin:10px 0 20px'><div id=t style='margin:300px 0 100px'></div></div></div>");
        Assert.Equal(50, Box(p, "t").Y);
    }

    // CSS2 §9.5: a line of no width beside a float wider than its block ends at the float in either direction.
    [Theory]
    [InlineData("ltr", "left", 200)]
    [InlineData("rtl", "right", -100)]
    public void ALineOfNoWidthGoesPastAnOversizedFloat(string direction, string side, double expected)
    {
        InteractivePage p = Page("<div dir=" + direction + " style='display:flow-root;width:100px'><div style='float:" + side + ";width:200px;height:50px'></div><span id=t style='display:inline-block;width:0;height:10px'></span></div>");
        Assert.Equal(expected, Box(p, "t").X);
    }

    // CSS Sizing 4 §5.2: min-width: 0 lifts the automatic minimum, so the ratio alone sizes a max-content width.
    [Fact]
    public void AnExplicitMinimumWidthLetsTheRatioSetTheMaxContentWidth()
    {
        InteractivePage p = Page("<div id=t style='aspect-ratio:1;width:max-content;height:0;min-width:0'>X</div>");
        Assert.Equal(0, Box(p, "t").Width);
    }

    // CSS Containment 3 §3.2: inline-size containment acts on the box's own inline axis.
    [Fact]
    public void InlineSizeContainmentOfAVerticalImageTakesItsHeight()
    {
        InteractivePage p = Page("<img id=t style='writing-mode:vertical-lr;contain:inline-size;contain-intrinsic-size:none 50px;width:60px' src=x.png>");
        Assert.Equal(50, Box(p, "t").Height);
    }

    [Fact]
    public void ASizeContainedSelectIsAsSmallAsItsContainIntrinsicSize()
    {
        InteractivePage p = Page("<select id=t style='contain:size;contain-intrinsic-size:0px 0px;padding:0;border:solid'></select>");
        Assert.Equal((6d, 6d), (Box(p, "t").Width, Box(p, "t").Height));
    }

    [Theory]
    [InlineData("circle(at 0 0)", "circle(at 0px 0px)")]
    [InlineData("circle(at left top)", "circle(at 0% 0%)")]
    [InlineData("shape(from 0 0, line to 100% 100%)", "shape(from 0px 0px, line to 100% 100%)")]
    public void AZeroLengthInAShapeStaysALength(string written, string expected)
    {
        InteractivePage p = Page("<div id=t style='clip-path:" + written + "'></div>");
        Assert.Equal(expected, p.GetResolvedValue(Ix.Id(p, "t"), "clip-path"));
    }

    [Fact]
    public void AZeroOverZeroRatioComputesToItself()
    {
        InteractivePage p = Page("<div id=t style='aspect-ratio:0 / 0'></div>");
        Assert.Equal("0 / 0", p.GetResolvedValue(Ix.Id(p, "t"), "aspect-ratio"));
    }

    // CSS Sizing 3 §5.2.2: the parts of a slider say nothing about its width, and beside a percentage width its min-content width is zero.
    [Theory]
    [InlineData("width:50%", 66.5, 135)]
    [InlineData("width:50%;min-width:min-content", 66.5, 135)]
    public void ASliderContributesItsOwnWidth(string style, double width, double shrunk)
    {
        InteractivePage p = Page("<div id=q style='display:inline-block;border:1px solid'><input id=t type=range style='margin:2px;" + style + "'></div>");
        Assert.Equal((width, shrunk), (Box(p, "t").Width, Box(p, "q").Width));
    }
}

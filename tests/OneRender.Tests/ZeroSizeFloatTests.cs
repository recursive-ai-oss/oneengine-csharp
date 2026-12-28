using OneRender.Interaction;
using OneRender.TestSupport;
using Xunit;

namespace OneRender.Tests;

/// <summary>Floats of no width or height, boxes beside floats with negative margins, floated roots and static positions in empty inlines.</summary>
public class ZeroSizeFloatTests
{
    private static OneRender.Layout.Rect Box(InteractivePage p, string id) => p.Layout.GetBoundingClientRect(Ix.Id(p, id));

    [Fact]
    public void ALineKeepsClearOfAFloatOfNoHeightInsideIt()
    {
        InteractivePage p = Ix.Page("<style>body{margin:0}span{display:inline-block;width:300px;height:20px;vertical-align:bottom}</style><div style='width:400px;line-height:0'><div style='float:left;width:10px;height:30px'></div><div style='float:left;clear:left;width:100px;height:0'></div><span></span><span id=t></span></div>", 800, 600);
        Assert.Equal(100, Box(p, "t").X);
    }

    [Theory]
    [InlineData("left", -16, 14, 0, 16)]
    [InlineData("right", -10, 0, 0, 16)]
    public void AFormattingContextBesideAFloatDropsANegativeMargin(string side, int margin, double x, double y, double width)
    {
        InteractivePage p = Ix.Page($"<style>body{{margin:0}}</style><div style='width:30px'><div style='float:{side};width:14px;height:12px'></div><div id=t style='display:flow-root;height:15px;margin-left:{margin}px'></div></div>", 800, 600);
        OneRender.Layout.Rect r = Box(p, "t");
        Assert.Equal((x, y, width), (r.X, r.Y, r.Width));
    }

    [Fact]
    public void AFloatOfNoWidthLeavesANegativeMargin()
    {
        InteractivePage p = Ix.Page("<style>body{margin:0}</style><div style='width:125px'><div style='float:left;width:0;height:50px'></div><div id=t style='display:flow-root;margin-left:-50px;height:100px'></div></div>", 800, 600);
        Assert.Equal((-50, 175), (Box(p, "t").X, Box(p, "t").Width));
    }

    [Fact]
    public void AFloatedRootShrinksAndSitsAtItsSide()
    {
        InteractivePage p = Ix.Page("<style>html{float:right}body{margin:0}</style><div id=t style='width:100px;height:10px'></div>", 800, 600);
        Assert.Equal(700, Box(p, "t").X);
    }

    [Fact]
    public void AnEmptyShiftedInlineMovesTheStaticPosition()
    {
        InteractivePage p = Ix.Page("<style>body{margin:0}</style><div style='position:relative;left:100px;width:100px'><span style='position:relative;left:-100px;top:5px'><div id=t style='position:absolute;display:inline-block;width:10px;height:10px'></div></span></div>", 800, 600);
        Assert.Equal((0, 5), (Box(p, "t").X, Box(p, "t").Y));
    }

    [Fact]
    public void AnInlineAroundAFloatContainsWhatIsPositionedInIt()
    {
        InteractivePage p = Ix.Page("<style>body{margin:0}</style><div><span style='position:relative;padding-left:100px'><div style='float:left'><div id=t style='position:absolute;top:0;left:0;right:0;height:100px'></div></div></span></div>", 800, 600);
        Assert.Equal(100, Box(p, "t").Width);
    }
}

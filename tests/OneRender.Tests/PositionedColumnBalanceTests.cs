using OneRender.Interaction;
using Xunit;

namespace OneRender.Tests;

/// <summary>Balanced columns are as tall as their positioned content asks, also beside in-flow content that is shorter (CSS Break 3 section 5.1).</summary>
public class PositionedColumnBalanceTests
{
    [Fact]
    public void PositionedContentPastShortInFlowContentIsShared()
    {
        InteractivePage p = Ix.Page("<div id=m><div style='position:relative'><div style='height:40px'></div><div style='position:absolute;top:0'>"
            + "<div style='height:200px'></div><div id=b style='height:200px;width:10px'></div></div></div></div>", 800, 600, "#m{columns:2;column-gap:0;width:400px}");
        Assert.Equal(200, p.Layout.GetBoundingClientRect(Ix.Id(p, "m")).Height);
        Assert.Equal((200d, 0d), (p.Layout.GetBoundingClientRect(Ix.Id(p, "b")).X, p.Layout.GetBoundingClientRect(Ix.Id(p, "b")).Y));
    }

    [Fact]
    public void PositionedContentThatFitsTheInFlowHeightDoesNotStretchTheColumns()
    {
        InteractivePage p = Ix.Page("<div id=m><div style='contain:size;height:100px'></div>"
            + "<div style='position:relative;height:100px'><div style='position:absolute;contain:size;height:100px'></div></div>"
            + "<div style='position:relative'><div style='position:absolute;contain:size;height:100px'></div></div></div>", 800, 600,
            "#m{columns:2;width:200px}");
        Assert.Equal(200, p.Layout.GetBoundingClientRect(Ix.Id(p, "m")).Height);
    }

    [Fact]
    public void APositionedBoxInARootColumnIsNotCutAtTheHeightOfTheBodysMargin()
    {
        InteractivePage p = Ix.Page("<div style='position:absolute;width:200px;line-height:100px'>a<br>b<br><span id=c>c</span></div>", 800, 600,
            "html{column-count:1}body{margin:8px;position:relative}");
        double at = p.Layout.GetBoundingClientRect(Ix.Id(p, "c")).Y;
        InteractivePage flat = Ix.Page("<div style='position:absolute;width:200px;line-height:100px'>a<br>b<br><span id=c>c</span></div>", 800, 600,
            "body{margin:8px;position:relative}");
        Assert.Equal(flat.Layout.GetBoundingClientRect(Ix.Id(flat, "c")).Y, at);
    }

    [Fact]
    public void ContentThatCannotBreakInsideAPositionedBoxMakesTheColumnsAsTall()
    {
        InteractivePage p = Ix.Page("<div id=m><div style='contain:size;height:100px'></div><div style='position:relative;height:200px'>"
            + "<div style='position:absolute;width:100%'><div style='height:200px;break-inside:avoid'></div></div></div></div>", 800, 600,
            "#m{columns:2;width:200px}");
        Assert.Equal(200, p.Layout.GetBoundingClientRect(Ix.Id(p, "m")).Height);
    }

    [Fact]
    public void ARowBeforeASpannerInANestedContainerIsAsTallAsItsPositionedContentAsks()
    {
        InteractivePage p = Ix.Page("<div style='columns:2;column-fill:auto;column-gap:0;width:200px;height:100px'>"
            + "<div style='columns:2;column-fill:auto;column-gap:0;height:60px'><div style='position:relative;height:20px'>"
            + "<div style='position:absolute;top:0;width:50px;height:40px'></div></div><div id=s style='column-span:all;height:40px'></div></div></div>", 800, 600, "");
        Assert.Equal(20, p.Layout.GetBoundingClientRect(Ix.Id(p, "s")).Y);
    }
}

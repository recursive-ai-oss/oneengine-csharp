using OneRender.Interaction;
using OneRender.TestSupport;
using Xunit;

namespace OneRender.Tests;

/// <summary>Box Alignment 3 and Flexbox 1 in vertical writing modes, and self-alignment between insets.</summary>
public class BoxAlignmentWritingModeTests
{
    [Theory]
    [InlineData("vertical-lr")]
    [InlineData("vertical-rl")]
    public void JustifySelfSizesABlockThatFlowsTheOtherWay(string writingMode)
    {
        string other = writingMode == "vertical-lr" ? "vertical-rl" : "vertical-lr";
        InteractivePage p = Ix.Page($"<div style='writing-mode:{writingMode};width:40px;height:40px'><div id=t style='writing-mode:{other};justify-self:end'><div style='width:20px;height:20px'></div></div></div>");
        Assert.Equal(20, p.Layout.OffsetHeight(Ix.Id(p, "t")));
        Assert.Equal(20, p.Layout.OffsetTop(Ix.Id(p, "t")));
    }

    [Theory]
    [InlineData("justify-self:start;align-self:stretch", 50, 50)]
    [InlineData("justify-self:stretch;align-self:start", 40, 40)]
    [InlineData("justify-self:stretch;align-self:stretch", 40, 50)]
    public void SelfAlignmentDecidesWhichInsetsSizeABoxWithARatio(string align, int width, int height)
    {
        InteractivePage p = Ix.Page($"<div style='position:relative;width:60px;height:60px'><div id=t style='position:absolute;inset:5px 10px;aspect-ratio:1;min-width:20px;min-height:20px;{align}'></div></div>");
        Assert.Equal(width, p.Layout.OffsetWidth(Ix.Id(p, "t")));
        Assert.Equal(height, p.Layout.OffsetHeight(Ix.Id(p, "t")));
    }

    [Fact]
    public void AVerticalFlexContainerGivesItsLastBaselineFromItsEndmostItem()
    {
        const string Span = "<span style='display:inline-block;width:1em;height:1em'></span>";
        InteractivePage p = Ix.Page(
            "<div style='display:flex;writing-mode:vertical-rl;position:relative;height:200px;line-height:0;font-size:20px;align-items:last baseline'>"
            + $"<div id=a>{Span}</div><div id=b style='display:flex;flex-direction:row-reverse;border:5px solid;padding:10px'><div style='font-size:10px'>{Span}</div><div style='font-size:30px'>{Span}</div></div></div>");
        // The reversed row's endmost item is its first, whose box sits at the right of the 30px wide line.
        Assert.Equal(p.Layout.OffsetLeft(Ix.Id(p, "b")) + 40, p.Layout.OffsetLeft(Ix.Id(p, "a")) + 10);
    }

    [Theory]
    [InlineData("flex-flow:balance wrap-reverse row-reverse", "row-reverse", "wrap-reverse balance", "1")]
    [InlineData("flex-flow:column wrap balance", "column", "balance", "1")]
    [InlineData("flex-wrap:balance wrap;flex-line-count:round(up, calc(7/2))", "row", "balance", "4")]
    [InlineData("flex-line-count:2;flex-line-count:0", "row", "nowrap", "2")]
    public void BalanceParsesInFlexFlowAndTheLineCountTakesMath(string style, string direction, string wrap, string lines)
    {
        InteractivePage p = Ix.Page($"<div id=t style='display:flex;{style}'></div>");
        Assert.Equal(direction, p.GetResolvedValue(Ix.Id(p, "t"), "flex-direction"));
        Assert.Equal(wrap, p.GetResolvedValue(Ix.Id(p, "t"), "flex-wrap"));
        Assert.Equal(lines, p.GetResolvedValue(Ix.Id(p, "t"), "flex-line-count"));
    }

    [Fact]
    public void AGridLineTakesAMathFunctionAndASubgridWithoutAParentGridComputesToNone()
    {
        InteractivePage p = Ix.Page("<div style='display:grid;grid-template-columns:10px 10px'><div id=a style='grid-column:calc(3 - sign(100em - 1px));grid-row:calc(1e100)'></div></div>"
            + "<div id=b style='display:grid;grid-template-columns:subgrid [a]'></div>");
        Assert.Equal("2", p.GetResolvedValue(Ix.Id(p, "a"), "grid-column-start"));
        Assert.Equal("none", p.GetResolvedValue(Ix.Id(p, "b"), "grid-template-columns"));
    }

    [Fact]
    public void StretchFillsAReplacedBoxBetweenInsets()
    {
        InteractivePage p = Ix.Page("<div style='position:relative;width:60px;height:60px'><canvas id=t width=10 height=10 style='position:absolute;inset:5px 10px;justify-self:stretch'></canvas></div>");
        Assert.Equal(40, p.Layout.OffsetWidth(Ix.Id(p, "t")));
        Assert.Equal(40, p.Layout.OffsetHeight(Ix.Id(p, "t")));
    }

    [Fact]
    public void AnOrthogonalItemOfARowSynthesizesItsLastBaselineFromItsBottomEdge()
    {
        InteractivePage p = Ix.Page("<div style='display:flex;align-items:last baseline;position:relative'><div style='height:60px;width:10px'><div style='height:60px;display:inline-block'></div></div>"
            + "<div id=t style='writing-mode:vertical-lr;width:10px;height:10px'></div></div>");
        Assert.Equal(50, p.Layout.OffsetTop(Ix.Id(p, "t")));
    }
}

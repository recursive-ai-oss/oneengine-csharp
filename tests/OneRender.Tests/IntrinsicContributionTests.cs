using OneRender.Interaction;
using Xunit;

namespace OneRender.Tests;

/// <summary>What a box adds to the intrinsic size of the boxes around it (CSS Sizing 3 §5, Sizing 4 §6).</summary>
public class IntrinsicContributionTests
{
    [Theory]
    [InlineData("min-width:calc(160px + 0%)", 160)]
    [InlineData("min-width:200%", 20)]
    public void APercentageInAMinimumResolvesAgainstZero(string min, double expected)
    {
        InteractivePage p = Ix.Page("<div style='width:0'><div id=a style='float:left'><div style='" + min + "'><div style='width:20px;height:10px'></div></div></div></div>");
        Assert.Equal(expected, p.Layout.GetBoundingClientRect(Ix.Id(p, "a")).Width);
    }

    [Fact]
    public void AContainedFlexItemInAColumnStartsFromItsContainIntrinsicHeight()
    {
        const string Item = "border:1px solid;contain:size;contain-intrinsic-size:55px ";
        InteractivePage p = Ix.Page("<div style='display:flex;flex-direction:column;width:100px;height:200px'><div id=a style='" + Item + "11px;flex-grow:3'></div><div id=b style='"
            + Item + "22px;flex-grow:2'></div><div id=c style='" + Item + "33px;flex-grow:1'></div></div>");
        Assert.Equal(77, p.Layout.GetBoundingClientRect(Ix.Id(p, "a")).Height, 1.0);
        Assert.Equal(67, p.Layout.GetBoundingClientRect(Ix.Id(p, "b")).Height, 1.0);
        Assert.Equal(56, p.Layout.GetBoundingClientRect(Ix.Id(p, "c")).Height, 1.0);
    }
}

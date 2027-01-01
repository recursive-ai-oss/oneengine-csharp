using OneRender.Interaction;
using Xunit;

namespace OneRender.Tests;

/// <summary>Flexbox section 4.5 and 9.2: what a replaced item's content and transferred sizes are.</summary>
public class FlexReplacedContentSizeTests
{
    [Fact]
    public void AStatedWidthDoesNotRaiseTheContentSizeOfAReplacedItem()
    {
        InteractivePage p = Ix.Page("<div style='display:flex;width:10px'><canvas id=c width=10 height=10 style='width:100px'></canvas></div>", 600, 600);
        Assert.Equal(10, p.Layout.GetBoundingClientRect(Ix.Id(p, "c")).Width);
    }

    [Fact]
    public void ABorderBoxHeightTransfersThroughTheNaturalRatioByTheContentBox()
    {
        InteractivePage p = Ix.Page("<div style='display:flex'><canvas id=c width=200 height=200 style='box-sizing:border-box;height:150px;border-top:50px solid;border-left:10px solid'></canvas></div>", 600, 600);
        Assert.Equal(110, p.Layout.GetBoundingClientRect(Ix.Id(p, "c")).Width);
    }
}

/// <summary>Flexbox section 4.5: the transferred limits of the cross axis hold the content size too.</summary>
public class FlexReplacedTransferredLimitTests
{
    [Fact]
    public void AMinimumHeightRaisesTheContentSizeOfAWidthStatingItem()
    {
        InteractivePage p = Ix.Page("<div style='display:flex;width:0'><canvas id=c width=10 height=10 style='width:100px;min-height:30px'></canvas></div>", 600, 600);
        Assert.Equal(30, p.Layout.GetBoundingClientRect(Ix.Id(p, "c")).Width);
    }
}

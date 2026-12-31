using OneRender.Image;
using OneRender.Interaction;
using Xunit;

namespace OneRender.Tests;

/// <summary>Grid 2 section 12.1: how long an orthogonal item's lines are taken to be while the columns are sized.</summary>
public class GridOrthogonalEstimateTests
{
    [Theory]
    // The rows' maxima, held to the grid's own height.
    [InlineData("minmax(100px, 200px)", 75)]
    [InlineData("minmax(auto, 200px)", 75)]
    // A maximum below the grid's height is the estimate.
    [InlineData("minmax(auto, 100px)", 100)]
    public void AFixedRowMaximumIsHeldToTheGridsHeight(string rows, double width)
    {
        InteractivePage p = InteractivePage.Create(
            "<!DOCTYPE html><style>#g{display:inline-grid;height:150px;line-height:0;font-size:0;grid:" + rows + " / auto}#i{writing-mode:vertical-lr;line-height:25px}"
            + "b{display:inline-block;width:25px;height:50px;vertical-align:top}</style><body style='margin:0'><div id=g><div id=i><b></b> <b></b> <b></b> <b></b> <b></b> <b></b> <b></b> <b></b></div></div>",
            new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300 });
        Assert.Equal(width, p.Layout.GetBoundingClientRect(Ix.Id(p, "g")).Width);
    }
}

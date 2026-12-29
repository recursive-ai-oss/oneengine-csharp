using OneRender.Interaction;
using OneRender.TestSupport;
using Xunit;

namespace OneRender.Tests;

/// <summary>CSS Grid 2 §12.1: an orthogonal item's width is measured against rows that include the space align-content puts between them.</summary>
public class GridDistributedAreaEstimateTests
{
    [Theory]
    [InlineData("space-between")]
    [InlineData("space-evenly")]
    public void TheColumnIsSizedForTheSpreadRows(string align)
    {
        InteractivePage p = Ix.Page("<!DOCTYPE html><style>body{margin:0}.g{display:inline-grid;grid-template-rows:50px 50px;height:200px;align-content:" + align
            + "}.i{grid-row:span 2;writing-mode:vertical-lr;line-height:20px;font-size:20px}b{display:inline-block;width:20px;height:60px}</style>"
            + "<div class=g id=g><div class=i><b></b> <b></b></div></div>", 800, 600);
        // Both blocks fit one line of the spread area; the unspread rows are too short for two.
        Assert.Equal(20, p.Layout.GetBoundingClientRect(Ix.Id(p, "g")).Width, 2);
    }
}

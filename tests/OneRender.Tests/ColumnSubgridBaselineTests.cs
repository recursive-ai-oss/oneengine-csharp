using OneRender.Interaction;
using OneRender.TestSupport;
using Xunit;

namespace OneRender.Tests;

/// <summary>CSS Grid 2 §11.6: an item that is a subgrid in columns only takes part in row baseline alignment with its own first baseline.</summary>
public class ColumnSubgridBaselineTests
{
    [Fact]
    public void ItemsAlignOnTheTextInTheirRowsNotOnTheirBottomEdges()
    {
        InteractivePage p = Ix.Page("<!DOCTYPE html><style>body{margin:0;line-height:1}div{display:inline-grid;align-items:baseline;grid-template:30px/60px}"
            + ".s{grid-template:subgrid/repeat(2,30px)}.i{grid-template:auto/subgrid}</style>"
            + "<div><div class=s><div class=i id=a style='font-size:15px'>X</div><div class=i id=b style='font-size:30px'>X</div></div></div>", 800, 600);
        double a = p.Layout.GetBoundingClientRect(Ix.Id(p, "a")).Y, b = p.Layout.GetBoundingClientRect(Ix.Id(p, "b")).Y;
        // The smaller box sits higher than bottom alignment would put it: the two share a text baseline, not a bottom edge.
        Assert.InRange(a - b, 9, 14);
    }
}

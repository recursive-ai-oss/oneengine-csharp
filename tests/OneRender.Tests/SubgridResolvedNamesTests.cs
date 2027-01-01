using OneRender.Interaction;
using OneRender.Layout;
using OneRender.TestSupport;
using Xunit;

namespace OneRender.Tests;

/// <summary>Grid 2 section 9: the resolved track list of a subgrid names every line it spans.</summary>
public class SubgridResolvedNamesTests
{
    [Theory]
    [InlineData("subgrid", "subgrid [] [] [] [] []")]
    [InlineData("subgrid [a] [b]", "subgrid [a] [b] [] [] []")]
    [InlineData("subgrid repeat(auto-fill, [x] [y]) [z] [z]", "subgrid [x] [y] [z] [z] []")]
    [InlineData("subgrid [a] repeat(auto-fill, [y]) [z]", "subgrid [a] [y] [y] [y] [z]")]
    public void OneSetForEachLine(string template, string resolved)
    {
        InteractivePage p = Ix.Page($"<div style='display:grid;grid-template-columns:repeat(4,10px)'><div id=t style='display:grid;grid-column:span 4;grid-template-columns:{template}'></div></div>", 600, 600);
        Assert.Equal(resolved, p.GetResolvedValue(Ix.Id(p, "t"), "grid-template-columns"));
    }

    [Fact]
    public void AnOrthogonalSubgridNamesItsOwnAxis()
    {
        InteractivePage p = Ix.Page("<div style='display:grid;grid-template-columns:repeat(4,10px)'><div id=t style='display:grid;writing-mode:vertical-lr;grid-column:span 4;grid-template-rows:subgrid [a]'></div></div>", 600, 600);
        Assert.Equal("subgrid [a] [] [] [] []", p.GetResolvedValue(Ix.Id(p, "t"), "grid-template-rows"));
    }

    // Grid 2 section 9: an area of the parent that the subgrid covers only in part names the subgrid's own edge.
    [Theory]
    [InlineData("ltr")]
    [InlineData("rtl")]
    public void AParentAreaCutByTheSubgridStillNamesItsEdge(string direction)
    {
        InteractivePage p = Ix.Page($"<div style='display:grid;width:100px;grid-template-areas:\"a a a a a a a a a a\"'>" +
            $"<div style='display:grid;direction:{direction};grid-template-columns:subgrid;grid-column:6 / span 5'><div id=t style='grid-column:a;height:10px'></div></div></div>", 600, 600);
        Rect r = p.Layout.GetBoundingClientRect(Ix.Id(p, "t"));
        Assert.Equal((50, 50), (r.X, r.Width));
    }
}

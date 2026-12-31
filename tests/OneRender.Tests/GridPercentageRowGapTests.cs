using System.Linq;
using OneRender.Image;
using Xunit;

namespace OneRender.Tests;

/// <summary>Box Alignment 3 section 8.1: a percentage row gap of a grid with no definite height.</summary>
public class GridPercentageRowGapTests
{
    // The height is found with the gap counted as zero, and the gap then resolved against it overflows the container, however many times
    // the rows are sized on the way.
    [Fact]
    public void TheGapDoesNotGrowTheGridItResolvesAgainst()
    {
        var boxes = GeometryProbe.LayOut(
            "<!DOCTYPE html><style>body{margin:0}.g{display:grid;width:400px;row-gap:20%;font-size:0}.g>div{height:10px}</style><div class=g><div></div><div></div></div>",
            null, null, 800, 600, FontProviders.ForCurrentThread()).ToDictionary(b => b.Path);
        Assert.Equal(20, boxes["0/1/0"].Height, 6);
        Assert.Equal(14, boxes["0/1/0/1"].Y, 6);
    }
}

using Xunit;

namespace OneRender.Tests;

/// <summary>Unbreakable content that overflows a box into the columns a multi-column container adds for it (CSS Fragmentation 3 section 4.1).</summary>
public class ColumnsMonolithicOverflowTests
{
    [Fact]
    public void AnOverflowColumnReachesToTheEndOfTheUnbreakableBoxInIt()
    {
        // The 25px box holds two unbreakable boxes: the first starts it, so it overflows the first column whole, and the second
        // moves to the next column and overflows that one.
        MulticolTests.Lay l = MulticolTests.Run(
            "<div style='columns:2;column-gap:0;column-fill:auto;height:75px;width:100px'><div style='height:50px'></div>"
            + "<div style='height:25px'><div id=c style='contain:size;height:50px'></div><div id=d style='contain:size;height:100px'></div></div></div>");
        Rect c = Assert.Single(l.Pieces("c"));
        Assert.Equal(50, c.Height, 2);
        Rect d = Assert.Single(l.Pieces("d"));
        Assert.Equal(c.X + 50, d.X, 2);
        Assert.Equal(100, d.Height, 2);
    }
}

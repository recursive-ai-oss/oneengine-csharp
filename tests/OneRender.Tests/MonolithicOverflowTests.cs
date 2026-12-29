using Xunit;

namespace OneRender.Tests;

/// <summary>Monolithic boxes taller than a column (CSS Fragmentation 3 section 4.1), checked on fragment geometry.</summary>
public class MonolithicOverflowTests
{
    private const string Columns = "#m{column-count:2;column-gap:0;column-fill:auto;height:60px;width:100px}";

    [Fact]
    public void ABoxTallerThanItsColumnOverflowsAndTheNextOneStartsTheNextColumn()
    {
        MulticolTests.Lay l = MulticolTests.Run(
            "<div id=m><div id=p style='height:200px'><div id=a style='contain:size;height:100px'></div><div id=b style='contain:size;height:100px'></div></div></div>",
            Columns);
        Assert.Single(l.Pieces("a"));
        Assert.Equal(0, l["a"].Y, 2);
        Assert.Equal(100, l["a"].Height, 2);
        Assert.Equal(50, l["b"].X, 2);
        Assert.Equal(0, l["b"].Y, 2);
        Assert.Equal(100, l.Pieces("p")[0].Height, 2);
        Assert.Equal(2, l.Pieces("p").Length);
    }
}

using Xunit;

namespace OneRender.Tests;

/// <summary>Positioned content that reaches columns its grouping box does not (CSS Fragmentation 3 section 5.1).</summary>
public class ColumnsGroupedContentTests
{
    [Theory]
    [InlineData("opacity:0.5")]
    [InlineData("transform:translateX(0)")]
    public void TheBoxHasAnEmptyFragmentInEveryColumnItsContentReaches(string style)
    {
        MulticolTests.Lay l = MulticolTests.Run(
            "<div id=m><div id=g style='position:relative;" + style + "'><div style='position:absolute;width:100%;height:300px'></div></div></div>",
            "#m{column-count:3;column-gap:0;column-fill:auto;height:100px;width:300px}");
        var pieces = l.Pieces("g");
        Assert.Equal(3, pieces.Length);
        Assert.All(pieces, p => Assert.Equal(0, p.Height, 2));
    }
}

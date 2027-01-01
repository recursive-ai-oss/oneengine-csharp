using OneRender.Interaction;
using Xunit;

namespace OneRender.Tests;

/// <summary>Flexbox section 9.8: when percentages inside an item of an auto-height column resolve.</summary>
public class FlexColumnDefiniteTests
{
    [Theory]
    [InlineData("flex:1 1 auto;height:100px", 100)]
    [InlineData("flex:1 1 100px", 100)]
    [InlineData("flex:1 1 content;height:100px", 0)]
    [InlineData("flex:0 0 content;height:100px", 0)]
    [InlineData("flex:1 1 100%;height:100px", 0)]
    [InlineData("flex:1 1 auto;min-height:100px", 0)]
    public void OnlyADefiniteBasisMakesTheFlexedHeightDefinite(string item, double expected)
    {
        InteractivePage p = Ix.Page("<div style='display:flex;flex-direction:column'><div style='" + item + "'><div id=c style='height:100%'></div><div style='height:40px'></div></div></div>", 600, 600);
        Assert.Equal(expected, p.Layout.GetBoundingClientRect(Ix.Id(p, "c")).Height);
    }
}

using OneRender.Interaction;
using OneRender.Tests.Support;
using Xunit;

namespace OneRender.Tests;

/// <summary>Flexbox section 8.3: only an item whose computed cross size is auto is stretched; a sizing keyword is not auto.</summary>
public class FlexStretchKeywordTests
{
    [Theory]
    [InlineData("height:fit-content", 30)]
    [InlineData("height:max-content", 30)]
    [InlineData("height:min-content", 30)]
    [InlineData("height:auto", 200)]
    public void ARowItemWithASizingKeywordKeepsItsContentHeight(string css, double expected)
    {
        InteractivePage p = Ix.Page("<div style='display:flex;height:200px'><div id=c style='" + css + "'><div style='height:30px'></div></div></div>", 600, 600);
        Assert.Equal(expected, p.Layout.GetBoundingClientRect(Ix.Id(p, "c")).Height);
    }

    [Theory]
    [InlineData("width:fit-content", 30)]
    [InlineData("width:max-content", 30)]
    [InlineData("width:auto", 200)]
    public void AColumnItemWithASizingKeywordKeepsItsContentWidth(string css, double expected)
    {
        InteractivePage p = Ix.Page("<div style='display:flex;flex-direction:column;width:200px'><div id=c style='" + css + "'><div style='width:30px;height:5px'></div></div></div>", 600, 600);
        Assert.Equal(expected, p.Layout.GetBoundingClientRect(Ix.Id(p, "c")).Width);
    }

    // CSS Sizing 4 section 4.2 with Flexbox section 9.4: a stretch minimum or maximum cross size fills the item's line once that has its size.
    [Theory]
    [InlineData("max-height:100px", "height:500px;max-height:stretch", 90)]
    [InlineData("max-height:100px", "height:0;min-height:stretch", 50)]
    [InlineData("height:50px;flex-wrap:wrap", "height:55px;max-height:stretch", 50)]
    public void AStretchLimitFillsTheLine(string container, string item, double expected)
    {
        InteractivePage p = Ix.Page("<div style='display:flex;" + container + "'><div id=c style='margin:5px 0;" + item + "'></div><div style='height:60px'></div></div>", 600, 600);
        Assert.Equal(expected, p.Layout.GetBoundingClientRect(Ix.Id(p, "c")).Height);
    }

    // CSS Sizing 3 section 5.1: a keyword minimum or maximum height of replaced content is the height its width gives.
    [Theory]
    [InlineData("display:flex", "width:max-content;height:0;min-height:min-content", 50)]
    [InlineData("display:flex", "width:max-content;height:100px;max-height:max-content", 50)]
    [InlineData("display:flex;flex-direction:column", "width:max-content;height:0;min-height:max-content", 50)]
    [InlineData("display:flex;flex-direction:column", "width:max-content;height:100px;max-height:max-content", 50)]
    [InlineData("display:block", "max-width:30px;height:500px;max-height:fit-content", 30)]
    public void AReplacedBoxKeepsItsKeywordHeightLimit(string container, string item, double expected)
    {
        InteractivePage p = Ix.Page("<div style='" + container + "'><canvas id=c width=50 height=50 style='display:block;" + item + "'></canvas></div>", 600, 600);
        Assert.Equal(expected, p.Layout.GetBoundingClientRect(Ix.Id(p, "c")).Height);
    }
}

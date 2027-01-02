using OneRender.Interaction;
using OneRender.TestSupport;
using Xunit;

namespace OneRender.Tests;

/// <summary>CSS Box Alignment 3 section 7.1: <c>align-content</c> of a block container, also inside columns.</summary>
public class BlockAlignContentColumnTests
{
    [Theory]
    [InlineData("center", 40, 15)]
    [InlineData("last baseline", 40, 30)]
    [InlineData("end", 5, 0)]
    public void TheContentIsAligned(string align, double height, double top)
    {
        InteractivePage p = Ix.Page("<div style='columns:2'><div style='break-inside:avoid;display:flow-root;height:" + (height + 10) + "px'>"
            + "<div style='display:flow-root;height:" + height + "px;align-content:" + align + "'><div id=t style='height:10px'></div></div></div></div>", 600, 600);
        Assert.Equal(top, p.Layout.GetBoundingClientRect(Ix.Id(p, "t")).Y);
    }

    // CSS Box Alignment 3 section 5.3: a caption is a block container too, and a table cell's baseline alignment is vertical-align's.
    [Fact]
    public void ACaptionAlignsItsContent()
    {
        InteractivePage p = Ix.Page("<table style='border-spacing:0;margin:0'><caption style='height:50px;padding:0;align-content:center'><div id=t style='height:10px'></div></caption><tr><td></td></tr></table>", 600, 600);
        Assert.Equal(20, p.Layout.GetBoundingClientRect(Ix.Id(p, "t")).Y);
    }

    [Fact]
    public void ACellsBaselineContentAlignmentLinesUpWithItsRow()
    {
        const string Cells = "<table style='border-spacing:0;font:10px/1 Liberation Sans'><tr><td style='{0};padding:0;height:50px'><div id=a>x</div></td><td style='{0};padding:0;font-size:30px'><div id=b>x</div></td></tr></table>";
        InteractivePage expected = Ix.Page(string.Format(System.Globalization.CultureInfo.InvariantCulture, Cells, "vertical-align:baseline"), 600, 600);
        InteractivePage actual = Ix.Page(string.Format(System.Globalization.CultureInfo.InvariantCulture, Cells, "align-content:baseline"), 600, 600);
        foreach (string id in new[] { "a", "b" })
        {
            Assert.Equal(expected.Layout.GetBoundingClientRect(Ix.Id(expected, id)).Y, actual.Layout.GetBoundingClientRect(Ix.Id(actual, id)).Y);
        }
    }
}

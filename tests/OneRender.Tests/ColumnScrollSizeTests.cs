using OneRender.Image;
using OneRender.Interaction;
using OneRender.Layout;
using OneRender.Tests.Support;
using Xunit;

namespace OneRender.Tests;

// The scroll size of a box whose content is split over columns is measured with the columns laid end to end.
public class ColumnScrollSizeTests
{
    [Theory]
    [InlineData("horizontal-tb", 100, 300)]
    [InlineData("vertical-rl", 300, 100)]
    [InlineData("vertical-lr", 300, 100)]
    public void OverflowSplitOverColumnsIsMeasuredInOnePiece(string mode, int width, int height)
    {
        InteractivePage p = InteractivePage.Create(
            "<!DOCTYPE html><style>#m{width:400px;height:400px;columns:3;writing-mode:" + mode + "}"
            + "#a{inline-size:100px;block-size:100px}#b{inline-size:100px;block-size:300px}</style><div id=m><div id=a><div id=b></div></div></div>",
            new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 800, ViewportHeight = 600 });

        Assert.Equal(width, p.Layout.ScrollWidth(Ix.Id(p, "a")));
        Assert.Equal(height, p.Layout.ScrollHeight(Ix.Id(p, "a")));
        Assert.Equal(width, p.Layout.ScrollWidth(Ix.Id(p, "b")));
        Assert.Equal(height, p.Layout.ScrollHeight(Ix.Id(p, "b")));
    }

    [Theory]
    [InlineData("contain:layout")]
    [InlineData("contain:paint")]
    public void ARelativeBoxInColumnsOfAContainedBoxDoesNotScrollTheDocument(string contain)
    {
        // Containment 2 sections 3.2 and 3.4.
        InteractivePage p = Ix.Page("<!DOCTYPE html><html id=h><div style='columns:2;" + contain
            + "'><div style='height:100px;position:relative;top:600px'></div></div>", 800, 600);

        Assert.Equal(600, p.Layout.ScrollHeight(Ix.Id(p, "h")));
    }
}

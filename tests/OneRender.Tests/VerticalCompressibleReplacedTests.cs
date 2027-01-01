using OneRender.Image;
using OneRender.Interaction;
using OneRender.Layout;
using OneRender.Tests.Support;
using Xunit;

namespace OneRender.Tests;

// A replaced box with a percentage maximum size is compressible in a vertical writing mode as in a horizontal one (CSS Sizing 3 section 5.2.2).
public class VerticalCompressibleReplacedTests
{
    [Theory]
    [InlineData("vertical-lr")]
    [InlineData("vertical-rl")]
    public void APercentageMaximumHeightDoesNotWidenTheGridColumnPastTheGrid(string mode)
    {
        InteractivePage p = InteractivePage.Create(
            "<!DOCTYPE html><body style='margin:0'><div style='display:grid;height:300px;writing-mode:" + mode + "'>"
            + "<canvas id=c width=200 height=400 style='max-height:50%'></canvas></div>",
            new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 800, ViewportHeight = 600 });

        Assert.Equal(75, p.Layout.OffsetWidth(Ix.Id(p, "c")));
        Assert.Equal(150, p.Layout.OffsetHeight(Ix.Id(p, "c")));
    }
}

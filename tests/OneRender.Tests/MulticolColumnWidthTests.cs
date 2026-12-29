using OneRender.Interaction;
using OneRender.TestSupport;
using Xunit;

namespace OneRender.Tests;

/// <summary>Multicol 1 section 3.1: used column widths are at least 1px.</summary>
public class MulticolColumnWidthTests
{
    [Fact]
    public void AZeroColumnWidthIsOnePixel()
    {
        InteractivePage p = Ix.Page("<div style='width:50px;height:100px;column-width:0;column-gap:0'><div id=a style='height:5000px'></div></div>", 800, 600);
        var rects = new Layout.Rect[64];
        Assert.Equal(50, p.Layout.GetClientRects(Ix.Id(p, "a"), rects));
        Assert.Equal(1, rects[0].Width, 2);
    }
}

using OneRender.Image;
using OneRender.Interaction;
using OneRender.Painting;
using OneRender.TestSupport;
using Xunit;

namespace OneRender.Tests;

/// <summary>A percentage in a transform on an svg child is of a viewport that layout sizes (CSS Transforms 1 section 6).</summary>
public class SvgViewportPercentTransformTests
{
    [Theory]
    [InlineData(200)]
    [InlineData(100)]
    public void TranslatePercentagesFollowTheSizeOfTheSvg(int size)
    {
        var images = new ImageStore(static _ => null);
        HtmlPage page = HtmlPage.Create($"<body style='margin:0'><div style='width:{size}px;height:{size}px'><svg width='100%' height='100%' style='display:block'>"
            + "<g style='transform: translate(50%, 50%)'><rect x='-10' y='-10' width='20' height='20' fill='green'/></g></svg></div>",
            new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 200, ViewportHeight = 200, Images = images, Replaced = images });
        var list = new DisplayList();
        page.Paint(list, null);
        RgbaImage pixels = DisplayListRasterizer.Render(list, 200, 200, new RasterOptions { Images = images });
        int center = size / 2;
        Assert.Equal(128, pixels.Pixels[(((center * 200) + center) * 4) + 1]);
        Assert.Equal(0, pixels.Pixels[((center * 200) + center) * 4]);
    }

    [Fact]
    public void AShapeMovedByAPercentageIsReportedWhereItIsDrawn()
    {
        InteractivePage p = Ix.Page("<body style=margin:0><svg width='100%' height=100 style='display:block'><rect id=t width=20 height=20 style='transform:translate(50%, 50%)'/></svg>", 800, 600, "");
        Assert.True(p.Layout.ComputeIntersection(Ix.Id(p, "t"), default, default, default, out IntersectionResult r));
        Assert.Equal(400, r.TargetRect.X);
        Assert.Equal(50, r.TargetRect.Y);
    }
}

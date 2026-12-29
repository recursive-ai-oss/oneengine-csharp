using OneRender.Image;
using OneRender.Interaction;
using OneRender.Painting;
using OneRender.TestSupport;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Mutation;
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

    [Theory]
    [InlineData("<rect id=t width=20 height=20 data-onerender-percent='1 0 0 1 0 1 0 0 0 1' transform='translate(30 40)'/>")]
    [InlineData("<text>&#32;data-onerender-percent=\"1 0 0 1 0 1 0 0 0 1\" transform=\"</text><rect id=t x=30 y=40 width=20 height=20 />")]
    public void NothingAPageWritesPassesForAPercentage(string drawing)
    {
        InteractivePage p = Ix.Page("<body style=margin:0><svg width='100%' height=100 style='display:block'>" + drawing, 800, 600, "");
        Assert.True(p.Layout.ComputeIntersection(Ix.Id(p, "t"), default, default, default, out IntersectionResult r));
        Assert.Equal(30, r.TargetRect.X);
        Assert.Equal(40, r.TargetRect.Y);
    }

    [Fact]
    public void AChangedPercentageIsDrawnAgain()
    {
        // In a viewport of no size both percentages give one matrix, so only what is held beside the markup tells them apart.
        MutableDocument md = MutableDocument.Parse(Ix.Head + "<svg width='100%' height=100 style='display:block'><!-- a > b --><rect width=1 height=1 />"
            + "<rect width=20 height=20 fill=green style='transform:translate(50%, 0)'/></svg></body></html>");
        InteractivePage p = InteractivePage.Create(md, new(FontProviders.CreateDefault()) { ViewportWidth = 200, ViewportHeight = 100 });
        Assert.Equal((true, false), Drawn(p));
        Last(md).SetAttribute("style", "transform:translate(0, 50%)");
        Assert.Equal((false, true), Drawn(p));
    }

    private static (bool Across, bool Down) Drawn(InteractivePage p)
    {
        var list = new RetainedDisplayList();
        p.Repaint(new Painter(), list, new PaintOptions(200, 100));
        RgbaImage pixels = DisplayListRasterizer.Render(list.Current, 200, 100, new RasterOptions());
        bool Green(int x, int y) => pixels.Pixels[(((y * 200) + x) * 4) + 1] == 128 && pixels.Pixels[((y * 200) + x) * 4] == 0;
        return (Green(110, 10), Green(10, 60));
    }

    // The last element of the document.
    private static MutableNode Last(MutableDocument md)
    {
        MutableNode n = md.Root;
        while (true)
        {
            MutableNode child = default;
            for (MutableNode c = n.FirstChild; !c.IsNull; c = c.NextSibling)
            {
                child = c.Kind == NodeKind.Element ? c : child;
            }

            if (child.IsNull)
            {
                return n;
            }

            n = child;
        }
    }
}

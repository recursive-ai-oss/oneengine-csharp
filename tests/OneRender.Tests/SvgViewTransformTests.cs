using OneRender.Image;
using OneRender.Interaction;
using OneRender.Painting;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>SVG 2 section 5.15: the zoom and pan of a document whose root is <c>svg</c>.</summary>
public class SvgViewTransformTests
{
    private static InteractivePage Open(MutableDocument document) =>
        InteractivePage.Create(document, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 300, ViewportHeight = 200 });

    private static MutableDocument Svg() => MutableDocument.ParseXml(
        "<svg xmlns='http://www.w3.org/2000/svg'><rect id='r' width='200' height='160' fill='#008000'/></svg>", "image/svg+xml");

    private static bool Painted(InteractivePage page, int x, int y)
    {
        var list = new RetainedDisplayList();
        page.Repaint(new Painter(), list, new PaintOptions(300, 200));
        RgbaImage image = DisplayListRasterizer.Render(list.Current, 300, 200, new RasterOptions());
        int at = ((y * 300) + x) * 4;
        return image.Pixels[at] == 0 && image.Pixels[at + 1] == 128;
    }

    [Fact]
    public void TheRootIsDrawnAndHitScaledAndMoved()
    {
        MutableDocument document = Svg();
        InteractivePage page = Open(document);
        Assert.True(Painted(page, 150, 120));

        Assert.NotEqual(InputOutcome.None, page.SetSvgViewTransform(0.5f));
        Assert.Equal(0.5f, page.SvgCurrentScale);
        Assert.True(Painted(page, 90, 70));
        Assert.False(Painted(page, 110, 70));
        Assert.False(Painted(page, 90, 90));
        Assert.Equal("r", page.ElementFromPoint(90, 70).GetAttribute("id"));
        Assert.NotEqual("r", page.ElementFromPoint(150, 120).GetAttribute("id"));

        // A later restyle of the root keeps the view.
        document.DocumentElement!.SetAttribute("style", "color: red");
        page.Flush();
        Assert.True(Painted(page, 90, 70));
        Assert.False(Painted(page, 110, 70));

        page.SetSvgViewTransform(0.5f, 100, 40);
        Assert.Equal((100f, 40f), (page.SvgCurrentTranslateX, page.SvgCurrentTranslateY));
        Assert.True(Painted(page, 190, 110));
        Assert.False(Painted(page, 90, 30));
        Assert.Equal("r", page.ElementFromPoint(190, 110).GetAttribute("id"));

        page.SetSvgViewTransform(1);
        Assert.Equal(1, page.SvgCurrentScale);
        Assert.True(Painted(page, 150, 120));
        Assert.Equal(InputOutcome.None, page.SetSvgViewTransform(1));
    }

    [Fact]
    public void ADocumentWithAnotherRootKeepsItsView()
    {
        InteractivePage page = Open(MutableDocument.Parse("<!DOCTYPE html><svg></svg>"));
        Assert.Equal(InputOutcome.None, page.SetSvgViewTransform(2));
        Assert.Equal(1, page.SvgCurrentScale);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(-1, 0)]
    [InlineData(float.NaN, 0)]
    [InlineData(float.PositiveInfinity, 0)]
    [InlineData(1, float.NaN)]
    public void AViewThatIsNotFiniteAndPositiveIsRefused(float scale, float x)
    {
        InteractivePage page = Open(Svg());
        Assert.Throws<ArgumentOutOfRangeException>(() => page.SetSvgViewTransform(scale, x));
    }
}

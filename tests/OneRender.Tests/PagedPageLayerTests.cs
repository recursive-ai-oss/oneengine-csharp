using OneRender.Image;
using OneRender.Paged;
using OneRender.Painting;
using Xunit;

namespace OneRender.Tests;

/// <summary>The page context's margins, background and margin boxes (CSS Paged Media 3 sections 3, 5 and 6).</summary>
public class PagedPageLayerTests
{
    private static PagedDocument Doc(string css, Func<string, byte[]?>? resources = null) =>
        PagedDocument.Create("<!DOCTYPE html><style>" + css + "</style><body>x", new PagedOptions(FontProviders.CreateDefault())
        {
            DefaultPage = new PageGeometry(400, 300, 20, 20, 20, 20),
            Resources = resources,
        });

    [Fact]
    public void APageMarginInCentimetresIsWholePixels()
    {
        PageGeometry g = Doc("@page{margin:1cm}").GetPage(0).Geometry;
        Assert.Equal((38.0, 38.0), (g.MarginTop, g.MarginLeft));
    }

    // An image is drawn through an image store; whether the address reaches it whole is what these check.
    [Theory]
    [InlineData("@page{background-image:url('/p.png')}")]
    [InlineData("@page{@top-left{content:'a ' url('/p.png')}}")]
    public void AnImageNamedByThePageContextIsAskedFor(string css)
    {
        var asked = new List<string>();
        var images = new ImageStore(u =>
        {
            asked.Add(u);
            return null;
        });
        PagedDocument d = PagedDocument.Create("<!DOCTYPE html><style>" + css + "</style><body>x", new PagedOptions(FontProviders.CreateDefault())
        {
            DefaultPage = new PageGeometry(400, 300, 20, 20, 20, 20),
            Images = images,
            Replaced = images,
        });
        Assert.NotNull(d.GetPageLayer(0));
        Assert.Contains("/p.png", asked);
        Assert.All(asked, a => Assert.Equal("/p.png", a));
    }

    [Fact]
    public void ALoneCentreMarginBoxTakesTheWholeSide()
    {
        DisplayList layer = Doc("@page{@top-center{content:'';background:#0f0}}").GetPageLayer(0)!;
        RgbaImage image = DisplayListRasterizer.Render(layer, 400, 300);
        int green = 0;
        for (int x = 0; x < 400; x++)
        {
            int p = ((10 * 400) + x) * 4;
            green += image.Pixels[p + 1] == 255 && image.Pixels[p] == 0 ? 1 : 0;
        }

        Assert.Equal(360, green);
    }
}

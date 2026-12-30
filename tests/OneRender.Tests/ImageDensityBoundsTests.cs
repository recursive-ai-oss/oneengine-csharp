using System;
using System.IO;
using System.Threading;
using OneImage;
using OneRender.Image;
using OneRender.Interaction;
using OneRender.Painting;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>A page writes the density of its images (HTML section 4.8.4.3, CSS Images 4 section 2.4): however extreme, sizes stay finite and keep their ratio.</summary>
public class ImageDensityBoundsTests
{
    private const double Largest = 1 << 25;

    [Theory]
    [InlineData("<img id=i srcset='a.png 1e-320x'>")]
    [InlineData("<img id=i srcset='a.png 1e-300x'>")]
    [InlineData("<img id=i srcset='a.png 1e-9x'>")]
    [InlineData("<img id=i srcset='a.png 1e308x'>")]
    [InlineData("<img id=i src=a.png style='content:image-set(url(a.png) 1e-300x)'>")]
    [InlineData("<img id=i src=a.png style='content:image-set(url(a.png) 1e308x)'>")]
    [InlineData("<div id=i style='display:inline-block;content:image-set(url(a.png) calc(1x / 1e300))'></div>")]
    public void AnExtremeDensityGivesAFiniteSizeWithTheImagesRatio(string html)
    {
        var store = new ImageStore(_ => Png());
        var md = MutableDocument.Parse("<!DOCTYPE html><body style='margin:0'>" + html);
        InteractivePage p = InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()) { Images = store, Replaced = store, ViewportWidth = 100, ViewportHeight = 100 });
        Layout.Rect r = p.Layout.GetBoundingClientRect(md.Root.LastChild.LastChild.FirstChild);
        Assert.InRange(r.Width, double.Epsilon, Largest);
        Assert.Equal(2, r.Width / r.Height, 0.01);
        var list = new DisplayList();
        p.Page.Paint(list, null, CancellationToken.None);
        DisplayListRasterizer.Render(list, 100, 100, new RasterOptions { Images = store }, CancellationToken.None);
    }

    [Theory]
    [InlineData("1e-300x")]
    [InlineData("1e308x")]
    [InlineData("calc(1x / 1e300)")]
    public void AnExtremeDensityOfABackgroundTilePaints(string density)
    {
        byte[] bytes = Png();
        RgbaImage image = HtmlRender.ToImage(
            "<!DOCTYPE html><body style='margin:0'><div style='width:50px;height:50px;background:image-set(url(a.png) " + density + ")'></div><ul style='list-style-image:image-set(url(a.png) " + density + ")'><li>x</ul>",
            new HtmlRenderOptions { Width = 100, Height = 100, Resources = _ => bytes });
        Assert.Equal(100, image.Width);
    }

    private static byte[] Png()
    {
        var pixels = new Rgba32[8 * 4];
        Array.Fill(pixels, new Rgba32(0, 0, 0, 255));
        using var stream = new MemoryStream();
        OneImage.Image.FromPixels<Rgba32>(pixels, 8, 4).Save(stream, OneImage.PngFormat.Instance);
        return stream.ToArray();
    }
}

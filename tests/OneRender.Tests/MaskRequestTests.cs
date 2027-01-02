using System.Collections.Generic;
using System.Linq;
using OneRender.Image;
using OneRender.Interaction;
using OneRender.Layout;
using OneRender.Painting;
using OneRender.Style;
using OneRender.TestSupport;
using OneRender.Tree;
using RecursiveAI.OneHtml;
using Xunit;

namespace OneRender.Tests;

/// <summary>A host is told which style pictures and SVG files are masks, which CSS Masking has requested with CORS.</summary>
public class MaskRequestTests
{
    // A host that keeps apart what it is asked for as a mask and what it is asked for otherwise.
    private sealed class Host : IImageSource, IResourceResolver
    {
        public readonly HashSet<string> Masks = [];
        public readonly HashSet<string> Others = [];
        public string? Svg;

        public bool TryGetImage(string address, out ImageInfo image)
        {
            Others.Add(address);
            image = default;
            return false;
        }

        public bool TryGetImage(string address, bool storedOrientation, ImageRequestKind kind, out ImageInfo image)
        {
            (kind == ImageRequestKind.Mask ? Masks : Others).Add(address);
            image = default;
            return false;
        }

        public bool TryGetSvg(string address, out string? svg)
        {
            Others.Add(address);
            svg = null;
            return false;
        }

        public bool TryGetSvg(string address, ImageRequestKind kind, out string? svg)
        {
            (kind == ImageRequestKind.Mask ? Masks : Others).Add(address);
            svg = address.EndsWith("shapes.svg", System.StringComparison.Ordinal) ? Svg : null;
            return svg is not null;
        }

        public bool TryGetNaturalSize(ReplacedKind kind, System.ReadOnlySpan<char> source, out double width, out double height)
        {
            Others.Add(source.ToString());
            width = height = 0;
            return false;
        }
    }

    private static (InteractivePage Page, Host Host) Show(string html, string? svg = null)
    {
        var host = new Host { Svg = svg };
        InteractivePage page = InteractivePage.Create("<!DOCTYPE html><style>div{width:50px;height:50px;background:green}</style>" + html,
            new HtmlPageOptions(FontProviders.CreateDefault())
            {
                ViewportWidth = 400, ViewportHeight = 300, Images = host, Replaced = host, BaseUrl = "http://a.test/page.html",
            });
        page.Repaint(new Painter(), new RetainedDisplayList(), new PaintOptions(400, 300) { Images = host });
        return (page, host);
    }

    [Theory]
    [InlineData("mask-image:url(m.png)", "m.png")]
    [InlineData("mask:url(m.png) no-repeat", "m.png")]
    [InlineData("-webkit-mask-image:url(m.png)", "m.png")]
    [InlineData("mask-image:url(\"m.png\")", "m.png")]
    [InlineData("mask-image:image-set(\"m.png\" 1x)", "m.png")]
    [InlineData("mask-image:cross-fade(url(m.png) 50%, url(n.png))", "m.png")]
    [InlineData("--m:url(m.png);mask-image:var(--m)", "m.png")]
    [InlineData("mask-image:url(shapes.svg#m)", "shapes.svg")]
    public void AMaskIsAskedForAsOne(string style, string file)
    {
        (InteractivePage page, Host host) = Show("<div style='" + style + "'></div>");
        page.RequestStyleImages();

        Assert.Empty(host.Others);
        Assert.Contains(host.Masks, a => a.Contains(file));
    }

    [Fact]
    public void AMaskOnAnElementOfAnInlineSvgIsOne()
    {
        (_, Host host) = Show("<svg width=50 height=50><rect width=50 height=50 style='mask-image:url(m.png)'/></svg>");

        Assert.Empty(host.Others);
        Assert.Contains("m.png", host.Masks);
    }

    [Theory]
    [InlineData("background-image:url(m.png)")]
    [InlineData("border-image:url(m.png) 1")]
    [InlineData("mask-image:url(#m)")]
    [InlineData("mask-image:url(data:image/png;base64,AAAA)")]
    [InlineData("clip-path:url(shapes.svg#m)")]
    public void OtherReferencesAreNot(string style)
    {
        (InteractivePage page, Host host) = Show("<div style='" + style + "'></div>");
        page.RequestStyleImages();

        // A reference into the document that names no mask element is still looked up as a picture; it asks for no file.
        Assert.DoesNotContain(host.Masks, a => !a.StartsWith("data:", System.StringComparison.Ordinal) && !a.StartsWith('#'));
    }

    [Fact]
    public void AnAddressThatIsBothIsAskedForBothWays()
    {
        (_, Host host) = Show("<div style='background-image:url(m.png);mask-image:url(m.png)'></div>");

        Assert.Contains("m.png", host.Masks);
        Assert.Contains("m.png", host.Others);
    }

    [Fact]
    public void AMaskInAnotherFileIsDrawnFromWhatTheHostGivesForItsKey()
    {
        (InteractivePage page, Host host) = Show("<body style='margin:0;background:white'><div style='mask-image:url(shapes.svg#m)'></div>",
            "<svg xmlns='http://www.w3.org/2000/svg'><mask id='m' maskContentUnits='objectBoundingBox'><rect width='.5' height='1' fill='white'/></mask></svg>");

        var retained = new RetainedDisplayList();
        page.Repaint(new Painter(), retained, new PaintOptions(400, 300) { Images = host });
        byte[] pixels = DisplayListRasterizer.Render(retained.Current, 100, 100).Pixels;

        Assert.Equal(0, pixels[((10 * 100) + 10) * 4]);
        Assert.Equal(255, pixels[((10 * 100) + 40) * 4]);
    }

    [Fact]
    public void AMaskFileOfAnotherOriginIsNotAskedFor()
    {
        (_, Host host) = Show("<div style='mask-image:url(http://b.test/shapes.svg#m)'></div>");

        Assert.DoesNotContain("http://b.test/shapes.svg", host.Masks);
    }

    [Fact]
    public void TheStoreKeepsWhatItWasHandedForAMaskApartFromItsOwnBytes()
    {
        byte[] wide = System.Text.Encoding.UTF8.GetBytes("<svg xmlns='http://www.w3.org/2000/svg' width='20' height='10'/>");
        byte[] tall = System.Text.Encoding.UTF8.GetBytes("<svg xmlns='http://www.w3.org/2000/svg' width='10' height='30'/>");
        int asked = 0;
        var store = new ImageStore(_ => { asked++; return wide; }, "http://a.test/page.html");
        IImageSource source = store;

        // With nothing handed over a mask loads as any picture.
        Assert.True(source.TryGetImage("m.svg", false, ImageRequestKind.Mask, out ImageInfo image));
        Assert.Equal(20, image.Width);

        // No file: nothing stands in for it, and the byte lookup is not asked.
        store.Add("http://a.test/m.svg", ImageRequestKind.Mask, null);
        asked = 0;
        Assert.False(source.TryGetImage("m.svg", false, ImageRequestKind.Mask, out _));
        Assert.False(((IResourceResolver)store).TryGetSvg("m.svg", ImageRequestKind.Mask, out _));
        Assert.Equal(0, asked);

        store.Add("m.svg", ImageRequestKind.Mask, tall);
        Assert.True(source.TryGetImage("m.svg", false, ImageRequestKind.Mask, out image));
        Assert.Equal(30, image.Height);
        Assert.True(source.TryGetImage("m.svg", out image));
        Assert.Equal(10, image.Height);

        store.Forget("m.svg");
        Assert.True(source.TryGetImage("m.svg", false, ImageRequestKind.Mask, out image));
        Assert.Equal(30, image.Height);
    }

    [Fact]
    public void AMaskInsideAnInlineSvgIsDrawnFromWhatWasHandedOver()
    {
        byte[] half = System.Text.Encoding.UTF8.GetBytes("<svg xmlns='http://www.w3.org/2000/svg' width='50' height='50'><rect width='25' height='50'/></svg>");
        var store = new ImageStore(_ => null, "http://a.test/page.html");
        store.Add("m.svg", ImageRequestKind.Mask, half);
        InteractivePage page = InteractivePage.Create(
            "<!DOCTYPE html><body style='margin:0;background:white'><svg width=50 height=50><rect width=50 height=50 fill=green style='mask-image:url(m.svg)'/></svg>",
            new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 100, ViewportHeight = 100, Images = store, Replaced = store });
        var retained = new RetainedDisplayList();
        page.Repaint(new Painter(), retained, new PaintOptions(100, 100) { Images = store });

        byte[] pixels = DisplayListRasterizer.Render(retained.Current, 100, 100, new RasterOptions { Images = store }).Pixels;

        Assert.Equal(0, pixels[((10 * 100) + 10) * 4]);
        Assert.Equal(255, pixels[((10 * 100) + 40) * 4]);
    }
}

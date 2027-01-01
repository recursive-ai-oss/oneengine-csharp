using System.Text;
using System.Threading;
using OneRender.Image;
using OneRender.Painting;
using RecursiveAI.OneEngine.Layout;
using Xunit;

namespace OneRender.Tests;

// A host may hand the rasterizer its own resolver over an ImageStore (to add canvases, say); vector images are drawn from their markup there too.
public class SvgImageNonStoreResolverTests
{
    private sealed class Wrapper(ImageStore store) : IImageResolver
    {
        public RgbaImage? Resolve(ImageHandle handle) => store.Resolve(handle);
    }

    // CSS Backgrounds 3 section 3.9: cover keeps the ratio, here so long that a side of the natural size is under a pixel.
    [Theory]
    [InlineData("width='8' viewBox='0 0 1000000 1'")]
    [InlineData("width='8' viewBox='0 0 2147483647 1'")]
    [InlineData("height='8' viewBox='0 0 1000000 1'")]
    public void AVeryLongRatioCoversTheBox(string size)
    {
        byte[] svg = Encoding.UTF8.GetBytes($"<svg xmlns='http://www.w3.org/2000/svg' {size} preserveAspectRatio='none'><rect width='100%' height='100%' fill='lime'/></svg>");
        var store = new ImageStore(_ => svg);
        using var page = OneRender.Interaction.InteractivePage.Create(
            "<!DOCTYPE html><style>body{margin:0}div{width:40px;height:40px;background:url(a.svg) no-repeat;background-size:cover}</style><div></div>",
            new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 50, ViewportHeight = 50, Images = store, Replaced = store });
        var retained = new RetainedDisplayList();
        new Painter().Paint(page.Page.Fragments, retained, new PaintOptions(50, 50) { Images = store, Fonts = FontProviders.CreateDefault() });
        DisplayList list = retained.Current;
        RgbaImage image = DisplayListRasterizer.Render(list, 50, 50, new RasterOptions { Background = PaintColor.White, Images = new Wrapper(store) }, CancellationToken.None);
        Assert.Equal((0, 255, 0), (image.Pixels[(20 * 50 * 4) + 80], image.Pixels[(20 * 50 * 4) + 81], image.Pixels[(20 * 50 * 4) + 82]));
    }
}

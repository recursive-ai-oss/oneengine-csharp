using System;
using System.Text;
using OneRender.Image;
using OneRender.Layout;
using OneRender.Style;
using OneRender.Tree;
using Xunit;

namespace OneRender.Tests;

/// <summary>SVG images that state a width or a height of zero, which is a natural size and not a missing one.</summary>
public class SvgZeroSizeImageTests
{
    // CSS Images 3 §5.1 and CSS Grid 2 §6.2: a stretched item takes the area; the stated zero stays on the other axis, or follows the viewBox ratio.
    [Theory]
    [InlineData("width='0' height='20'", "", 0, 20)]
    [InlineData("width='20px' height='0px'", "", 20, 0)]
    [InlineData("width='0' height='20'", "align-self:stretch", 0, 250)]
    [InlineData("width='20' height='0'", "justify-self:stretch", 350, 0)]
    [InlineData("width='0' height='20' viewBox='0 0 50 100'", "", 0, 0)]
    [InlineData("width='0px' height='20px' viewBox='0 0 50 100'", "position:absolute", 0, 0)]
    [InlineData("width='20' height='0' viewBox='0 0 50 100'", "", 20, 40)]
    [InlineData("width='0' height='20' viewBox='0 0 50 100'", "align-self:stretch", 125, 250)]
    [InlineData("width='0' height='20' viewBox='0 0 50 100'", "justify-self:stretch", 350, 700)]
    public void AStatedZeroIsKept(string size, string align, double width, double height)
    {
        Rect r = Box(size, align, store => store);
        Assert.Equal((width, height), (r.Width, r.Height));
    }

    [Fact]
    public void AResolverThatDoesNotAnswerForZeroKeepsTheOldBehaviour()
    {
        // A 0 from the resolver alone means "no natural size", so the side falls back to the default width.
        Rect r = Box("width='0' height='20'", string.Empty, store => new SizesOnly(store));
        Assert.Equal((300, 20), (r.Width, r.Height));
    }

    private static Rect Box(string size, string align, Func<ImageStore, IResourceResolver> resolver)
    {
        byte[] svg = Encoding.UTF8.GetBytes($"<svg xmlns='http://www.w3.org/2000/svg' {size}></svg>");
        var images = new ImageStore(url => url.EndsWith("a.svg", StringComparison.Ordinal) ? svg : null, "https://document.invalid/");
        var options = new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 800, ViewportHeight = 600, Images = images, Replaced = resolver(images), BaseUrl = "https://document.invalid/" };
        HtmlPage page = HtmlPage.Create($"<!DOCTYPE html><style>body{{margin:0;line-height:0}}div{{display:grid;grid-template:100% / 100%;width:350px;height:250px}}</style><div><img id=t src=a.svg style='{align}'></div>", options);
        Assert.True(page.Fragments.TryGetBorderBox(page.Document.GetElementById("t"), out Rect r));
        return r;
    }

    private sealed class SizesOnly(ImageStore store) : IResourceResolver
    {
        public bool TryGetNaturalSize(ReplacedKind kind, ReadOnlySpan<char> source, out double width, out double height) =>
            store.TryGetNaturalSize(kind, source, out width, out height);
    }
}

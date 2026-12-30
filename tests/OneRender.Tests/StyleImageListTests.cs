using System.Collections.Generic;
using OneRender.Image;
using OneRender.Interaction;
using OneRender.Layout;
using OneRender.Painting;
using OneRender.Style;
using OneRender.Tree;
using OneRender.TestSupport;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

public class StyleImageListTests
{
    private sealed class Asked : IImageSource
    {
        public List<string> Addresses { get; } = [];

        public bool TryGetImage(string address, out ImageInfo image)
        {
            Addresses.Add(address);
            image = default;
            return false;
        }
    }

    private static (InteractivePage Page, MutableDocument Document, Asked Images) Make(string body)
    {
        var images = new Asked();
        MutableDocument document = MutableDocument.Parse("<!DOCTYPE html>" + body);
        var options = new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300, Scrollbars = ScrollbarMode.Hidden, Images = images };
        return (InteractivePage.Create(document, options), document, images);
    }

    [Fact]
    public void TheImagesOfRenderedBoxesAreListedAndAskedForOnceWithoutPainting()
    {
        (InteractivePage page, _, Asked images) = Make(
            "<style>body{cursor:url(cursor.png),auto}#a{background-image:linear-gradient(red,blue),url(bg.png);border-image:url(border.png) 3}"
            + "#b{mask-image:url(mask.svg);list-style-image:url(marker.png);display:list-item}#c{display:none;background-image:url(hidden.png)}"
            + "#d{display:none}#d p{background-image:url(inside-hidden.png)}#e::before{content:url(content.png)}"
            + "#f{background-image:url(data:image/png;base64,AA==);mask-image:url(#m);filter:url(#local) url(filters.svg#blur)}#g{background-image:url(far.png);margin-top:9000px}</style>"
            + "<div id=a></div><div id=b></div><div id=c></div><div id=d><p></p></div><div id=e></div><div id=f></div><div id=g></div>");
        string[] expected = ["bg.png", "border.png", "content.png", "cursor.png", "far.png", "filters.svg#blur", "marker.png", "mask.svg"];
        var listed = new List<string>(page.StyleImageAddresses);
        listed.Sort(System.StringComparer.Ordinal);
        Assert.Equal(expected, listed);
        images.Addresses.Clear();
        Assert.Equal(expected.Length, page.RequestStyleImages());
        Assert.Equal(expected.Length - 1, images.Addresses.Count);
        Assert.Equal(0, page.RequestStyleImages());

        // A file that has come is asked for again, which is how a host takes it.
        page.ImageAvailable();
        Assert.Equal(expected.Length, page.RequestStyleImages());
        Assert.Equal(0, page.RequestStyleImages());
    }

    [Fact]
    public void AStyleChangeAddsItsImages()
    {
        (InteractivePage page, MutableDocument document, _) = Make("<style>.x{background-image:url(late.png)}#c{display:none;background-image:url(shown.png)}#c.y{display:block}</style><div id=a></div><div id=c></div>");
        Assert.Empty(page.StyleImageAddresses);
        document.GetElementById("a").SetAttribute("class", "x");
        document.GetElementById("c").SetAttribute("class", "y");
        document.GetElementById("a").AppendChild(document.CreateElement("div")).SetAttribute("style", "background-image:url(new.png)");
        var listed = new List<string>(page.StyleImageAddresses);
        listed.Sort(System.StringComparer.Ordinal);
        Assert.Equal(["late.png", "new.png", "shown.png"], listed);
    }

    private sealed class Pixels : IImageSource, IResourceResolver
    {
        public List<string> Asked { get; } = [];

        public bool TryGetImage(string address, out ImageInfo image)
        {
            Asked.Add("picture " + address);
            image = default;
            return false;
        }

        public bool TryGetNaturalSize(ReplacedKind kind, System.ReadOnlySpan<char> source, out double width, out double height)
        {
            width = height = 0;
            return false;
        }

        public bool TryGetImageAlpha(System.ReadOnlySpan<char> address, out int width, out int height, out System.ReadOnlyMemory<byte> alpha)
        {
            Asked.Add("pixels " + address.ToString());
            (width, height, alpha) = (0, 0, default);
            return false;
        }
    }

    // A box that does not float takes no shape, and its picture is asked for all the same, as a shape's.
    [Fact]
    public void AShapesPictureIsAskedForItsPixels()
    {
        var images = new Pixels();
        MutableDocument document = MutableDocument.Parse("<!DOCTYPE html><div style='shape-outside:url(shape.png)'></div>");
        var options = new HtmlPageOptions(FontProviders.CreateDefault()) { Scrollbars = ScrollbarMode.Hidden, Images = images, Replaced = images };
        InteractivePage.Create(document, options).RequestStyleImages();
        Assert.Equal(["pixels shape.png"], images.Asked);
    }
}

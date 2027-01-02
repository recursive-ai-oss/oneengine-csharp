using OneRender.Image;
using OneRender.Interaction;
using OneRender.Layout;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>An <c>object</c> or <c>embed</c> that a host shows an SVG document in has that document's natural size (HTML rendering §15.4).</summary>
public class EmbeddedSvgSizeTests
{
    private sealed class Host : IFrameHost
    {
        public InteractivePage? Shown;

        public bool TryGetFrame(Node element, double width, double height, out InteractivePage page)
        {
            page = Shown!;
            page?.Resize(width, height);
            return page is not null;
        }
    }

    private static HtmlPageOptions Options(IFrameHost? host = null) =>
        new(FontProviders.CreateDefault()) { ViewportWidth = 800, ViewportHeight = 600, Scrollbars = ScrollbarMode.Hidden, FrameHost = host };

    private static InteractivePage Svg(string attributes) =>
        InteractivePage.Create(MutableDocument.ParseXml("<svg xmlns='http://www.w3.org/2000/svg' " + attributes + "/>", "image/svg+xml"), Options());

    [Theory]
    [InlineData("object", "data", "width='60' height='40'", 60, 40)]
    [InlineData("embed", "src", "width='60' height='40'", 60, 40)]
    [InlineData("object", "data", "", 300, 150)]
    public void TheElementTakesTheSizeOfTheSvgDocument(string tag, string address, string attributes, double width, double height)
    {
        var host = new Host();
        InteractivePage page = InteractivePage.Create("<!DOCTYPE html><" + tag + " id=o " + address + "=i.svg></" + tag + ">", Options(host));
        Node element = page.Page.Document.GetElementById("o");
        Assert.Equal((300, 150), Size());

        host.Shown = Svg(attributes);
        page.InvalidateFrame(element);
        Assert.Equal((width, height), Size());

        // Another document takes its place: the default size is back.
        host.Shown = InteractivePage.Create("<p>text</p>", Options());
        page.InvalidateFrame(element);
        Assert.Equal((300, 150), Size());

        (double, double) Size()
        {
            var box = page.Layout.GetBoundingClientRect(element);
            return (box.Width, box.Height);
        }
    }
}

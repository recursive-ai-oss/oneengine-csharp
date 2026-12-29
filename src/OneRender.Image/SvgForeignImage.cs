using OneRender.Painting;
using RecursiveAI.OneHtml.Mutation;

namespace OneRender.Image;

// SVG 2 section 13.5 (foreignObject): an SVG used as an image draws its HTML too. The SVG renderer has no HTML layout, so such a
// document is laid out and painted as a page of its own. It runs no scripts and loads nothing but data: URLs, as an image may not.
internal static class SvgForeignImage
{
    // A picture inside the HTML can be such a document again.
    private const int MaxDepth = 3;

    [ThreadStatic]
    private static int t_depth;

    public static bool Applies(string markup) => markup.Contains("<foreignObject", StringComparison.Ordinal);

    public static RgbaImage? Render(string sized, float width, float height, int pixelWidth, int pixelHeight, CancellationToken cancellationToken)
    {
        if (t_depth >= MaxDepth)
        {
            return null;
        }

        t_depth++;
        try
        {
            var images = new ImageStore(static _ => null);
            var options = new HtmlPageOptions(FontProviders.CreateDefault())
            {
                Images = images,
                Replaced = images,
                ViewportWidth = (int)MathF.Ceiling(width),
                ViewportHeight = (int)MathF.Ceiling(height),
                Scrollbars = OneRender.Layout.ScrollbarMode.Hidden,
                AnimationTime = 0,
            };
            var document = MutableDocument.ParseXml(sized, "image/svg+xml");
            HtmlPage page = Interaction.InteractivePage.Create(document, options, null, cancellationToken).Page;
            var list = new DisplayList();
            page.Paint(list, null, cancellationToken);
            var raster = new RasterOptions { Background = new PaintColor(0, 0, 0, 0), Images = images, DevicePixelRatio = pixelWidth / width };
            return DisplayListRasterizer.Render(list, pixelWidth, pixelHeight, raster, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
        {
            return null;
        }
        finally
        {
            t_depth--;
        }
    }
}

using OneRender.Painting;

namespace OneRender.Image;

public static partial class DisplayListRasterizer
{
    // The lists drawn one over another into a region of the surface, the region cleared first: what RenderRegion gives for one list
    // that held all of them. With `whole`, the canvas is the whole surface, for items that read pixels around what they write.
    internal static void RenderChunks(
        RgbaImage surface, RectI region, IEnumerable<(DisplayList List, TransformOverride[] Transforms)> chunks, RasterOptions o, bool whole, CancellationToken ct = default)
    {
        CheckArgs(surface.Width, surface.Height, o);
        try
        {
            using Rasterizer r = new(Empty, surface.Width, surface.Height, o, ct, whole ? null : region);
            RectI area = whole ? region : new RectI(0, 0, region.Width, region.Height);
            if (whole)
            {
                r.LoadPixels(surface);
            }

            r.Run(area);
            foreach ((DisplayList list, TransformOverride[] transforms) in chunks)
            {
                r.RunAlso(list, transforms.Length == 0 ? null : new TransformOverrides(list, transforms));
            }

            if (whole)
            {
                r.StorePixels(surface, region);
            }
            else
            {
                r.StoreWindow(surface);
            }
        }
        catch (Exception ex) when (ex is OneImage.ImageException or OverflowException or ArgumentException or InvalidOperationException or OutOfMemoryException)
        {
            throw new RasterizationException("The frame could not be rasterized: " + ex.Message, ex);
        }
    }

    // Copies the rows of `to` from where they were, (dx, dy) away.
    internal static void MovePixels(RgbaImage surface, RectI to, int dx, int dy) => CopyMoved(surface, to, dx, dy);

    private static readonly DisplayList Empty = new();
}

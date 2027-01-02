using OneRender.Layout;
using OneRender.Painting;
using OneRender.Tree;

namespace OneRender.Style;

// What the layout engine gives the core's style table: fonts, address keys and scrollbar sizes.
internal static class StyleTableHosts
{
    extension(StyleTable table)
    {
        internal IFontProvider? Fonts
        {
            get => (IFontProvider?)table.FontHost;
            set => table.SetFontHost(value, value is null ? null : value.GetMetrics);
        }

        internal void SetUrlHosts(IImageSource? images, IResourceResolver? files) =>
            table.SetUrlKeys(images is null ? null : images.AddressWithModifiers, files is null ? null : files.AddressWithModifiers);
    }

    // The room the root's scrollbars take whether or not the page overflows: overflow: scroll, or a stable gutter. A root with scrollbars of
    // its own (::-webkit-scrollbar) takes nothing off the viewport-percentage lengths, as in Chrome.
    internal static (double Width, double Height) Gutters(in ComputedValues root)
    {
        if (root.CustomScrollbar is not null
            || (root.OverflowX != OverflowKind.Scroll && root.OverflowY != OverflowKind.Scroll && root.ScrollbarGutter == ScrollbarGutterKind.Auto))
        {
            return (0, 0);
        }

        // The viewport treats visible as auto (CSS Overflow 3 §3.3), and a stable gutter applies to it.
        ComputedValues viewport = root;
        if (viewport.OverflowY == OverflowKind.Visible)
        {
            viewport.OverflowY = OverflowKind.Auto;
        }

        byte bars = 0;
        if (root.OverflowY == OverflowKind.Scroll)
        {
            bars |= ScrollbarBits.Vertical;
        }

        if (root.OverflowX == OverflowKind.Scroll)
        {
            bars |= ScrollbarBits.Horizontal;
        }

        // In a vertical writing mode the stable gutter is the bottom one (CSS Overflow 4 §3, the inline edges).
        bool vertical = root.WritingMode != WritingModeKind.HorizontalTb;
        if (vertical)
        {
            viewport.ScrollbarGutter = ScrollbarGutterKind.Auto;
        }

        ScrollbarBits.Gutters(in viewport, bars, out double left, out double right, out double bottom);
        if (vertical && root.ScrollbarGutter != ScrollbarGutterKind.Auto && root.OverflowX != OverflowKind.Clip)
        {
            bottom = ScrollbarBits.Height(in viewport);
            if (root.ScrollbarGutter == ScrollbarGutterKind.StableBothEdges)
            {
                // The gutter is mirrored at the other inline edge, the top one.
                bottom *= 2;
            }
        }

        return (left + right, bottom);
    }

    // A copy of a style with some values changed (presentational hints), shared with any equal style.
}

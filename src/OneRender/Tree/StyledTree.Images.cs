using System;
using System.Collections.Generic;
using OneRender.Style;

namespace OneRender.Tree;

// The url() images the styles of the nodes name, noted as each style is given to its node, so that a host can have them fetched without
// painting the page or walking it.
public sealed partial class StyledTree
{
    private HashSet<(string, bool, bool, bool, ImageRequestKind)>? _notedImages;

    /// <summary>The addresses noted since the list was last emptied, each with whether it is read with its stored orientation,
    /// whether it names a definition in an SVG file and whether a shape is taken from its pixels.</summary>
    internal List<(string Address, bool StoredOrientation, bool SvgReference, bool Shape, ImageRequestKind Kind)> NewImages { get; } = [];

    private void NoteImages(StyleId style)
    {
        ref readonly ComputedValues v = ref Styles[style];
        if (v.Display.IsNone)
        {
            return;
        }

        bool stored = v.ImageOrientationNone;

        // Only a box draws a background, a border or a mask; the other images are inherited past an element without one.
        if (!v.Display.IsContents)
        {
            foreach (ImageSpec image in v.Background.Images)
            {
                Note(image, stored);
            }

            Note(v.BorderImage.Source, stored);
            NoteReference(v.ClipPath.Url);
            foreach (FilterFunction function in v.Filter.Functions)
            {
                NoteReference(function.Url);
            }

            foreach (FilterFunction function in v.BackdropFilter.Functions)
            {
                NoteReference(function.Url);
            }
            foreach (ImageSpec image in v.Mask.Images)
            {
                Note(image, stored, kind: ImageRequestKind.Mask);
            }

            if (v.Ext.ShapeImage is { } shape)
            {
                Note(shape, stored, asShape: true);
            }
        }

        Note(v.ListStyleImage, stored);
        Note(v.ContentImage, stored);
        if (v.CursorUrl is { } cursor)
        {
            Note(cursor, false);
        }
    }

    private void Note(ImageSpec image, bool stored, bool asShape = false, ImageRequestKind kind = ImageRequestKind.Default)
    {
        switch (image.Kind)
        {
            case ImageSourceKind.Url:
                Note(image.Url!, stored, asShape: asShape, kind: kind);
                break;
            case ImageSourceKind.Filter:
                Note(image.FilterInner!, stored, asShape: asShape, kind: kind);
                break;
            case ImageSourceKind.CrossFade:
                foreach (CrossFadeItem item in image.FadeItems!)
                {
                    if (item.Image is { } inner)
                    {
                        Note(inner, stored, asShape, kind);
                    }
                }

                break;
        }
    }

    // A url() of a filter or clip path fetches only when it names a definition in another file.
    private void NoteReference(string? url)
    {
        if (url is not null && url.IndexOf('#', StringComparison.Ordinal) > 0)
        {
            Note(url, false, svgReference: true);
        }
    }

    // A fragment alone names an element of the document, and a data: URL has nothing to fetch.
    private void Note(string address, bool stored, bool svgReference = false, bool asShape = false, ImageRequestKind kind = ImageRequestKind.Default)
    {
        if (address.Length > 0 && address[0] != '#' && !address.StartsWith("data:", StringComparison.OrdinalIgnoreCase)
            && (_notedImages ??= []).Add((address, stored, svgReference, asShape, kind)))
        {
            NewImages.Add((address, stored, svgReference, asShape, kind));
        }
    }
}

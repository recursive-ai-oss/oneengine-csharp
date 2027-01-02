using System;
using System.Collections.Generic;
using OneRender.Painting;

namespace OneRender.Interaction;

public sealed partial class InteractivePage
{
    private readonly List<string> _styleImages = [];
    private readonly HashSet<(string, bool, bool, bool, ImageRequestKind)> _styleImagesKnown = [];
    private readonly List<(string Address, bool StoredOrientation, bool SvgReference, bool Shape, ImageRequestKind Kind)> _styleImagesToRequest = [];

    /// <summary>
    /// The addresses of the <c>url()</c> images that the styles of the page's boxes have named (backgrounds, list markers, border images,
    /// masks, shapes, generated content and cursors, and SVG files that a filter or clip path names), as written, in the order first seen. The list only grows, so a greater count means
    /// new addresses. <c>data:</c> URLs and references to elements of the document are left out.
    /// </summary>
    public IReadOnlyList<string> StyleImageAddresses
    {
        get
        {
            FlushPending();
            TakeStyleImages();
            return _styleImages;
        }
    }

    // Asked for and not supplied: a host may only learn that a file has come by being asked for it again.
    private readonly List<(string Address, bool StoredOrientation, bool SvgReference, bool Shape, ImageRequestKind Kind)> _styleImagesUnsupplied = [];
    private int _styleImagesArrivals;

    /// <summary>
    /// Asks <see cref="HtmlPageOptions.Images"/>, as painting does, for each of <see cref="StyleImageAddresses"/> not asked for by an
    /// earlier call, so that a host which fetches what it is asked for gets the images of a page that nothing paints. The first call after
    /// <see cref="ImageAvailable"/> also asks again for those the source has not supplied.
    /// </summary>
    /// <returns>How many addresses were asked for.</returns>
    public int RequestStyleImages()
    {
        FlushPending();
        TakeStyleImages();
        if (_styleImagesArrivals != _imageArrivals)
        {
            _styleImagesArrivals = _imageArrivals;
            _styleImagesToRequest.AddRange(_styleImagesUnsupplied);
            _styleImagesUnsupplied.Clear();
        }

        if (_styleImagesToRequest.Count == 0 || _options.Images is not { } images)
        {
            return 0;
        }

        // Asking can run host code, which may come back here.
        (string, bool, bool, bool, ImageRequestKind)[] asked = [.. _styleImagesToRequest];
        _styleImagesToRequest.Clear();
        foreach ((string address, bool stored, bool svgReference, bool shape, ImageRequestKind kind) in asked)
        {
            // An SVG file is read as painting reads it, and a shape's picture as layout does, for its pixels: a host may fetch the
            // two differently (CSS Shapes asks for a shape's with CORS).
            bool supplied = svgReference ? _page.Styled.ReferencedSvg?.Invoke(address, kind) is not null
                : shape && _page.Styled.Lookups is { } resolver ? resolver.TryGetImageAlpha(address, out _, out _, out _)
                : images.TryGetImage(address, stored, kind, out _);
            if (!supplied)
            {
                _styleImagesUnsupplied.Add((address, stored, svgReference, shape, kind));
            }
        }

        return asked.Length;
    }

    private void TakeStyleImages()
    {
        List<(string Address, bool StoredOrientation, bool SvgReference, bool Shape, ImageRequestKind Kind)> found = _page.Styled.NewImages;
        foreach ((string Address, bool StoredOrientation, bool SvgReference, bool Shape, ImageRequestKind Kind) image in found)
        {
            if (_styleImagesKnown.Add(image))
            {
                _styleImages.Add(image.Address);
                _styleImagesToRequest.Add(image);
            }
        }

        found.Clear();
    }
}

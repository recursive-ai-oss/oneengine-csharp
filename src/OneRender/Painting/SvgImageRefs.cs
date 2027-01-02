using System.Runtime.CompilerServices;

namespace OneRender.Painting;

// The files an inline svg's image and feImage elements name. The SVG renderer of a backend cannot ask for them, and a backend may only be
// able to turn an ImageHandle into pixels. So the painter looks each address up as it does that of an img, and puts the handles it got on
// the SvgImage item, one for each href in order, for the backend to read the pictures through.
internal static class SvgImageRefs
{
    // The most references of one document that are looked up.
    private const int MaxReferences = DisplayListLimits.MaxSvgImages;

    /// <summary>What the engine writes on the image element it makes for a mask layer, whose file is asked for as a mask.</summary>
    internal const string MaskMark = "data-onerender-request=\"mask\"";

    internal const string MarkName = "data-onerender-request";

    internal static bool MayName(string markup) =>
        markup.Contains("<image ", StringComparison.Ordinal) || markup.Contains("<feImage ", StringComparison.Ordinal);

    /// <summary>Where the values of the href attributes of the image and feImage elements are, in document order, and what each is asked for as.</summary>
    internal static List<(int Start, int Length, ImageRequestKind Kind)> Hrefs(string markup)
    {
        var found = new List<(int, int, ImageRequestKind)>();
        for (int tag = markup.IndexOf('<', StringComparison.Ordinal); tag >= 0 && found.Count < MaxReferences; tag = markup.IndexOf('<', tag + 1))
        {
            ReadOnlySpan<char> rest = markup.AsSpan(tag + 1);
            int i = rest.StartsWith("image ", StringComparison.Ordinal) ? tag + 6 : rest.StartsWith("feImage ", StringComparison.Ordinal) ? tag + 8 : -1;
            if (i < 0)
            {
                continue;
            }

            // The attributes of the start tag, each name="value" as the serializer writes them.
            var kind = ImageRequestKind.Default;
            while (i < markup.Length && markup[i] != '>' && found.Count < MaxReferences)
            {
                int equals = markup.IndexOf('=', i);
                if (equals < 0 || equals + 1 >= markup.Length || markup[equals + 1] is not ('"' or '\''))
                {
                    break;
                }

                int close = markup.IndexOf(markup[equals + 1], equals + 2);
                if (close < 0)
                {
                    break;
                }

                ReadOnlySpan<char> attribute = markup.AsSpan(i, equals - i).Trim();
                if (attribute is "href" or "xlink:href")
                {
                    found.Add((equals + 2, close - equals - 2, kind));
                }
                else if (attribute.SequenceEqual(MarkName))
                {
                    kind = ImageRequestKind.Mask;
                }

                i = close + 1;
            }
        }

        return found;
    }

    /// <summary>The address to look up for an href value; empty for a fragment of the document itself and for a data URL.</summary>
    internal static string Address(ReadOnlySpan<char> value)
    {
        value = value.Trim();
        if (value.IsEmpty || value[0] == '#' || value.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
        {
            return string.Empty;
        }

        // Dangling markup is judged on the whole address.
        if (ResourceAddress.IsDanglingInMarkup(value, null))
        {
            return string.Empty;
        }

        int hash = value.IndexOf('#');
        return (hash < 0 ? value : value[..hash]).ToString().Replace("&amp;", "&", StringComparison.Ordinal);
    }
}

public sealed partial class Painter
{
    private sealed class SvgImages(string[] addresses, ImageRequestKind[] kinds)
    {
        public readonly string[] Addresses = addresses;
        public readonly ImageRequestKind[] Kinds = kinds;
        public readonly ImageHandle?[] Handles = new ImageHandle?[addresses.Length];
    }

    // By document, so that a frame that changes nothing allocates nothing.
    private readonly ConditionalWeakTable<string, SvgImages> _svgImages = new();

    // What the image source holds for each image and feImage href of a drawing, in order; empty when it holds nothing. The span is good
    // until the next call for the same drawing.
    private ReadOnlySpan<ImageHandle?> SvgPictures(string markup) => SvgPictureArray(markup);

    private ImageHandle?[]? SvgPictureArray(string markup)
    {
        if (_images is null || !SvgImageRefs.MayName(markup))
        {
            return null;
        }

        if (!_svgImages.TryGetValue(markup, out SvgImages? entry))
        {
            List<(int Start, int Length, ImageRequestKind Kind)> hrefs = SvgImageRefs.Hrefs(markup);
            var addresses = new string[hrefs.Count];
            var kinds = new ImageRequestKind[hrefs.Count];
            for (int i = 0; i < addresses.Length; i++)
            {
                addresses[i] = SvgImageRefs.Address(markup.AsSpan(hrefs[i].Start, hrefs[i].Length));
                kinds[i] = hrefs[i].Kind;
            }

            _svgImages.Add(markup, entry = new SvgImages(addresses, kinds));
        }

        bool stored = markup.EndsWith(StoredOrientationMark, StringComparison.Ordinal);
        bool any = false;
        ImageRequestKind around = _requestKind;
        for (int i = 0; i < entry.Addresses.Length; i++)
        {
            _requestKind = entry.Kinds[i];
            entry.Handles[i] = entry.Addresses[i].Length > 0 && TryImage(entry.Addresses[i], out ImageInfo info, stored) ? info.Handle : null;
            any |= entry.Handles[i] is not null;
        }

        _requestKind = around;

        return any ? entry.Handles : null;
    }
}

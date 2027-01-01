using System.Text;

namespace OneRender.Image;

// Whether an SVG document may hold further SVG documents as pictures. The whole text is read, without following its markup, so that
// nothing written around an element can change the answer; what cannot be ruled out counts as nesting, which only lowers a budget.
internal static class SvgNesting
{
    // The longest address head looked through for the comma that ends it (RFC 2397).
    private const int MaxDataHead = 100;

    public static bool MayNest(ReadOnlySpan<byte> document)
    {
        // Compressed or UTF-16 bytes, and entities a document type declares, can hide what the text says.
        if (document.IndexOf((byte)0) >= 0 || document.StartsWith((ReadOnlySpan<byte>)[0x1F, 0x8B]) || document.IndexOf("<!ENTITY"u8) >= 0)
        {
            return true;
        }

        // Only an image or feImage element shows a picture, and element names are written out.
        if (document.IndexOf("image"u8) < 0 && document.IndexOf("Image"u8) < 0)
        {
            return false;
        }

        // A character reference can spell an address.
        return document.IndexOf("&#"u8) >= 0 || HasOtherData(document);
    }

    // Whether any data: address is something else than base64 that starts as a PNG, JPEG, GIF, WebP or BMP file does.
    private static bool HasOtherData(ReadOnlySpan<byte> document)
    {
        int at = 0;
        while (document[at..].IndexOf((byte)':') is int found && found >= 0)
        {
            int colon = at + found;
            at = colon + 1;
            if (colon < 4 || !Ascii.EqualsIgnoreCase(document.Slice(colon - 4, 4), "data"u8))
            {
                continue;
            }

            ReadOnlySpan<byte> rest = document[at..];
            int comma = rest[..Math.Min(rest.Length, MaxDataHead)].IndexOf((byte)',');
            if (comma < 7 || !Ascii.EqualsIgnoreCase(rest.Slice(comma - 7, 7), ";base64"u8))
            {
                return true;
            }

            ReadOnlySpan<byte> data = rest[(comma + 1)..];
            if (!(data.StartsWith("iVBORw0KGgo"u8) || data.StartsWith("/9j/"u8) || data.StartsWith("R0lGOD"u8) || data.StartsWith("UklGR"u8) || data.StartsWith("Qk"u8)))
            {
                return true;
            }
        }

        return false;
    }
}

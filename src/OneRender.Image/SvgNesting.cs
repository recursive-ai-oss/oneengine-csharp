using System.Text;

namespace OneRender.Image;

// Whether an SVG document may hold further SVG documents as pictures. An image element is the only way in; it is plain when every
// data: address it states is a raster one by its first bytes. Anything that cannot be read that way counts as nesting.
internal static class SvgNesting
{
    public static bool MayNest(ReadOnlySpan<byte> document)
    {
        // Compressed or UTF-16 bytes, and a document type that declares entities or attributes, can hide what the elements say.
        if (document.IndexOf((byte)0) >= 0 || document.StartsWith((ReadOnlySpan<byte>)[0x1F, 0x8B])
            || document.IndexOf("<!ENTITY"u8) >= 0 || document.IndexOf("<!ATTLIST"u8) >= 0)
        {
            return true;
        }

        // Each tag is scanned once: the search goes on after it.
        int at = 0;
        while (document[at..].IndexOf("mage"u8) is int found && found >= 0)
        {
            int name = at + found - 1;
            at += found + 4;
            if (!NamesImage(document, name))
            {
                continue;
            }

            int end = TagEnd(document, at);
            if (end < 0 || !IsPlain(document[at..end]))
            {
                return true;
            }

            at = end;
        }

        return false;
    }

    // image and feImage, with or without a namespace prefix; `at` is where the i would stand.
    private static bool NamesImage(ReadOnlySpan<byte> document, int at)
    {
        if (at < 1)
        {
            return false;
        }

        if (document[at] == (byte)'I')
        {
            at -= 2;
            if (at < 1 || !document.Slice(at, 2).SequenceEqual("fe"u8))
            {
                return false;
            }
        }
        else if (document[at] != (byte)'i')
        {
            return false;
        }

        if (document[at - 1] != (byte)':')
        {
            return document[at - 1] == (byte)'<';
        }

        // A prefix runs back to the tag's '<'.
        int i = at - 2;
        while (i >= 0 && (char.IsAsciiLetterOrDigit((char)document[i]) || document[i] is (byte)'-' or (byte)'_' or (byte)'.' or >= 0x80))
        {
            i--;
        }

        return i >= 0 && document[i] == (byte)'<';
    }

    // The '>' that closes the tag, outside quoted values; -1 when there is none.
    private static int TagEnd(ReadOnlySpan<byte> document, int from)
    {
        byte quote = 0;
        for (int i = from; i < document.Length; i++)
        {
            byte b = document[i];
            if (quote != 0)
            {
                quote = b == quote ? (byte)0 : quote;
            }
            else if (b is (byte)'"' or (byte)'\'')
            {
                quote = b;
            }
            else if (b == (byte)'>')
            {
                return i;
            }
        }

        return -1;
    }

    // No character references, and every data: address is base64 that starts as a PNG, JPEG, GIF, WebP or BMP file does.
    private static bool IsPlain(ReadOnlySpan<byte> tag)
    {
        if (tag.IndexOf((byte)'&') >= 0)
        {
            return false;
        }

        for (int i = 0; i + 5 <= tag.Length; i++)
        {
            if (!Ascii.EqualsIgnoreCase(tag.Slice(i, 5), "data:"u8))
            {
                continue;
            }

            ReadOnlySpan<byte> rest = tag[(i + 5)..];
            int comma = rest.IndexOf((byte)',');
            if (comma < 7 || !Ascii.EqualsIgnoreCase(rest.Slice(comma - 7, 7), ";base64"u8))
            {
                return false;
            }

            ReadOnlySpan<byte> data = rest[(comma + 1)..];
            if (!(data.StartsWith("iVBORw0KGgo"u8) || data.StartsWith("/9j/"u8) || data.StartsWith("R0lGOD"u8) || data.StartsWith("UklGR"u8) || data.StartsWith("Qk"u8)))
            {
                return false;
            }

            i += 5 + comma;
        }

        return true;
    }
}

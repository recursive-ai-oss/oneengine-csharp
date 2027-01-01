using System.Text;
using OneRender.Text;

namespace OneRender;

/// <summary>Resolves the relative references of a document against its base address. No I/O: it only joins strings.</summary>
public static class ResourceAddress
{
    /// <summary>Resolves <paramref name="reference"/> against <paramref name="baseAddress"/> as a URL reference (RFC 3986 §5).</summary>
    /// <param name="baseAddress">An absolute address, or null for none.</param>
    /// <param name="reference">The reference as written in the document.</param>
    /// <returns>The absolute address; <paramref name="reference"/> unchanged when it is already absolute, when there is no usable base, or when it cannot be parsed.</returns>
    public static string Resolve(string? baseAddress, string reference)
    {
        ArgumentNullException.ThrowIfNull(reference);
        if (string.IsNullOrEmpty(baseAddress) || reference.Length == 0 || reference.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
        {
            return reference;
        }

        if (Uri.TryCreate(baseAddress, UriKind.Absolute, out Uri? b) && Uri.TryCreate(b, reference, out Uri? r))
        {
            return r.OriginalString.Length > 0 && r.IsAbsoluteUri ? r.AbsoluteUri : reference;
        }

        return reference;
    }

    // Whether an address may not be loaded because markup may have run into it ("dangling markup"): as written it has a "<" and a tab or a
    // line break, and it is for HTTP. Observed browser behaviour; data: and other schemes are let be, and so is a same-document fragment.
    // Resolving loses how an address was written, so every place that loads one asks this of the whole address as written, before resolving
    // it or taking its fragment off.
    internal static bool IsDangling(string written, string? baseAddress)
    {
        if (!written.Contains('<', StringComparison.Ordinal))
        {
            return false;
        }

        // A URL parser takes controls and spaces off both ends before it looks at anything.
        int start = 0, end = written.Length;
        while (start < end && written[start] <= ' ')
        {
            start++;
        }

        while (end > start && written[end - 1] <= ' ')
        {
            end--;
        }

        ReadOnlySpan<char> address = written.AsSpan(start, end - start);
        if (address.IndexOfAny('\t', '\n', '\r') < 0 || address[0] == '#')
        {
            return false;
        }

        // A relative address takes the base's scheme; with none known it is the document's, which may be HTTP.
        string? scheme = SchemeOf(written) ?? (baseAddress is null ? null : SchemeOf(baseAddress));
        return scheme is null or "http" or "https" or "ws" or "wss";
    }

    // The same for an attribute value as it stands in markup, where the characters that matter may be references.
    internal static bool IsDanglingInMarkup(ReadOnlySpan<char> value, string? baseAddress) => IsDangling(DecodeMarkup(value), baseAddress);

    // The references of markup read as the characters they stand for, with the two names WebUtility does not know.
    internal static string DecodeMarkup(ReadOnlySpan<char> value) => System.Net.WebUtility.HtmlDecode(value.ToString()
        .Replace("&Tab;", "\t", StringComparison.Ordinal).Replace("&NewLine;", "\n", StringComparison.Ordinal));

    // The scheme a URL parser would read, which drops tabs and line breaks anywhere and controls and spaces in front; null for a relative address.
    private static string? SchemeOf(string address)
    {
        var scheme = new StringBuilder();
        foreach (char c in address)
        {
            if (c is '\t' or '\n' or '\r' || (c <= ' ' && scheme.Length == 0))
            {
                continue;
            }

            if (c == ':')
            {
                return scheme.Length == 0 ? null : scheme.ToString();
            }

            if (!(char.IsAsciiLetter(c) || (scheme.Length > 0 && (char.IsAsciiDigit(c) || c is '+' or '-' or '.'))))
            {
                return null;
            }

            scheme.Append(char.ToLowerInvariant(c));
        }

        return null;
    }

    /// <summary>
    /// Decodes a <c>data:</c> address (RFC 2397, base64 or percent-encoded) into its bytes, so a host's resource resolver can answer a
    /// document's inline images without a lookup of its own.
    /// </summary>
    /// <param name="address">The address as written, for example <c>data:image/png;base64,...</c>.</param>
    /// <param name="maxBytes">The most bytes accepted; larger payloads are refused before anything is allocated. At most 256 MiB.</param>
    /// <returns>The payload, or null when <paramref name="address"/> is not a well-formed <c>data:</c> address or is too large.</returns>
    public static byte[]? DecodeDataUrl(string address, int maxBytes = 64 << 20)
    {
        ArgumentNullException.ThrowIfNull(address);
        return address.StartsWith("data:", StringComparison.OrdinalIgnoreCase) && maxBytes > 0 ? DecodeData(address, Math.Min(maxBytes, 256 << 20)) : null;
    }

    // RFC 2397: data:[<mediatype>][;base64],<data>. Bounded by the input limit before anything is allocated.
    internal static byte[]? DecodeData(string url, int maxBytes)
    {
        int comma = url.IndexOf(',', StringComparison.Ordinal);
        if (comma < 0)
        {
            return null;
        }

        bool base64 = url.AsSpan(5, comma - 5).EndsWith(";base64", StringComparison.OrdinalIgnoreCase);
        ReadOnlySpan<char> payload = url.AsSpan(comma + 1);
        if (base64)
        {
            if (payload.Length / 4L * 3 > maxBytes + 3)
            {
                return null;
            }

            var sb = new StringBuilder(payload.Length);
            string text = payload.Contains('%') ? PercentDecode(url, comma + 1, maxBytes * 2)[(comma + 1)..] : payload.ToString();
            foreach (char c in text)
            {
                if (c is not (' ' or '\t' or '\n' or '\r' or '\f'))
                {
                    sb.Append(c);
                }
            }

            byte[] buffer = new byte[(sb.Length / 4 * 3) + 3];
            return Convert.TryFromBase64String(sb.ToString(), buffer, out int written) && written <= maxBytes ? buffer.AsSpan(0, written).ToArray() : null;
        }

        if (payload.Length > maxBytes * 3L)
        {
            return null;
        }

        var bytes = new List<byte>(payload.Length);
        for (int i = 0; i < payload.Length; i++)
        {
            char c = payload[i];
            if (c == '%' && i + 2 < payload.Length && IsHex(payload[i + 1]) && IsHex(payload[i + 2]))
            {
                bytes.Add((byte)((CssValueTokenizer.HexValue(payload[i + 1]) << 4) | CssValueTokenizer.HexValue(payload[i + 2])));
                i += 2;
            }
            else if (c < 0x80)
            {
                bytes.Add((byte)c);
            }
            else
            {
                return null;
            }

            if (bytes.Count > maxBytes)
            {
                return null;
            }
        }

        return bytes.ToArray();
    }

    private static string PercentDecode(string url, int from, int cap)
    {
        var sb = new StringBuilder(url.Length);
        sb.Append(url, 0, from);
        for (int i = from; i < url.Length && sb.Length < cap; i++)
        {
            if (url[i] == '%' && i + 2 < url.Length && IsHex(url[i + 1]) && IsHex(url[i + 2]))
            {
                sb.Append((char)((CssValueTokenizer.HexValue(url[i + 1]) << 4) | CssValueTokenizer.HexValue(url[i + 2])));
                i += 2;
            }
            else
            {
                sb.Append(url[i]);
            }
        }

        return sb.ToString();
    }

    private static bool IsHex(char c) => c is (>= '0' and <= '9') or (>= 'a' and <= 'f') or (>= 'A' and <= 'F');
}

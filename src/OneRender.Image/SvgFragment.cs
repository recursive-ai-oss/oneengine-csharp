using System.Buffers;
using System.Globalization;
using System.Text;

namespace OneRender.Image;

// The fragment of an SVG image's address (SVG 2 section 16.3, "Linking into SVG content"). An SVG used as an image is a document with its
// own URL: the element the fragment names matches :target there (Selectors 4 section 9.3), and a view element or an svgView() fragment
// chooses the view box. The SVG renderer draws a static document, so the fragment is written into the markup it is given.
internal static class SvgFragment
{
    private const string TargetAttribute = "data-onerender-target";
    private static readonly SearchValues<char> NotInDataFragment = SearchValues.Create("<>\"'%# ");
    private static readonly SearchValues<char> NotInValue = SearchValues.Create("\"'<&");

    // The address without its fragment. In a data: address an unescaped '#' often belongs to the drawing itself ("fill='#fff'"), so one
    // is a fragment there only after a base64 payload or after the last tag.
    public static bool TrySplit(string address, out string bare, out string fragment)
    {
        bare = address;
        fragment = string.Empty;
        int hash = address.LastIndexOf('#');
        if (hash <= 0 || hash == address.Length - 1)
        {
            return false;
        }

        if (address.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
        {
            if (address.AsSpan(hash + 1).IndexOfAny(NotInDataFragment) >= 0)
            {
                return false;
            }

            int comma = address.IndexOf(',', StringComparison.Ordinal);
            ReadOnlySpan<char> before = address.AsSpan(0, hash).TrimEnd();
            if (comma < 0 || comma >= hash
                || !(address.AsSpan(0, comma).EndsWith(";base64", StringComparison.OrdinalIgnoreCase) || before.EndsWith(">") || before.EndsWith("%3E", StringComparison.OrdinalIgnoreCase)))
            {
                return false;
            }
        }

        bare = address[..hash];
        fragment = address[(hash + 1)..];
        return true;
    }

    // The document as the fragment shows it; the same string when the fragment changes nothing. Linear in the document.
    public static string Apply(string markup, string fragment)
    {
        string name = Uri.UnescapeDataString(fragment);
        if (name.StartsWith("svgView(", StringComparison.Ordinal))
        {
            return WithView(markup, Argument(name, "viewBox("), Argument(name, "preserveAspectRatio("), Argument(name, "transform("));
        }

        for (int i = 0; NextTag(markup, ref i, out int nameStart, out int nameEnd, out int end); i = end)
        {
            if (!TryAttribute(markup, nameEnd, end, "id", out int at, out int length) || !markup.AsSpan(at, length).SequenceEqual(name))
            {
                continue;
            }

            ReadOnlySpan<char> element = markup.AsSpan(nameStart, nameEnd - nameStart);
            if (element[(element.LastIndexOf(':') + 1)..].SequenceEqual("view"))
            {
                return WithView(markup, Value(markup, nameEnd, end, "viewBox"), Value(markup, nameEnd, end, "preserveAspectRatio"), null);
            }

            return WithTarget(markup, nameEnd);
        }

        return markup;
    }

    // Marks the element and turns :target in the document's style sheets into a selector for the mark, which has the same specificity.
    // A document whose style sheets have no :target looks the same with any element targeted.
    private static string WithTarget(string markup, int insertAt)
    {
        StringBuilder? result = null;
        int copied = 0;
        for (int i = 0; NextTag(markup, ref i, out int nameStart, out int nameEnd, out int end); i = end)
        {
            ReadOnlySpan<char> element = markup.AsSpan(nameStart, nameEnd - nameStart);
            if (!element[(element.LastIndexOf(':') + 1)..].SequenceEqual("style") || markup[end - 2] == '/')
            {
                continue;
            }

            int close = markup.IndexOf("</", end, StringComparison.Ordinal);
            close = close < 0 ? markup.Length : close;
            for (int at = end; (at = markup.IndexOf(":target", at, close - at, StringComparison.OrdinalIgnoreCase)) >= 0; at += 7)
            {
                // An escaped colon is part of a class name, and a longer word is another pseudo-class (:target-within).
                if (markup[at - 1] == '\\' || (at + 7 < markup.Length && (char.IsLetterOrDigit(markup[at + 7]) || markup[at + 7] is '-' or '_' or '\\')))
                {
                    continue;
                }

                if (result is null)
                {
                    result = new StringBuilder(markup.Length + 64);
                }

                // The mark goes on the element where the copy passes it.
                Copy(result, markup, ref copied, at, insertAt);
                result.Append('[').Append(TargetAttribute).Append(']');
                copied = at + 7;
            }

            end = close;
        }

        if (result is null)
        {
            return markup;
        }

        Copy(result, markup, ref copied, markup.Length, insertAt);
        return result.ToString();
    }

    private static void Copy(StringBuilder result, string markup, ref int copied, int to, int insertAt)
    {
        if (copied <= insertAt && insertAt <= to)
        {
            result.Append(markup, copied, insertAt - copied).Append(' ').Append(TargetAttribute).Append("=\"\"");
            copied = insertAt;
        }

        result.Append(markup, copied, to - copied);
        copied = to;
    }

    // The document with the root element's view box and aspect ratio replaced.
    private static string WithView(string markup, string? viewBox, string? aspect, string? transform)
    {
        // SVG 2 section 8.2: a negative width or height makes a viewBox invalid, and an invalid one is ignored.
        if (viewBox is not null && !IsViewBox(viewBox))
        {
            viewBox = null;
        }

        int i = 0;
        if ((viewBox is null && aspect is null && transform is null) || !NextTag(markup, ref i, out _, out int nameEnd, out int end))
        {
            return markup;
        }

        var root = new StringBuilder(markup, nameEnd, end - nameEnd, end - nameEnd + 128);
        Replace(root, "viewBox", viewBox);
        Replace(root, "preserveAspectRatio", aspect);
        Replace(root, "transform", transform);
        // A view transform turns about the origin, not the middle of the box as a transform on the root element would.
        Replace(root, "transform-origin", transform is null ? null : "0 0");
        return string.Concat(markup.AsSpan(0, nameEnd), root.ToString(), markup.AsSpan(end));

        static void Replace(StringBuilder tag, string attribute, string? value)
        {
            if (value is null || value.AsSpan().IndexOfAny(NotInValue) >= 0)
            {
                return;
            }

            string text = tag.ToString();
            if (TryAttribute(text, 0, text.Length, attribute, out int at, out int length))
            {
                tag.Remove(at, length).Insert(at, value);
            }
            else
            {
                tag.Insert(0, " " + attribute + "=\"" + value + "\"");
            }
        }
    }

    private static bool IsViewBox(string value)
    {
        string[] parts = value.Split((char[])[' ', ',', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 4)
        {
            return false;
        }

        for (int i = 0; i < 4; i++)
        {
            if (!double.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out double v) || !double.IsFinite(v) || (i >= 2 && v < 0))
            {
                return false;
            }
        }

        return true;
    }

    // What stands between a function's parentheses in an svgView() fragment.
    private static string? Argument(string fragment, string function)
    {
        int at = fragment.IndexOf(function, StringComparison.Ordinal);
        if (at < 0)
        {
            return null;
        }

        // The argument of transform() is itself a list of functions, so parentheses are counted.
        int open = 1;
        for (int i = at + function.Length; i < fragment.Length; i++)
        {
            open += fragment[i] == '(' ? 1 : fragment[i] == ')' ? -1 : 0;
            if (open == 0)
            {
                return fragment[(at + function.Length)..i];
            }
        }

        return null;
    }

    private static string? Value(string markup, int from, int to, string attribute) =>
        TryAttribute(markup, from, to, attribute, out int at, out int length) ? markup.Substring(at, length) : null;

    // The next start tag at or after i, past comments, CDATA sections, declarations and end tags; end is just after its '>'.
    private static bool NextTag(string s, ref int i, out int nameStart, out int nameEnd, out int end)
    {
        nameStart = nameEnd = end = 0;
        while (i < s.Length && (i = s.IndexOf('<', i)) >= 0 && i + 1 < s.Length)
        {
            ReadOnlySpan<char> rest = s.AsSpan(i);
            string? skip = rest.StartsWith("<!--") ? "-->" : rest.StartsWith("<![CDATA[") ? "]]>" : null;
            if (skip is not null)
            {
                int past = s.IndexOf(skip, i + 4, StringComparison.Ordinal);
                i = past < 0 ? s.Length : past + skip.Length;
                continue;
            }

            if (s[i + 1] is '!' or '?' or '/')
            {
                // A doctype's internal subset holds declarations only, which this loop passes one by one.
                i += 2;
                continue;
            }

            nameStart = i + 1;
            nameEnd = nameStart;
            while (nameEnd < s.Length && !char.IsWhiteSpace(s[nameEnd]) && s[nameEnd] is not ('/' or '>'))
            {
                nameEnd++;
            }

            char quote = '\0';
            for (int k = nameEnd; k < s.Length; k++)
            {
                if (quote != '\0')
                {
                    quote = s[k] == quote ? '\0' : quote;
                }
                else if (s[k] is '"' or '\'')
                {
                    quote = s[k];
                }
                else if (s[k] == '>')
                {
                    end = k + 1;
                    return true;
                }
            }

            break;
        }

        return false;
    }

    // Where the value of an attribute of a start tag stands, between its quotes.
    private static bool TryAttribute(string s, int from, int to, string attribute, out int at, out int length)
    {
        at = length = 0;
        for (int i = from; i < to; i++)
        {
            if (s[i] is not ('"' or '\''))
            {
                continue;
            }

            int close = s.IndexOf(s[i], i + 1);
            if (close < 0 || close >= to)
            {
                return false;
            }

            int name = i - 1;
            while (name >= from && (char.IsWhiteSpace(s[name]) || s[name] == '='))
            {
                name--;
            }

            int start = name - attribute.Length + 1;
            if (start >= from && s.AsSpan(start, attribute.Length).SequenceEqual(attribute) && (start == from || char.IsWhiteSpace(s[start - 1])))
            {
                at = i + 1;
                length = close - at;
                return true;
            }

            i = close;
        }

        return false;
    }
}

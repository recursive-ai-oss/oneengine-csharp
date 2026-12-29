using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using OneRender.Interaction;

namespace OneRender.Tree;

/// <summary>
/// A transform that waits for the size of the viewport: the element, counted by start tags from the beginning of the serialization, its
/// matrix in a viewport of no size, and what a unit of width and of height add to the translation.
/// </summary>
internal readonly record struct SvgPercentTransform(int Element, SvgHitScene.M Base, double WidthX, double HeightX, double WidthY, double HeightY);

/// <summary>
/// The percentage transforms of an inline svg's serialization, held beside the string and never written in it, so that nothing a page puts
/// in its drawing can pass for one. They belong to the instance of the string they were made with.
/// </summary>
internal static class SvgPercentTransforms
{
    private static readonly ConditionalWeakTable<string, SvgPercentTransform[]> Beside = new();

    private const string Attribute = " transform=\"";

    public static SvgPercentTransform[]? Of(string? markup) => markup is not null && Beside.TryGetValue(markup, out SvgPercentTransform[]? held) ? held : null;

    /// <summary>Puts <paramref name="transforms"/> beside a markup just made; nothing when there are none.</summary>
    public static void Attach(string? markup, List<SvgPercentTransform> transforms)
    {
        if (markup is not null && transforms.Count > 0)
        {
            Beside.AddOrUpdate(markup, [.. transforms]);
        }
    }

    /// <summary>Whether two serializations draw the same: equal text and equal transforms beside it.</summary>
    public static bool Same(string? a, string? b) =>
        string.Equals(a, b, StringComparison.Ordinal) && (ReferenceEquals(a, b) || Of(a).AsSpan().SequenceEqual(Of(b)));

    /// <summary>Turns the offsets in the text at which each transform's element was being written into that element's count.</summary>
    public static void CountElements(string markup, List<SvgPercentTransform> transforms, int from)
    {
        int position = 0, element = 0, next = from;
        while (next < transforms.Count && NextStartTag(markup, ref position, out _, out int end))
        {
            while (next < transforms.Count && transforms[next].Element < end)
            {
                transforms[next] = transforms[next] with { Element = element };
                next++;
            }

            element++;
        }
    }

    /// <summary>The markup with those transforms as they are in a viewport of the given size; the markup itself when it has none.</summary>
    public static string Resolve(string markup, double width, double height) => Resolve(markup, Of(markup), width, height);

    public static string Resolve(string markup, SvgPercentTransform[]? transforms, double width, double height)
    {
        if (transforms is null)
        {
            return markup;
        }

        var sb = new StringBuilder(markup.Length + (16 * transforms.Length));
        int position = 0, element = 0, next = 0, copied = 0;
        while (next < transforms.Length && NextStartTag(markup, ref position, out int start, out int end))
        {
            if (transforms[next].Element == element++)
            {
                SvgPercentTransform t = transforms[next++];
                if (ValueOfTransform(markup, start, end, out int value, out int close))
                {
                    double x = t.Base.E + (t.WidthX * width) + (t.HeightX * height), y = t.Base.F + (t.WidthY * width) + (t.HeightY * height);
                    sb.Append(markup, copied, value - copied).Append(CultureInfo.InvariantCulture, $"matrix({t.Base.A + 0.0:R} {t.Base.B + 0.0:R} {t.Base.C + 0.0:R} {t.Base.D + 0.0:R} {x + 0.0:R} {y + 0.0:R})");
                    copied = close;
                }
            }
        }

        return sb.Append(markup, copied, markup.Length - copied).ToString();
    }

    // Where the value of the tag's transform attribute starts and where its closing quote is.
    private static bool ValueOfTransform(string markup, int start, int end, out int value, out int close)
    {
        char quote = '\0';
        for (int i = start; i < end; i++)
        {
            char c = markup[i];
            if (quote != '\0')
            {
                quote = c == quote ? '\0' : quote;
            }
            else if (c is '"' or '\'')
            {
                quote = c;
            }
            else if (markup.AsSpan(i, end - i).StartsWith(Attribute, StringComparison.Ordinal))
            {
                value = i + Attribute.Length;
                close = markup.IndexOf('"', value, end - value);
                return close >= 0;
            }
        }

        value = close = 0;
        return false;
    }

    // The next start tag at or after position, from its '<' to past its '>'; comments, CDATA sections and end tags are passed over.
    private static bool NextStartTag(string markup, ref int position, out int start, out int end)
    {
        while (position < markup.Length && (start = markup.IndexOf('<', position)) >= 0 && start + 1 < markup.Length)
        {
            ReadOnlySpan<char> rest = markup.AsSpan(start);
            string? closer = rest.StartsWith("<!--", StringComparison.Ordinal) ? "-->"
                : rest.StartsWith("<![CDATA[", StringComparison.Ordinal) ? "]]>"
                : rest[1] is '/' or '!' or '?' ? ">" : null;
            if (closer is not null)
            {
                int at = rest.IndexOf(closer, StringComparison.Ordinal);
                position = at < 0 ? markup.Length : start + at + closer.Length;
                continue;
            }

            char quote = '\0';
            for (int i = start + 1; i < markup.Length; i++)
            {
                char c = markup[i];
                if (quote != '\0')
                {
                    quote = c == quote ? '\0' : quote;
                }
                else if (c is '"' or '\'')
                {
                    quote = c;
                }
                else if (c == '>')
                {
                    position = end = i + 1;
                    return true;
                }
            }

            position = markup.Length;
        }

        start = end = 0;
        return false;
    }
}

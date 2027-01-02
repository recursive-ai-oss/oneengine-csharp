using System;
using System.Globalization;

namespace RecursiveAI.OneHtml.Css;

public sealed partial class ComputedStyle
{
    // The computed forms of the text properties that are not the cascaded tokens: legacy spellings, omitted defaults, absolute lengths.
    private string TextValue(int id, string name, string text)
    {
        switch (name)
        {
            case "tab-size":
                {
                    StyleValue v = Get(id);
                    TokenRange r = TokenRange.Of(v.Tokens).Trim();
                    bool length = !r.IsEmpty && r.Kind(r.From) == CssTokenKind.Dimension && r.Next(r.From) == r.To;
                    return length && CssQuantity.TryParse(v.Tokens, QuantityKinds.Length, out CssQuantity q)
                        ? CssUnits.FormatNumber(q.Resolve(LengthContextFor(FontSizePx))) + "px"
                        : text;
                }

            case "letter-spacing":
                // CSS Text 4 section 8.2: normal computes to zero, and a resolved zero reads normal.
                // A zero written in a font-relative unit stays a length.
                return text == "0px" && Get(id).Text.Trim() is "0" or "0px" or "-0px" ? "normal" : text;
            case "text-justify":
                return text == "distribute" ? "inter-character" : text;
            case "text-orientation":
                return text == "sideways-right" ? "sideways" : text;
            case "writing-mode":
                return WritingMode;
            case "text-fit":
                return text.Replace(" consistent", string.Empty, StringComparison.Ordinal);
            case "text-underline-offset" or "text-decoration-thickness":
                // A zero length added to a percentage leaves the percentage (CSS Values 4 section 10.10).
                return text.StartsWith("calc(", StringComparison.Ordinal) && (text.EndsWith("% - 0px)", StringComparison.Ordinal) || text.EndsWith("% + 0px)", StringComparison.Ordinal))
                    ? text[5..^7]
                    : text;
            case "text-emphasis-style":
                return EmphasisStyleText(text);
            case "hyphenate-limit-chars":
                {
                    string[] parts = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    for (int i = 0; i < parts.Length; i++)
                    {
                        if (parts[i].StartsWith("calc(", StringComparison.Ordinal)
                            && double.TryParse(parts[i].AsSpan(5, parts[i].Length - 6), NumberStyles.Float, CultureInfo.InvariantCulture, out double n))
                        {
                            parts[i] = CssUnits.FormatNumber(Math.Floor(n + 0.5));
                        }
                    }

                    // CSS Text 4 section 6.5: an omitted third value is the second, an omitted second is auto.
                    int length = parts.Length == 3 && parts[2] == parts[1] ? 2 : parts.Length;
                    length = length == 2 && parts[1] == "auto" ? 1 : length;
                    return string.Join(' ', parts, 0, length);
                }

            case "grid-row-start" or "grid-row-end" or "grid-column-start" or "grid-column-end" when text.Contains('.', StringComparison.Ordinal) || text.Contains('-', StringComparison.Ordinal):
                return GridLineText(id, text);
            case "grid-auto-columns" or "grid-auto-rows" when text.Contains('-', StringComparison.Ordinal):
                return NonNegativeTracksText(text);
            case "text-box-edge":
                return TextEdgeText(text);
            default:
                return text;
        }
    }

    // CSS Values 4 section 10.9: the integer of a grid line that a math function gave is rounded, and in a span it is at least 1. A literal number is
    // already in range, so only a calculation changes here.
    private string GridLineText(int id, string text)
    {
        if (!Get(id).Text.Contains('(', StringComparison.Ordinal))
        {
            return text;
        }

        string[] parts = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        bool span = Array.IndexOf(parts, "span") >= 0;
        for (int i = 0; i < parts.Length; i++)
        {
            if (double.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out double n))
            {
                n = Math.Floor(n + 0.5);
                parts[i] = (span ? Math.Max(1, n) : n).ToString("0", CultureInfo.InvariantCulture);
            }
        }

        return string.Join(' ', parts);
    }

    // Track sizes are non-negative, so a calculation that came out below zero computes to zero (CSS Values 4 section 10.9).
    private static string NonNegativeTracksText(string text)
    {
        var result = new System.Text.StringBuilder(text.Length);
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] == '-' && (i == 0 || text[i - 1] is ' ' or '(') && i + 1 < text.Length && (char.IsAsciiDigit(text[i + 1]) || text[i + 1] == '.'))
            {
                for (i++; i < text.Length && text[i] is not (' ' or ',' or ')'); i++)
                {
                }

                result.Append("0px");
                i--;
                continue;
            }

            result.Append(text[i]);
        }

        return result.ToString();
    }

    // Text Decoration 3 section 3.1: the computed style names the shape, which defaults by the typographic mode, and leaves the default fill out.
    private string EmphasisStyleText(string text)
    {
        if (text is "none" || text.Length == 0 || text[0] is '"' or '\'')
        {
            return text;
        }

        bool open = false;
        string? shape = null;
        foreach (string word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            switch (word.AsciiLower())
            {
                case "filled":
                    break;
                case "open":
                    open = true;
                    break;
                case var named:
                    shape = named;
                    break;
            }
        }

        shape ??= (_mode >> 1) is 1 or 2 && GetPropertyValue("text-orientation").Trim() != "sideways" ? "sesame" : "circle";
        return open ? "open " + shape : shape;
    }

    // CSS Inline 3 section 5.3: an under edge that the over edge already implies is left out.
    private static string TextEdgeText(string text)
    {
        string[] words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length != 2)
        {
            return text;
        }

        return words[0] == words[1] || words[1] == "text" ? words[0]
            : words[0] == "text" && words[1] == "alphabetic" ? words[1]
            : text;
    }
}

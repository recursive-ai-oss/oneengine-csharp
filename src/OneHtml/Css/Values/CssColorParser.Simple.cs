using System;
using System.Buffers;
using System.Globalization;

namespace RecursiveAI.OneHtml.Css;

// Hex colors, keywords and plain rgb()/rgba() read straight from the text, without tokens or a tree: a script that draws on a canvas
// sets such a string for every shape. Anything else (comments, escapes, signs, exponents, none, math functions) is left to the parser.
internal static partial class CssColorParser
{
    private const int LongestSimple = 128;
    private const string CssSpace = " \t\n\r\f";
    private static readonly SearchValues<char> HexDigits = SearchValues.Create("0123456789ABCDEFabcdef");
    private static readonly SearchValues<char> Letters = SearchValues.Create("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz");

    // False when the text is not of a simple shape. Otherwise isColor and color are what parsing it in full gives.
    public static bool TryParseSimple(string text, ColorParseOptions opt, out CssColor color, out bool isColor)
    {
        color = default;
        isColor = false;
        if (text.Length > LongestSimple)
        {
            return false;
        }

        ReadOnlySpan<char> s = text.AsSpan().Trim(CssSpace);
        if (s.IsEmpty)
        {
            return false;
        }

        if (s[0] == '#')
        {
            if (s[1..].ContainsAnyExcept(HexDigits))
            {
                return false;
            }

            isColor = TryHex(s[1..], out color);
            return true;
        }

        if (!s.ContainsAnyExcept(Letters))
        {
            isColor = TryKeyword(s.Length == text.Length ? text : s.ToString(), opt, out color);
            return true;
        }

        int at = s.StartsWith("rgb(", StringComparison.OrdinalIgnoreCase) ? 4 : s.StartsWith("rgba(", StringComparison.OrdinalIgnoreCase) ? 5 : 0;
        if (at == 0)
        {
            return false;
        }

        Skip(s, ref at);
        if (!ReadPlain(s, ref at, out double r, out bool rPercent))
        {
            return false;
        }

        bool spaced = Skip(s, ref at);
        bool legacy = Take(s, ref at, ',');
        if (!legacy && !spaced)
        {
            return false;
        }

        Skip(s, ref at);
        if (!ReadPlain(s, ref at, out double g, out bool gPercent))
        {
            return false;
        }

        spaced = Skip(s, ref at);
        if (legacy ? !Take(s, ref at, ',') : !spaced)
        {
            return false;
        }

        Skip(s, ref at);
        if (!ReadPlain(s, ref at, out double b, out bool bPercent))
        {
            return false;
        }

        Skip(s, ref at);
        double alpha = 1;
        if (Take(s, ref at, legacy ? ',' : '/'))
        {
            Skip(s, ref at);
            if (!ReadPlain(s, ref at, out alpha, out bool alphaPercent))
            {
                return false;
            }

            alpha = alphaPercent ? alpha / 100 : alpha;
            Skip(s, ref at);
        }

        // The legacy form's three channels are all numbers or all percentages: a mix is invalid, which the parser says.
        if (!Take(s, ref at, ')') || at != s.Length || (legacy && (rPercent != gPercent || gPercent != bPercent)))
        {
            return false;
        }

        r = rPercent ? r * 255 / 100 : r;
        g = gPercent ? g * 255 / 100 : g;
        b = bPercent ? b * 255 / 100 : b;
        color = new CssColor(ColorSpace.Srgb, Math.Clamp(r, 0, 255) / 255, Math.Clamp(g, 0, 255) / 255, Math.Clamp(b, 0, 255) / 255, Math.Clamp(alpha, 0, 1), 0, true);
        isColor = true;
        return true;
    }

    private static bool Skip(ReadOnlySpan<char> s, ref int at)
    {
        int from = at;
        while (at < s.Length && s[at] is ' ' or '\t' or '\n' or '\r' or '\f')
        {
            at++;
        }

        return at > from;
    }

    private static bool Take(ReadOnlySpan<char> s, ref int at, char c)
    {
        if (at >= s.Length || s[at] != c)
        {
            return false;
        }

        at++;
        return true;
    }

    // Digits with an optional fraction and percent sign, ended by a space or punctuation of the function.
    private static bool ReadPlain(ReadOnlySpan<char> s, ref int at, out double value, out bool percent)
    {
        value = 0;
        percent = false;
        int from = at;
        SkipDigits(s, ref at);
        if (at < s.Length && s[at] == '.')
        {
            int point = ++at;
            SkipDigits(s, ref at);
            if (at == point)
            {
                return false;
            }
        }

        if (at == from)
        {
            return false;
        }

        value = double.Parse(s[from..at], NumberStyles.Float, CultureInfo.InvariantCulture);
        percent = Take(s, ref at, '%');
        return at < s.Length && s[at] is ' ' or '\t' or '\n' or '\r' or '\f' or ',' or '/' or ')';
    }

    private static void SkipDigits(ReadOnlySpan<char> s, ref int at)
    {
        while (at < s.Length && char.IsAsciiDigit(s[at]))
        {
            at++;
        }
    }
}

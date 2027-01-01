using System;
using System.Collections.Frozen;
using System.Globalization;
using System.Text;

namespace RecursiveAI.OneHtml.Css;

/// <summary>
/// The number form of a computed value as <c>getComputedStyle</c> writes it: six significant digits, no trailing zeros, and an exponent
/// (<c>1.23457e+06</c>) when the decimal exponent is below -4 or at least 6, as C's <c>%g</c> does (CSSOM "serialize a CSS component value" leaves the
/// precision to the user agent; CSS Color 4 section 15.1 asks for at least six digits).
/// </summary>
internal static class ComputedNumbers
{
    /// <summary>The number rounded to six significant digits and written in the shortest form.</summary>
    public static string Format(double v)
    {
        if (!double.IsFinite(v))
        {
            return CssUnits.FormatNumber(v);
        }

        if (v == 0)
        {
            return 1 / v < 0 ? "-0" : "0";
        }

        // "E5" gives d.ddddde+XXX with the digits already rounded to six significant ones.
        string e = v.ToString("E5", CultureInfo.InvariantCulture);
        int ePos = e.IndexOf('E', StringComparison.Ordinal);
        int exp = int.Parse(e.AsSpan(ePos + 1), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
        bool negative = e[0] == '-';
        string digits = e[(negative ? 1 : 0)..ePos].Replace(".", string.Empty, StringComparison.Ordinal).TrimEnd('0');
        if (digits.Length == 0)
        {
            digits = "0";
        }

        var sb = new StringBuilder();
        if (negative)
        {
            sb.Append('-');
        }

        if (exp < -4 || exp >= 6)
        {
            sb.Append(digits[0]);
            if (digits.Length > 1)
            {
                sb.Append('.').Append(digits, 1, digits.Length - 1);
            }

            sb.Append('e').Append(exp < 0 ? '-' : '+');
            int abs = Math.Abs(exp);
            if (abs < 10)
            {
                sb.Append('0');
            }

            return sb.Append(abs.ToString(CultureInfo.InvariantCulture)).ToString();
        }

        if (exp < 0)
        {
            sb.Append("0.").Append('0', -exp - 1).Append(digits);
        }
        else if (digits.Length <= exp + 1)
        {
            sb.Append(digits).Append('0', exp + 1 - digits.Length);
        }
        else
        {
            sb.Append(digits, 0, exp + 1).Append('.').Append(digits, exp + 1, digits.Length - exp - 1);
        }

        return sb.ToString();
    }

    /// <summary>
    /// Rewrites every decimal number in a computed value text to <see cref="Format"/>. Strings, <c>url()</c>, identifiers, hex colors and numbers written
    /// as plain integers are left as they are, so an integer such as a <c>z-index</c> keeps all its digits.
    /// </summary>
    public static string Round(string text)
    {
        int i = 0;
        StringBuilder? sb = null;
        int copied = 0;
        while (i < text.Length)
        {
            char ch = text[i];
            if (ch is '"' or '\'')
            {
                i = SkipString(text, i);
                continue;
            }

            if (IsIdentChar(ch) || ch == '#')
            {
                // An identifier, a function name, a hex color or a unit-less word; `url(` hides an unquoted address.
                int start = i;
                i++;
                while (i < text.Length && (IsIdentChar(text[i]) || char.IsAsciiDigit(text[i]) || text[i] == '-'))
                {
                    i++;
                }

                if (i < text.Length && text[i] == '(' && i - start == 3 && text.AsSpan(start, 3).Equals("url", StringComparison.OrdinalIgnoreCase))
                {
                    int close = text.IndexOf(')', i);
                    i = close < 0 ? text.Length : close + 1;
                }

                continue;
            }

            if (StartsNumber(text, i))
            {
                int start = i;
                bool fractional = false;
                if (text[i] is '+' or '-')
                {
                    i++;
                }

                while (i < text.Length && char.IsAsciiDigit(text[i]))
                {
                    i++;
                }

                if (i < text.Length && text[i] == '.' && i + 1 < text.Length && char.IsAsciiDigit(text[i + 1]))
                {
                    fractional = true;
                    i++;
                    while (i < text.Length && char.IsAsciiDigit(text[i]))
                    {
                        i++;
                    }
                }

                if (i < text.Length && text[i] is 'e' or 'E')
                {
                    int j = i + 1;
                    if (j < text.Length && text[j] is '+' or '-')
                    {
                        j++;
                    }

                    if (j < text.Length && char.IsAsciiDigit(text[j]))
                    {
                        while (j < text.Length && char.IsAsciiDigit(text[j]))
                        {
                            j++;
                        }

                        fractional = true;
                        i = j;
                    }
                }

                bool negativeZero = !fractional && i - start == 2 && text[start] == '-' && text[start + 1] == '0';
                if ((fractional || negativeZero) && double.TryParse(text.AsSpan(start, i - start), NumberStyles.Float, CultureInfo.InvariantCulture, out double v))
                {
                    // Chrome never writes a negative zero.
                    string formatted = v == 0 ? "0" : Format(v);
                    if (formatted != text.Substring(start, i - start))
                    {
                        sb ??= new StringBuilder(text.Length + 8);
                        sb.Append(text, copied, start - copied).Append(formatted);
                        copied = i;
                    }
                }

                continue;
            }

            i++;
        }

        if (sb is null)
        {
            return text;
        }

        return sb.Append(text, copied, text.Length - copied).ToString();
    }

    private static bool IsIdentChar(char c) => char.IsAsciiLetter(c) || c == '_' || c == '\\' || c > 127;

    private static bool StartsNumber(string t, int i)
    {
        char c = t[i];
        if (char.IsAsciiDigit(c))
        {
            return true;
        }

        if (c == '.')
        {
            return i + 1 < t.Length && char.IsAsciiDigit(t[i + 1]);
        }

        if (c is '+' or '-')
        {
            if (i + 1 >= t.Length)
            {
                return false;
            }

            char n = t[i + 1];
            return char.IsAsciiDigit(n) || (n == '.' && i + 2 < t.Length && char.IsAsciiDigit(t[i + 2]));
        }

        return false;
    }

    private static int SkipString(string t, int i)
    {
        char q = t[i++];
        while (i < t.Length)
        {
            if (t[i] == '\\')
            {
                i += 2;
                continue;
            }

            if (t[i++] == q)
            {
                break;
            }
        }

        return Math.Min(i, t.Length);
    }

    /// <summary>
    /// A computed value with each infinite or not-a-number constant written as the finite value a property can hold: CSS Values 4
    /// section 10.9 clamps an infinity to the largest supported value and turns NaN into zero. The limits are those Chrome reports.
    /// Text with a string in it is left alone. Outside <c>calc()</c> the words <c>infinity</c> and <c>NaN</c> are identifiers
    /// (a font family, an animation or grid line name), so there they are rewritten only for the properties that take no identifier.
    /// </summary>
    public static string ClampConstants(string property, string text)
    {
        if (text.AsSpan().IndexOfAny('"', '\'') >= 0 || text.Contains("url(", StringComparison.Ordinal))
        {
            return text;
        }

        StringBuilder? sb = null;
        int copied = 0;
        bool bare = NumericProperties.Contains(property);
        for (int i = 0; i < text.Length; i++)
        {
            // A constant is a whole word: not part of a name.
            if (i > 0 && IsNameChar(text[i - 1]))
            {
                continue;
            }

            ReadOnlySpan<char> rest = text.AsSpan(i);
            bool wrapped = rest.StartsWith("calc(", StringComparison.Ordinal);
            if (!wrapped && !bare)
            {
                continue;
            }

            int at = wrapped ? 5 : 0;
            bool negative = rest[at..].StartsWith("-", StringComparison.Ordinal);
            at += negative ? 1 : 0;
            bool nan = rest[at..].StartsWith("NaN", StringComparison.Ordinal);
            if (!nan && !rest[at..].StartsWith("infinity", StringComparison.Ordinal))
            {
                continue;
            }

            at += nan ? 3 : 8;
            if (wrapped && rest[at..].StartsWith(" * 1", StringComparison.Ordinal))
            {
                at += 4;
            }

            int unitStart = at;
            while (at < rest.Length && (char.IsAsciiLetter(rest[at]) || rest[at] == '%'))
            {
                at++;
            }

            ReadOnlySpan<char> unit = rest[unitStart..at];
            if (wrapped)
            {
                if (at >= rest.Length || rest[at] != ')')
                {
                    continue;
                }

                at++;
            }
            else if (at < rest.Length && IsNameChar(rest[at]))
            {
                continue;
            }

            (double limit, string suffix) = unit switch
            {
                "" when property is "z-index" => (negative ? 2147483648.0 : 2147483647.0, string.Empty),
                "" => (double.MaxValue, string.Empty),
                "s" or "ms" => (double.MaxValue, unit.ToString()),
                "%" when property is "scale" => (double.MaxValue, string.Empty),
                "%" when property is "translate" => (float.MaxValue, "%"),
                "deg" or "grad" or "rad" or "turn" => (0, string.Empty),
                _ => (33554400.0, "px"),
            };
            // An angle stays as written: it is reduced where it is used.
            if (limit == 0)
            {
                i += at - 1;
                continue;
            }

            // A value that leaves calc() is clamped to the property's range (CSS Values 4 section 10.9).
            double value = nan ? 0 : negative ? -limit : limit;
            value = property is "flex-line-count" ? Math.Max(value, 1) : value;
            string number = property is "z-index" && !nan ? value.ToString("0", CultureInfo.InvariantCulture) : Format(value);
            (sb ??= new StringBuilder()).Append(text, copied, i - copied).Append(number).Append(suffix);
            copied = i + at;
            i = copied - 1;
        }

        return sb?.Append(text, copied, text.Length - copied).ToString() ?? text;
    }

    private static bool IsNameChar(char c) => IsIdentChar(c) || char.IsAsciiDigit(c) || c == '-';

    // Properties whose value holds numbers, lengths or times and no author-chosen identifier.
    private static readonly FrozenSet<string> NumericProperties = new[]
    {
        "animation-delay", "animation-duration", "animation-iteration-count", "transition-delay", "transition-duration",
        "width", "height", "min-width", "min-height", "max-width", "max-height", "block-size", "inline-size", "flex-basis",
        "top", "right", "bottom", "left", "inset",
        "margin", "margin-top", "margin-right", "margin-bottom", "margin-left",
        "padding", "padding-top", "padding-right", "padding-bottom", "padding-left",
        "border-width", "border-top-width", "border-right-width", "border-bottom-width", "border-left-width",
        "border-radius", "border-top-left-radius", "border-top-right-radius", "border-bottom-right-radius", "border-bottom-left-radius",
        "outline-width", "outline-offset", "column-width", "column-height", "column-count", "column-gap", "row-gap", "gap",
        "font-size", "line-height", "letter-spacing", "word-spacing", "text-indent", "vertical-align", "tab-size",
        "flex-grow", "flex-shrink", "flex-line-count", "order", "z-index", "orphans", "widows", "opacity", "zoom", "scale", "translate",
    }.ToFrozenSet(StringComparer.Ordinal);
}

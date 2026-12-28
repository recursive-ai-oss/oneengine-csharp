using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace RecursiveAI.OneHtml.Parsing;

/// <summary>
/// The rules for parsing pseudo-attributes from a string (Associating Style Sheets with XML documents), as DOM reads the attributes of a
/// processing instruction from its data: <c>name="value"</c> pairs apart by white space; anything else makes the whole string have none.
/// </summary>
internal static class PseudoAttributes
{
    /// <summary>The value of the pseudo-attribute, or null when there is none or the data is not a list of pseudo-attributes.</summary>
    public static string? Get(string data, string name)
    {
        string? found = null;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        int i = 0;
        SkipSpace(data, ref i);
        while (i < data.Length)
        {
            int start = i;
            while (i < data.Length && data[i] is not ('=' or '"' or '\'' or '<' or '>' or '&' or '/') && !IsSpace(data[i]))
            {
                i++;
            }

            string key = data[start..i];
            SkipSpace(data, ref i);
            if (key.Length == 0 || char.IsAsciiDigit(key[0]) || key[0] is '-' or '.' || !seen.Add(key) || i >= data.Length || data[i++] != '=')
            {
                return null;
            }

            SkipSpace(data, ref i);
            if (i >= data.Length || data[i] is not ('"' or '\''))
            {
                return null;
            }

            char quote = data[i++];
            var value = new StringBuilder();
            while (i < data.Length && data[i] != quote)
            {
                if (data[i] == '&')
                {
                    if (!TryReference(data, ref i, value))
                    {
                        return null;
                    }
                }
                else if (data[i] == '<')
                {
                    return null;
                }
                else
                {
                    value.Append(data[i++]);
                }
            }

            if (i >= data.Length)
            {
                return null;
            }

            i++;
            if (key == name)
            {
                found = value.ToString();
            }

            if (i < data.Length && !IsSpace(data[i]))
            {
                return null;
            }

            SkipSpace(data, ref i);
        }

        return found;
    }

    private static bool IsSpace(char c) => c is ' ' or '\t' or '\n' or '\r';

    private static void SkipSpace(string data, ref int i)
    {
        while (i < data.Length && IsSpace(data[i]))
        {
            i++;
        }
    }

    // A predefined entity or character reference of XML, at the ampersand.
    private static bool TryReference(string data, ref int i, StringBuilder into)
    {
        int end = data.IndexOf(';', i + 1, Math.Min(12, data.Length - i - 1));
        if (end < 0)
        {
            return false;
        }

        ReadOnlySpan<char> body = data.AsSpan(i + 1, end - i - 1);
        i = end + 1;
        if (body is ['#', .. var digits])
        {
            bool parsed = digits is ['x', .. var hex]
                ? int.TryParse(hex, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int code)
                : int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out code);
            if (!parsed || !Rune.TryCreate(code, out Rune rune))
            {
                return false;
            }

            into.Append(rune.ToString());
            return true;
        }

        char named = body switch { "amp" => '&', "lt" => '<', "gt" => '>', "quot" => '"', "apos" => '\'', _ => '\0' };
        into.Append(named);
        return named != '\0';
    }
}

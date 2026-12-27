using System.Globalization;
using System.Text;

namespace OneRender.Interaction;

// Identifiers as computed values serialize them (CSSOM "serialize an identifier"), and back.
internal static class CssNames
{
    public static string Unescape(string text)
    {
        if (!text.Contains('\\'))
        {
            return text;
        }

        var result = new StringBuilder(text.Length);
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] != '\\' || i + 1 >= text.Length)
            {
                result.Append(text[i]);
                continue;
            }

            int end = i + 1;
            while (end < text.Length && end - i <= 6 && char.IsAsciiHexDigit(text[end]))
            {
                end++;
            }

            if (end == i + 1)
            {
                result.Append(text[++i]);
                continue;
            }

            int code = int.Parse(text.AsSpan(i + 1, end - i - 1), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            result.Append(Rune.IsValid(code) && code != 0 ? new Rune(code).ToString() : "\uFFFD");
            i = end < text.Length && text[end] == ' ' ? end : end - 1;
        }

        return result.ToString();
    }

    // Every character that is not plainly part of a name is written as a hexadecimal escape, which is always read back.
    public static string Escape(string name)
    {
        var result = new StringBuilder(name.Length);
        for (int i = 0; i < name.Length; i++)
        {
            char c = name[i];
            if (char.IsAsciiLetter(c) || c == '_' || c >= 0x80 || ((char.IsAsciiDigit(c) || c == '-') && i > 0) || (c == '-' && name.Length > 1))
            {
                result.Append(c);
            }
            else
            {
                result.Append('\\').Append(((int)c).ToString("x", CultureInfo.InvariantCulture)).Append(' ');
            }
        }

        return result.ToString();
    }
}

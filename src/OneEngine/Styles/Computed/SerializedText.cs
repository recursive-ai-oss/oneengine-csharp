using System.Globalization;
using System.Text;
using RecursiveAI.OneHtml.Css;

namespace OneRender.Style;

// Text forms getComputedStyle() and the computed values share.
internal static class SerializedText
{
    // CSS Fonts 4 §6.12: tags in double quotes, sorted, the value left out when it is 1 (on), off written 0.
    internal static string FeatureSettings(string written)
    {
        if (written is "normal" or "")
        {
            return "normal";
        }

        var items = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (string item in written.Split(','))
        {
            string[] w = item.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (w.Length == 0)
            {
                continue;
            }

            string tag = w[0].Trim('"', '\'');
            string value = w.Length > 1 ? (w[1] == "on" ? "1" : w[1] == "off" ? "0" : w[1]) : "1";
            items[tag] = value;
        }

        var sb = new StringBuilder();
        foreach (KeyValuePair<string, string> kv in items)
        {
            sb.Append(sb.Length > 0 ? ", " : string.Empty).Append('"').Append(kv.Key).Append('"');
            if (kv.Value != "1")
            {
                sb.Append(' ').Append(kv.Value);
            }
        }

        return sb.ToString();
    }
    internal static string Number(double v) => Numbers(CssText.Number(v));
    /// <summary>A length in px as <c>getComputedStyle()</c> prints it.</summary>
    internal static string Px(double v) => Number(v / CssText.Unzoom) + "px";
    /// <summary>A number as <c>getComputedStyle()</c> prints it.</summary>
    internal static string Num(double v) => Number(v);
    // A browser keeps at most six significant digits of a number when it serializes a computed value.
    internal static string Numbers(string text)
    {
        StringBuilder? sb = null;
        int i = 0;
        while (i < text.Length)
        {
            char c = text[i];
            if (!(char.IsAsciiDigit(c) || (c == '.' && i + 1 < text.Length && char.IsAsciiDigit(text[i + 1]))) || (i > 0 && (char.IsAsciiLetter(text[i - 1]) || text[i - 1] == '-' && i > 1 && char.IsAsciiLetter(text[i - 2]))))
            {
                sb?.Append(c);
                i++;
                continue;
            }

            int start = i;
            bool dot = false;
            while (i < text.Length && (char.IsAsciiDigit(text[i]) || (text[i] == '.' && !dot)))
            {
                dot |= text[i] == '.';
                i++;
            }

            ReadOnlySpan<char> run = text.AsSpan(start, i - start);
            if (dot && SignificantDigits(run) > 6 && double.TryParse(run, NumberStyles.Float, CultureInfo.InvariantCulture, out double d))
            {
                sb ??= new StringBuilder(text.Length).Append(text, 0, start);
                sb.Append(CssText.Number(Math.Round(d, DecimalsFor(d), MidpointRounding.AwayFromZero)));
            }
            else
            {
                sb?.Append(run);
            }
        }

        return sb is null ? text : sb.ToString();
    }
    private static int SignificantDigits(ReadOnlySpan<char> run)
    {
        int n = 0;
        bool leading = true;
        foreach (char c in run)
        {
            if (c == '.')
            {
                continue;
            }

            if (leading && c == '0')
            {
                continue;
            }

            leading = false;
            n++;
        }

        return n;
    }
    private static int DecimalsFor(double d)
    {
        double a = Math.Abs(d);
        int integerDigits = a < 1 ? 0 : (int)Math.Floor(Math.Log10(a)) + 1;
        return Math.Max(0, 6 - integerDigits);
    }
}

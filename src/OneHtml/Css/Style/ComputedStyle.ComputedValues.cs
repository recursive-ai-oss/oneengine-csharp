using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace RecursiveAI.OneHtml.Css;

public sealed partial class ComputedStyle
{
    private static readonly string[] ColorFunctions = ["rgb", "rgba", "hsl", "hsla", "hwb", "lab", "lch", "oklab", "oklch", "color", "color-mix", "light-dark", "contrast-color", "alpha"];

    // Properties whose value holds colors among other things; each color inside is written as the computed color it is (CSS Color 4 section 4.4).
    private static bool HoldsColors(string name) =>
        name is "background-image" or "mask-image" or "border-image-source" or "list-style-image" or "filter" or "backdrop-filter" or "mask-border-source"
            or "-webkit-mask-box-image-source" or "shape-outside";

    // CSS Color 5 section 4: the computed value of light-dark() with images is the image of the used color scheme, and none there is an
    // image of transparent black. With two colors it is a color, which NormalizeColors writes.
    private string ChooseImageArms(string name, string text)
    {
        const string Function = "light-dark(";
        if (name is not ("background-image" or "mask-image" or "border-image-source" or "list-style-image"))
        {
            return text;
        }

        for (int from = 0; (from = text.IndexOf(Function, from, StringComparison.OrdinalIgnoreCase)) >= 0;)
        {
            int open = from + Function.Length - 1;
            int close = MatchingParen(text, open);
            if (close <= open || close >= text.Length || text[close] != ')' || !TrySplitArms(text, open + 1, close, out int comma))
            {
                return text;
            }

            if (CssColor.TryParse(CssTree.ParseComponentValueList(text[from..(close + 1)]).Values, out _, ColorOptions))
            {
                from = close + 1;
                continue;
            }

            string arm = (UsedDarkScheme ? text[(comma + 1)..close] : text[(open + 1)..comma]).Trim();
            if (arm.Equals("none", StringComparison.OrdinalIgnoreCase))
            {
                arm = "image(rgba(0, 0, 0, 0))";
            }

            text = string.Concat(text.AsSpan(0, from), arm, text.AsSpan(close + 1));
        }

        return text;
    }

    // The one comma of a function's arguments that stands outside every inner function and string.
    private static bool TrySplitArms(string text, int from, int to, out int comma)
    {
        comma = -1;
        int depth = 0;
        for (int i = from; i < to; i++)
        {
            char ch = text[i];
            if (ch is '"' or '\'')
            {
                for (i++; i < to && text[i] != ch; i++)
                {
                    i += text[i] == '\\' ? 1 : 0;
                }
            }
            else if (ch == '(')
            {
                depth++;
            }
            else if (ch == ')')
            {
                depth--;
            }
            else if (ch == ',' && depth == 0)
            {
                if (comma >= 0)
                {
                    return false;
                }

                comma = i;
            }
        }

        return comma >= 0;
    }

    // Every color in a value text, whatever function it sits in: a named color or hex value, a color function, a color-mix(). The text between stays as it is.
    private string NormalizeColors(string text)
    {
        StringBuilder? sb = null;
        int copied = 0, i = 0;
        while (i < text.Length)
        {
            char ch = text[i];
            if (ch is '"' or '\'')
            {
                i++;
                while (i < text.Length && text[i] != ch)
                {
                    i += text[i] == '\\' ? 2 : 1;
                }

                i++;
                continue;
            }

            bool hex = ch == '#';
            if (!(hex || char.IsAsciiLetter(ch)) || (i > 0 && (char.IsAsciiLetterOrDigit(text[i - 1]) || text[i - 1] is '-' or '_' or '.')))
            {
                i++;
                continue;
            }

            int start = i;
            i++;
            while (i < text.Length && (char.IsAsciiLetterOrDigit(text[i]) || text[i] is '-' or '_'))
            {
                i++;
            }

            int end = i;
            if (i < text.Length && text[i] == '(')
            {
                string fn = text.Substring(start, i - start).AsciiLower();
                int close = MatchingParen(text, i);
                if (fn == "url")
                {
                    i = close + 1;
                    continue;
                }

                if (Array.IndexOf(ColorFunctions, fn) < 0)
                {
                    i++;
                    continue;
                }

                end = i = close + 1;
            }

            string candidate = text[start..end];
            ComponentValueList tokens = CssTree.ParseComponentValueList(candidate).Values;
            if (CssColor.TryParse(tokens, out _, ColorOptions))
            {
                string normalized = ColorText(tokens, candidate, true);
                if (normalized != candidate)
                {
                    sb ??= new StringBuilder();
                    sb.Append(text, copied, start - copied).Append(normalized);
                    copied = end;
                }
            }
        }

        return SpaceAfterCommas(sb is null ? text : sb.Append(text, copied, text.Length - copied).ToString());
    }

    // A function's arguments are separated by a comma and a space whatever the author wrote (CSSOM "serialize a CSS component value").
    private static string SpaceAfterCommas(string text)
    {
        if (text.IndexOf(',', StringComparison.Ordinal) < 0)
        {
            return text;
        }

        var sb = new StringBuilder(text.Length + 8);
        char quote = '\0';
        for (int i = 0; i < text.Length; i++)
        {
            char ch = text[i];
            sb.Append(ch);
            if (quote != '\0')
            {
                if (ch == '\\' && i + 1 < text.Length)
                {
                    sb.Append(text[++i]);
                }
                else if (ch == quote)
                {
                    quote = '\0';
                }
            }
            else if (ch is '"' or '\'')
            {
                quote = ch;
            }
            else if (ch == ',' && i + 1 < text.Length && text[i + 1] != ' ')
            {
                sb.Append(' ');
            }
        }

        return sb.ToString();
    }

    private static int MatchingParen(string text, int open)
    {
        int depth = 0;
        for (int i = open; i < text.Length; i++)
        {
            if (text[i] == '(')
            {
                depth++;
            }
            else if (text[i] == ')' && --depth == 0)
            {
                return i;
            }
        }

        return text.Length - 1;
    }

    // box-shadow and text-shadow as Chrome writes them: the color first (the used color when none is given), then every length (two to four for a box shadow,
    // two or three for a text shadow, the missing ones 0px), then `inset` (CSS Backgrounds 3 section 7.2, CSS Text Decoration 3 section 4.2).
    private string ShadowText(string text, bool box)
    {
        text = text.Trim();
        if (text.Length == 0 || text.Equals("none", StringComparison.OrdinalIgnoreCase))
        {
            return text;
        }

        var layers = new List<string>();
        foreach (string layer in SplitLayers(text))
        {
            string? color = null;
            bool inset = false;
            var lengths = new List<string>();
            foreach (string word in SplitSpaces(layer))
            {
                if (word.Equals("inset", StringComparison.OrdinalIgnoreCase) && box)
                {
                    inset = true;
                    continue;
                }

                ComponentValueList list = CssTree.ParseComponentValueList(word).Values;
                if (word == "0")
                {
                    lengths.Add("0px");
                }
                else if (CssQuantity.TryParse(list, QuantityKinds.Length, out CssQuantity q) && q.Calc is null)
                {
                    lengths.Add(CssUnits.FormatNumber(q.Resolve(LengthContextFor(FontSizePx))) + "px");
                }
                else if (CssColor.TryParse(list, out _, ColorOptions))
                {
                    color = ColorText(list, word, true);
                }
                else
                {
                    return text;
                }
            }

            if (lengths.Count < 2 || lengths.Count > (box ? 4 : 3))
            {
                return text;
            }

            // CSS Backgrounds 3 section 7.2: a blur radius is never negative, also when a math function gave it.
            if (lengths.Count > 2 && lengths[2].StartsWith('-'))
            {
                lengths[2] = "0px";
            }

            while (lengths.Count < (box ? 4 : 3))
            {
                lengths.Add("0px");
            }

            color ??= Display.IsRendered ? Concrete(Color).ToCss() : "currentcolor";
            layers.Add(color + " " + string.Join(' ', lengths) + (inset ? " inset" : string.Empty));
        }

        return string.Join(", ", layers);
    }

    // CSS Values 4 section 10.12: the computed lengths of a property that takes no negative value. Lengths relative to the font or the
    // viewport are absolute (section 6), and a negative one can only be what a calculation came to, which is clamped to zero.
    private string NonNegativeSizes(string text)
    {
        StringBuilder? sb = null;
        int copied = 0, depth = 0;
        for (int i = 0; i < text.Length;)
        {
            char ch = text[i];
            if (ch is ' ' or ',' or '(' or ')')
            {
                depth += ch == '(' ? 1 : ch == ')' ? -1 : 0;
                i++;
                continue;
            }

            int start = i;
            while (i < text.Length && text[i] is not (' ' or ',' or '(' or ')'))
            {
                i++;
            }

            // A function's name and what stands inside a function stay as they are.
            if (depth == 0 && (i == text.Length || text[i] != '(') && AbsoluteSize(text[start..i]) is { } size)
            {
                (sb ??= new StringBuilder()).Append(text, copied, start - copied).Append(size);
                copied = i;
            }
        }

        return sb is null ? text : sb.Append(text, copied, text.Length - copied).ToString();
    }

    // The word as a computed size of no less than zero, or null when it stays as written.
    private string? AbsoluteSize(string word)
    {
        if (word.Length < 2 || !(char.IsAsciiDigit(word[^1]) || char.IsAsciiLetter(word[^1]) || word[^1] == '%') || !(char.IsAsciiDigit(word[0]) || word[0] is '-' or '+' or '.'))
        {
            return null;
        }

        if (word[0] == '-')
        {
            if (!(char.IsAsciiDigit(word[1]) || word[1] == '.'))
            {
                return null;
            }

            return word.EndsWith('%') ? "0%" : char.IsAsciiLetter(word[^1]) ? "0px" : "0";
        }

        if (word.EndsWith("px", StringComparison.Ordinal) || !char.IsAsciiLetter(word[^1]))
        {
            return null;
        }

        return CssQuantity.TryParse(CssTree.ParseComponentValueList(word).Values, QuantityKinds.Length, out CssQuantity q) && q.Calc is null
            ? CssUnits.FormatNumber(q.Resolve(LengthContextFor(FontSizePx))) + "px"
            : null;
    }

    // CSS Images 3 and 4, computed values and serialization: the size of a radial gradient is absolute and never negative, and the shape
    // the sizes already say is left out; a conic gradient's starting angle is in degrees; an image-set resolution is in dppx.
    private string GradientSizes(string text)
    {
        text = ImageSetResolutions(text);
        for (int from = 0; (from = text.IndexOf("radial-gradient(", from, StringComparison.Ordinal)) >= 0;)
        {
            from += "radial-gradient(".Length;
            int end = from, depth = 0;
            while (end < text.Length && (depth > 0 || text[end] is not (',' or ')')))
            {
                depth += text[end] == '(' ? 1 : text[end] == ')' ? -1 : 0;
                end++;
            }

            List<string> words = SplitSpaces(text[from..end]);
            int sizes = 0;
            while (sizes < words.Count && words[sizes] is not ("at" or "in"))
            {
                sizes++;
            }

            if (!words.Take(sizes).Any(w => w.Length > 0 && (char.IsAsciiDigit(w[0]) || w[0] is '-' or '+' or '.' || w.Contains('('))))
            {
                continue;
            }

            for (int i = sizes - 1; i >= 0; i--)
            {
                if (words[i] is "circle" or "ellipse")
                {
                    words.RemoveAt(i);
                }
                else if (AbsoluteSize(words[i]) is { } size)
                {
                    words[i] = size;
                }
            }

            text = string.Concat(text.AsSpan(0, from), string.Join(' ', words), text.AsSpan(end));
        }

        for (int from = 0; (from = text.IndexOf("conic-gradient(from ", from, StringComparison.Ordinal)) >= 0;)
        {
            from += "conic-gradient(from ".Length;
            int end = from;
            while (end < text.Length && text[end] is not (' ' or ',' or ')' or '('))
            {
                end++;
            }

            if ((end == text.Length || text[end] != '(') && !text.AsSpan(from, end - from).EndsWith("deg", StringComparison.OrdinalIgnoreCase)
                && CssQuantity.TryParse(CssTree.ParseComponentValueList(text[from..end]).Values, QuantityKinds.Angle, out CssQuantity angle) && angle.Calc is null)
            {
                text = string.Concat(text.AsSpan(0, from), CssUnits.FormatNumber(angle.Resolve(LengthContextFor(FontSizePx))) + "deg", text.AsSpan(end));
            }
        }

        return text;
    }

    // CSS Images 4 section 2.4: `x` is an alias of `dppx`, which is how a computed resolution is written.
    private static string ImageSetResolutions(string text)
    {
        int set = text.IndexOf("image-set(", StringComparison.Ordinal);
        if (set < 0)
        {
            return text;
        }

        var sb = new StringBuilder(text.Length + 8);
        sb.Append(text, 0, set);
        char quote = '\0';
        for (int i = set; i < text.Length; i++)
        {
            char ch = text[i];
            if (quote != '\0')
            {
                quote = ch == quote && text[i - 1] != '\\' ? '\0' : quote;
            }
            else if (ch is '"' or '\'')
            {
                quote = ch;
            }
            else if (ch == 'x' && char.IsAsciiDigit(text[i - 1]) && (i + 1 == text.Length || text[i + 1] is ' ' or ',' or ')'))
            {
                sb.Append("dpp");
            }

            sb.Append(ch);
        }

        return sb.ToString();
    }

    // CSS Images 3 section 3.2: the centre of a radial or conic gradient computes to two offsets from the top left corner, and the
    // default centre is left out.
    private string GradientCentres(string text)
    {
        for (int from = 0; from < text.Length;)
        {
            int at = text.IndexOf("at ", from, StringComparison.Ordinal);
            if (at < 0)
            {
                break;
            }

            from = at + 3;
            if (at == 0 || text[at - 1] is not (' ' or '(') || !text.AsSpan(0, at).Contains("-gradient(", StringComparison.Ordinal))
            {
                continue;
            }

            int end = from, depth = 0;
            while (end < text.Length && (depth > 0 || text[end] is not (',' or ')')) && !(depth == 0 && text.AsSpan(end).StartsWith(" in ", StringComparison.Ordinal)))
            {
                depth += text[end] == '(' ? 1 : text[end] == ')' ? -1 : 0;
                end++;
            }

            if (Centre(SplitSpaces(text[from..end].Trim())) is not { } centre)
            {
                continue;
            }

            string head = text[..at], tail = text[end..];
            if (centre != "50% 50%")
            {
                text = head + "at " + centre + tail;
                from = head.Length + 3 + centre.Length;
            }
            else
            {
                // Nothing but the centre before the comma: the argument goes with it.
                bool alone = head.EndsWith('(');
                text = head.TrimEnd() + (alone && tail.StartsWith(", ", StringComparison.Ordinal) ? tail[2..] : alone ? tail.TrimStart() : tail);
                from = head.TrimEnd().Length;
            }
        }

        return text;
    }

    private string? Centre(List<string> words)
    {
        static bool Vertical(string w) => w.Equals("top", StringComparison.OrdinalIgnoreCase) || w.Equals("bottom", StringComparison.OrdinalIgnoreCase);
        static bool Horizontal(string w) => w.Equals("left", StringComparison.OrdinalIgnoreCase) || w.Equals("right", StringComparison.OrdinalIgnoreCase);
        string x = "center", y = "center";
        switch (words.Count)
        {
            case 1:
                (x, y) = Vertical(words[0]) ? (x, words[0]) : (words[0], y);
                break;
            case 2:
                (x, y) = Vertical(words[0]) || Horizontal(words[1]) ? (words[1], words[0]) : (words[0], words[1]);
                break;
            case 4:
                (x, y) = Vertical(words[0]) ? (words[2] + " " + words[3], words[0] + " " + words[1]) : (words[0] + " " + words[1], words[2] + " " + words[3]);
                break;
            default:
                return null;
        }

        return PositionAxisText(x, true) + " " + PositionAxisText(y, false);
    }

    // aspect-ratio always writes both terms (CSS Sizing 4 section 5.1: `<ratio>` is `<number> [ / <number> ]?`, the second defaulting to 1).
    private static string AspectRatioText(string text)
    {
        text = text.Trim();
        bool auto = text.StartsWith("auto", StringComparison.OrdinalIgnoreCase);
        string rest = auto ? text[4..].Trim() : text;
        if (rest.Length == 0)
        {
            return "auto";
        }

        string[] parts = rest.Split('/');
        if (parts.Length > 2)
        {
            return text;
        }

        return (auto ? "auto " : string.Empty) + parts[0].Trim() + " / " + (parts.Length == 2 ? parts[1].Trim() : "1");
    }

    // text-decoration-line lists its keywords in one order whatever the author wrote (CSS Text Decoration 3 section 2.1).
    private static string DecorationLineText(string text)
    {
        string[] words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length < 2)
        {
            return text;
        }

        string[] order = ["underline", "overline", "line-through", "blink"];
        return string.Join(' ', words.OrderBy(w => Array.IndexOf(order, w.AsciiLower()) is var k && k < 0 ? 99 : k));
    }

    // One component of a layer's position: a keyword is a percentage, an edge keyword with an offset is that offset from the near edge, or from 100% for
    // the far edge (CSS Backgrounds 3 section 3.6, CSS Values 4 section 10.9 for the calculation).
    private string PositionAxisText(string text, bool horizontal)
    {
        List<string> words = SplitSpaces(text.Trim());
        string near = horizontal ? "left" : "top", far = horizontal ? "right" : "bottom";
        string Offset(string word) => LengthOrPercentageText(word);
        switch (words.Count)
        {
            case 1:
                return words[0].AsciiLower() switch
                {
                    var w when w == near => "0%",
                    "center" => "50%",
                    var w when w == far => "100%",
                    _ => Offset(words[0]),
                };
            case 2 when words[0].AsciiLower() == near:
                return Offset(words[1]);
            case 2 when words[0].AsciiLower() == far:
            {
                string o = Offset(words[1]);
                if (o.EndsWith('%') && double.TryParse(o[..^1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double pct))
                {
                    return ComputedNumbers.Format(100 - pct) + "%";
                }

                return o.StartsWith('-') && o.EndsWith("px", StringComparison.Ordinal) ? "calc(100% + " + o[1..] + ")" : "calc(100% - " + o + ")";
            }

            default:
                return text.Trim();
        }
    }

    // A length in px, a percentage as written, anything else (a calculation with a percentage) as its simplified text.
    private string LengthOrPercentageText(string word)
    {
        if (word == "0")
        {
            return "0px";
        }

        ComponentValueList list = CssTree.ParseComponentValueList(word).Values;
        if (CssQuantity.TryParse(list, QuantityKinds.Length | QuantityKinds.Percentage, out CssQuantity q) && q.Calc is null)
        {
            return q.IsPercentage ? word : CssUnits.FormatNumber(q.Resolve(LengthContextFor(FontSizePx))) + "px";
        }

        return SpecifiedValueText.Serialize(list, LengthContextFor(FontSizePx));
    }

    // A single keyword, or the pair, of background-repeat: `repeat no-repeat` is `repeat-x` and `no-repeat repeat` is `repeat-y`, and equal terms are one.
    private static string RepeatText(string text)
    {
        string[] w = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (w.Length != 2)
        {
            return text.Trim();
        }

        if (w[0] == w[1])
        {
            return w[0];
        }

        return (w[0], w[1]) switch
        {
            ("repeat", "no-repeat") => "repeat-x",
            ("no-repeat", "repeat") => "repeat-y",
            _ => text.Trim(),
        };
    }

    // background-size: a lone length or percentage gets `auto` for the second term, and `auto auto` is `auto`.
    private string BackgroundSizeText(string text)
    {
        List<string> w = SplitSpaces(text.Trim());
        if (w.Count == 0 || w[0] is "cover" or "contain")
        {
            return text.Trim();
        }

        string first = w[0] == "auto" ? "auto" : LengthOrPercentageText(w[0]);
        string second = w.Count > 1 ? (w[1] == "auto" ? "auto" : LengthOrPercentageText(w[1])) : "auto";
        return first == "auto" && second == "auto" ? "auto" : first + " " + second;
    }

    // The values of one background longhand, one per image layer (a shorter list repeats, a longer one is cut: CSS Backgrounds 3 section 2.2), each in its
    // computed form.
    private List<string> BackgroundLayers(string longhand)
    {
        int n = SplitLayers(ReadLonghand(PropertyIds.BackgroundImage, "none")).Count;
        string initial = longhand switch
        {
            "background-repeat" => "repeat",
            "background-attachment" => "scroll",
            "background-origin" => "padding-box",
            "background-clip" => "border-box",
            "background-size" => "auto",
            _ => "0%",
        };
        List<string> raw = SplitLayers(ReadLonghand(longhand, initial));
        return [.. Enumerable.Range(0, n).Select(i => BackgroundLayerForm(longhand, raw[i % raw.Count]))];
    }

    private string BackgroundLayerForm(string longhand, string raw) => longhand switch
    {
        "background-repeat" => RepeatText(raw),
        "background-size" => BackgroundSizeText(raw),
        "background-position-x" => PositionAxisText(raw, true),
        "background-position-y" => PositionAxisText(raw, false),
        _ => raw,
    };

    private string BackgroundLonghandText(string longhand) => string.Join(", ", BackgroundLayers(longhand));

    private string BackgroundPositionText()
    {
        List<string> x = BackgroundLayers("background-position-x"), y = BackgroundLayers("background-position-y");
        return string.Join(", ", x.Select((v, i) => v + " " + y[i]));
    }

    // The background shorthand written in full, as Chrome does: per layer `image repeat attachment position / size origin clip`, the color in front of the last
    // layer only (CSS Backgrounds 3 section 2.1: the color belongs to the final layer).
    private string SerializeBackgroundComputed()
    {
        List<string> images = SplitLayers(GetComputedValue(PropertyIds.BackgroundImage));
        List<string> repeat = BackgroundLayers("background-repeat"), attachment = BackgroundLayers("background-attachment"), size = BackgroundLayers("background-size"),
            origin = BackgroundLayers("background-origin"), clip = BackgroundLayers("background-clip"), x = BackgroundLayers("background-position-x"),
            y = BackgroundLayers("background-position-y");
        var layers = new List<string>();
        for (int i = 0; i < images.Count; i++)
        {
            string layer = images[i] + " " + repeat[i] + " " + attachment[i] + " " + x[i] + " " + y[i] + " / " + size[i] + " " + origin[i] + " " + clip[i];
            layers.Add(i == images.Count - 1 ? GetComputedValue(PropertyIds.BackgroundColor) + " " + layer : layer);
        }

        return string.Join(", ", layers);
    }
}

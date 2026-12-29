using System.Globalization;
using System.Text;
using OneRender.Style;
using OneRender.Tree;

namespace OneRender.Animation.Smil;

internal enum SmilType : byte
{
    /// <summary>Numbers and lengths, alone or in lists, and every other list of numbers with units.</summary>
    Numbers,
    Color,
    Path,
    Transform,

    /// <summary>Keywords, booleans, references: the value changes in steps.</summary>
    Discrete,
}

/// <summary>
/// One value of an animation in the form it can be added and interpolated in: numbers with the text between them. A value without
/// numbers is a plain string.
/// </summary>
internal sealed class SmilValue
{
    public required string Text { get; init; }

    public double[]? Numbers { get; init; }

    /// <summary>For numbers: the unit of each. For a path: the command letters. For a transform: its name.</summary>
    public string[]? Units { get; init; }

    public SmilType Type { get; init; }

    /// <summary>For a path: which commands are written relative. <see cref="Numbers"/> are absolute for every command.</summary>
    public bool[]? Relative { get; init; }

    public static SmilValue Keyword(string text) => new() { Text = text, Type = SmilType.Discrete };
}

/// <summary>Parsing, arithmetic and writing of animation values (SVG Animations 2, "values, interpolation, addition").</summary>
internal static class SmilValueMath
{
    // More numbers than this in one value and it is only ever stepped to.
    private const int MaxNumbers = 8192;

    public static SmilValue Numbers(double[] numbers, string[] units) =>
        new() { Numbers = numbers, Units = units, Type = SmilType.Numbers, Text = Join(numbers, units) };

    public static SmilValue Color(double r, double g, double b, double a) =>
        new() { Numbers = [r, g, b, a], Type = SmilType.Color, Text = SvgSerializer.Rgb(new ColorValue(Channel(r), Channel(g), Channel(b), (float)Math.Clamp(a, 0, 1))) };

    private static float Channel(double v) => (float)(Math.Clamp(v, 0, 255) / 255);

    // Numbers are absolute; a command marked relative is written as the offsets from where the one before it ended.
    public static SmilValue Path(double[] numbers, string[] letters, bool[] relative)
    {
        var sb = new StringBuilder();
        int at = 0;
        double x = 0, y = 0, startX = 0, startY = 0;
        for (int c = 0; c < letters.Length; c++)
        {
            char letter = letters[c][0];
            if (sb.Length > 0)
            {
                sb.Append(' ');
            }

            sb.Append(relative[c] ? char.ToLowerInvariant(letter) : letter);
            int count = Math.Min(Arguments(letter), numbers.Length - at);
            double endX = x, endY = y;
            for (int k = 0; k < count; k++)
            {
                double v = numbers[at + k], origin = 0;
                if (letter == 'A' && k is 3 or 4)
                {
                    v = v >= 0.5 ? 1 : 0; // the arc flags are zero or one
                }

                bool isX = letter == 'H' || (letter == 'A' ? k == 5 : letter != 'V' && k % 2 == 0);
                bool isY = letter == 'V' || (letter == 'A' ? k == 6 : letter != 'H' && k % 2 == 1);
                if (relative[c])
                {
                    origin = isX ? x : isY ? y : 0;
                }

                // The last pair (or the one number of h and v) is where the command ends.
                if (isX && k >= count - 2)
                {
                    endX = v;
                }
                else if (isY && k >= count - 2)
                {
                    endY = v;
                }

                // More places than other values get: the computed value rounds to six significant digits.
                sb.Append(' ').Append(double.IsFinite(v - origin) ? (v - origin).ToString("0.########", CultureInfo.InvariantCulture) : "0");
            }

            at += count;
            (x, y) = letter == 'Z' ? (startX, startY) : (endX, endY);
            if (letter == 'M')
            {
                (startX, startY) = (x, y);
            }
        }

        return new SmilValue { Numbers = numbers, Units = letters, Relative = relative, Type = SmilType.Path, Text = sb.ToString() };
    }

    private static int Arguments(char letter) => letter switch
    {
        'M' or 'L' or 'T' => 2,
        'H' or 'V' => 1,
        'C' => 6,
        'S' or 'Q' => 4,
        'A' => 7,
        _ => 0,
    };

    public static SmilValue Transform(string kind, double[] numbers)
    {
        var sb = new StringBuilder(kind).Append('(');
        for (int i = 0; i < numbers.Length; i++)
        {
            if (i > 0)
            {
                sb.Append(' ');
            }

            sb.Append(Format(numbers[i]));
        }

        return new SmilValue { Numbers = numbers, Units = [kind], Type = SmilType.Transform, Text = sb.Append(')').ToString() };
    }

    public static string Format(double v) => CssText.Number(double.IsFinite(v) ? v : 0);

    private static string Join(double[] numbers, string[] units)
    {
        var sb = new StringBuilder();
        for (int i = 0; i < numbers.Length; i++)
        {
            if (i > 0)
            {
                sb.Append(' ');
            }

            sb.Append(Format(numbers[i])).Append(units[i]);
        }

        return sb.ToString();
    }

    /// <summary>The numbers of a list separated by white space or commas, each with its unit; false when an item is not a number.</summary>
    public static bool TryNumbers(string text, out double[] numbers, out string[] units)
    {
        numbers = [];
        units = [];
        if (text.Length > SmilSyntax.MaxText)
        {
            return false;
        }

        var n = new List<double>();
        var u = new List<string>();
        int i = 0;
        while (true)
        {
            while (i < text.Length && (char.IsWhiteSpace(text[i]) || text[i] == ','))
            {
                i++;
            }

            if (i >= text.Length)
            {
                break;
            }

            if (n.Count >= MaxNumbers || !TryNumberAt(text, ref i, out double value))
            {
                return false;
            }

            int start = i;
            if (i < text.Length && text[i] == '%')
            {
                i++;
            }
            else
            {
                while (i < text.Length && char.IsAsciiLetter(text[i]))
                {
                    i++;
                }
            }

            string unit = i == start ? string.Empty : text[start..i].ToLowerInvariant();
            if (unit is not ("" or "%" or "px" or "em" or "ex" or "in" or "cm" or "mm" or "pt" or "pc" or "q" or "rem" or "deg" or "rad" or "grad" or "turn"))
            {
                return false;
            }

            n.Add(value);
            u.Add(unit);
        }

        numbers = [.. n];
        units = [.. u];
        return numbers.Length > 0;
    }

    // A number as SVG writes one, which may end where the next begins: "1-2" and ".5.5" are two numbers.
    private static bool TryNumberAt(string s, ref int i, out double value)
    {
        int start = i;
        if (i < s.Length && s[i] is '+' or '-')
        {
            i++;
        }

        while (i < s.Length && char.IsAsciiDigit(s[i]))
        {
            i++;
        }

        if (i < s.Length && s[i] == '.')
        {
            i++;
            while (i < s.Length && char.IsAsciiDigit(s[i]))
            {
                i++;
            }
        }

        if (i + 1 < s.Length && s[i] is 'e' or 'E' && (char.IsAsciiDigit(s[i + 1]) || (s[i + 1] is '+' or '-' && i + 2 < s.Length && char.IsAsciiDigit(s[i + 2]))))
        {
            i += 2;
            while (i < s.Length && char.IsAsciiDigit(s[i]))
            {
                i++;
            }
        }

        return double.TryParse(s.AsSpan(start, i - start), NumberStyles.Float, CultureInfo.InvariantCulture, out value) && double.IsFinite(value);
    }

    /// <summary>True when the two can be mixed number by number.</summary>
    public static bool Matches(SmilValue a, SmilValue b)
    {
        if (a.Numbers is null || b.Numbers is null || a.Type != b.Type || a.Numbers.Length != b.Numbers.Length)
        {
            return false;
        }

        if (a.Type == SmilType.Color)
        {
            return true;
        }

        // A zero with no unit takes the other's.
        for (int i = 0; i < a.Units!.Length; i++)
        {
            if (a.Units[i] != b.Units![i] && !(a.Type == SmilType.Numbers && Unitless(a, b, i)))
            {
                return false;
            }
        }

        return true;
    }

    private static bool Unitless(SmilValue a, SmilValue b, int i) =>
        (a.Units![i] is "" or "px" && b.Units![i] is "" or "px") || (a.Numbers![i] == 0 && a.Units[i].Length == 0) || (b.Numbers![i] == 0 && b.Units![i].Length == 0);

    /// <summary>a * x + b * y; the two must <see cref="Matches"/>.</summary>
    public static SmilValue Combine(SmilValue a, double x, SmilValue b, double y)
    {
        double[] p = a.Numbers!, q = b.Numbers!;
        var r = new double[p.Length];
        for (int i = 0; i < r.Length; i++)
        {
            r[i] = (p[i] * x) + (q[i] * y);
        }

        switch (a.Type)
        {
            case SmilType.Color:
                return Color(r[0], r[1], r[2], r[3]);
            case SmilType.Path:
                return Path(r, a.Units!, b.Relative!);
            case SmilType.Transform:
                return Transform(a.Units![0], r);
            default:
                var units = new string[r.Length];
                for (int i = 0; i < r.Length; i++)
                {
                    // A number and a length in px mix; the unit is that of the value the result is nearer to.
                    units[i] = x > y ? a.Units![i] : y > x ? b.Units![i] : a.Units![i].Length > 0 ? a.Units[i] : b.Units![i];
                }

                return Numbers(r, units);
        }
    }

    /// <summary>The value a paced animation travels between two values (SMIL Animation 3.3.4).</summary>
    public static double Distance(SmilValue a, SmilValue b)
    {
        if (!Matches(a, b))
        {
            return 0;
        }

        // A rotation is paced by its angle, a colour by its three channels.
        int count = a.Type == SmilType.Color ? 3 : a.Type == SmilType.Transform && a.Units![0] == "rotate" ? 1 : a.Numbers!.Length;
        double sum = 0;
        for (int i = 0; i < count; i++)
        {
            double d = b.Numbers![i] - a.Numbers![i];
            sum += d * d;
        }

        return Math.Sqrt(sum);
    }
}

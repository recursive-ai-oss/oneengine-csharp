using System;
using System.Globalization;

namespace RecursiveAI.OneHtml.Css;

// dynamic-range-limit and dynamic-range-limit-mix() (CSS Color HDR 1 section 3): a value is how much of standard, constrained and
// no-limit it holds, in percent.
internal readonly record struct DynamicRangeLimit(double Standard, double Constrained, double NoLimit)
{
    // Bounds on what a mix written by a page may hold: nesting and the number of parameters over all levels.
    private const int MaxDepth = 16;
    private const int MaxItems = 256;

    public const string Initial = "no-limit";

    public static bool TryParse(ComponentValueList value, out DynamicRangeLimit limit)
    {
        limit = default;
        int items = 0;
        ComponentValue only = default;
        int n = 0;
        foreach (ComponentValue c in value)
        {
            if (!c.IsWhitespace)
            {
                only = c;
                n++;
            }
        }

        return n == 1 && TryValue(only, 0, ref items, out limit);
    }

    public static bool TryParse(string text, out DynamicRangeLimit limit) => TryParse(CssTree.ParseComponentValueList(text).Values, out limit);

    private static bool TryValue(ComponentValue c, int depth, ref int items, out DynamicRangeLimit limit)
    {
        limit = default;
        if (c.Kind == ComponentValueKind.Token)
        {
            if (c.Token.Kind != CssTokenKind.Ident)
            {
                return false;
            }

            string word = c.Token.Value;
            limit = word.Equals("standard", StringComparison.OrdinalIgnoreCase) ? new(100, 0, 0)
                : word.Equals("constrained", StringComparison.OrdinalIgnoreCase) ? new(0, 100, 0)
                : word.Equals("no-limit", StringComparison.OrdinalIgnoreCase) ? new(0, 0, 100) : default;
            return limit != default;
        }

        if (depth >= MaxDepth || !c.IsFunctionNamed("dynamic-range-limit-mix"))
        {
            return false;
        }

        double standard = 0, constrained = 0, noLimit = 0, total = 0;
        DynamicRangeLimit part = default;
        double percentage = -1;
        bool haveValue = false;
        int count = 0;
        foreach (ComponentValue child in c.Children)
        {
            if (child.IsWhitespace)
            {
                continue;
            }

            if (child.Kind == ComponentValueKind.Token && child.Token.Kind == CssTokenKind.Comma)
            {
                if (!haveValue || percentage < 0)
                {
                    return false;
                }

                Take();
                continue;
            }

            if (TryPercentage(child, out double p))
            {
                if (percentage >= 0)
                {
                    return false;
                }

                percentage = p;
            }
            else if (haveValue || ++items > MaxItems || !TryValue(child, depth + 1, ref items, out part))
            {
                return false;
            }
            else
            {
                haveValue = true;
            }
        }

        if (!haveValue || percentage < 0)
        {
            return false;
        }

        Take();
        // web-platform-tests has a mix of one value as invalid; percentages that are all zero mix nothing.
        if (count < 2 || !(total > 0))
        {
            return false;
        }

        limit = new(standard / total, constrained / total, noLimit / total);
        return true;

        void Take()
        {
            standard += part.Standard * percentage;
            constrained += part.Constrained * percentage;
            noLimit += part.NoLimit * percentage;
            total += percentage;
            count++;
            haveValue = false;
            percentage = -1;
        }
    }

    // <percentage [0,100]>; a math function is computed and clamped to the range.
    private static bool TryPercentage(ComponentValue c, out double percentage)
    {
        percentage = -1;
        bool math = c.IsFunctionNamed("calc") || c.IsFunctionNamed("min") || c.IsFunctionNamed("max") || c.IsFunctionNamed("clamp");
        if (!math && !(c.Kind == ComponentValueKind.Token && c.Token.Kind == CssTokenKind.Percentage))
        {
            return false;
        }

        ReadOnlySpan<char> text = math
            ? SpecifiedValueText.Serialize(CssTree.ParseComponentValueList(c.Raw.ToString()).Values, computed: LengthContext.Default)
            : c.Raw;
        if (math && text.StartsWith("calc(", StringComparison.Ordinal) && text.EndsWith(")"))
        {
            text = text[5..^1];
        }

        if (text.Length < 2 || text[^1] != '%' || !double.TryParse(text[..^1], NumberStyles.Float, CultureInfo.InvariantCulture, out double p))
        {
            return false;
        }

        if (!math && !(p is >= 0 and <= 100))
        {
            return false;
        }

        percentage = Math.Clamp(p, 0, 100);
        return true;
    }

    /// <summary>The value part way from this one to <paramref name="to"/>: the mix of the two by <paramref name="t"/>.</summary>
    public DynamicRangeLimit Mix(DynamicRangeLimit to, double t)
    {
        t = Math.Clamp(t, 0, 1);
        return new(Standard + ((to.Standard - Standard) * t), Constrained + ((to.Constrained - Constrained) * t), NoLimit + ((to.NoLimit - NoLimit) * t));
    }

    // Section 3.3: one value alone is its keyword, else a mix of those present, in this order.
    public override string ToString()
    {
        string s = Number(Standard), c = Number(Constrained), n = Number(NoLimit);
        if (s == "100")
        {
            return "standard";
        }

        if (c == "100")
        {
            return "constrained";
        }

        if (n == "100")
        {
            return "no-limit";
        }

        string parts = string.Empty;
        Add("standard", s);
        Add("constrained", c);
        Add("no-limit", n);
        return "dynamic-range-limit-mix(" + parts + ")";

        void Add(string word, string percentage)
        {
            if (percentage != "0")
            {
                parts += (parts.Length == 0 ? string.Empty : ", ") + word + " " + percentage + "%";
            }
        }
    }

    private static string Number(double v) => v.ToString("0.####", CultureInfo.InvariantCulture);
}

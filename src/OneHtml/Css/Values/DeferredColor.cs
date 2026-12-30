using System.Collections.Generic;
using System.Text;

namespace RecursiveAI.OneHtml.Css;

/// <summary>
/// A <c>color-mix()</c>, relative color or <c>contrast-color()</c> that depends on an unknown <c>currentcolor</c> (CSS Color 5 sections 10.1 and 10.2): where it is
/// written, to parse again with the element's color, and its computed serialization (sections 11.1 and 11.3).
/// </summary>
internal sealed class DeferredColor(TokenRange source, int index, ColorParseOptions written, string css)
{
    // Taken now: the options it was parsed with may go on to serve another element.
    private readonly bool _darkScheme = written.DarkScheme;
    private readonly LengthContext _lengths = written.LengthContext;

    public string Css => css;

    public CssColor Evaluate(CssColor current)
    {
        LengthContext lengths = _lengths;
        var options = new ColorParseOptions { DarkScheme = _darkScheme, CurrentColor = current, Lengths = () => lengths };
        // The same tokens parsed once already, so this cannot fail; only the value of currentcolor differs.
        return CssColorParser.TryParseAt(source, index, options, 0, out CssColor color, out _) ? color : CssColor.Transparent;
    }

    // A color argument as it appears in a computed value: absolute, the keyword, or a function that still depends on it.
    internal static string Argument(CssColor c) => c.DependsOnCurrentColor ? c.ToCss() : ComputedStyle.Concrete(c).ToCss();

    public static string Contrast(CssColor argument) => "contrast-color(" + Argument(argument) + ")";

    public static string Mix(ColorSpace space, int hueMethod, CssColor[] colors, double?[] percents)
    {
        var sb = new StringBuilder("color-mix(");
        if (space != ColorSpace.Oklab)
        {
            sb.Append("in ").Append(ColorMath.SpaceName(space));
            if (hueMethod != 0)
            {
                sb.Append(hueMethod == 1 ? " longer hue" : hueMethod == 2 ? " increasing hue" : " decreasing hue");
            }

            sb.Append(", ");
        }

        // Percentages are left out when leaving them out means the same mix (section 11.1).
        double sum = 0;
        int omitted = 0;
        foreach (double? p in percents)
        {
            sum += p ?? 0;
            omitted += p is null ? 1 : 0;
        }

        double share = omitted == 0 ? 0 : System.Math.Max(0, 100 - sum) / omitted;
        double even = 100.0 / colors.Length;
        double first = percents[0] ?? share;
        bool equal = true;
        foreach (double? p in percents)
        {
            equal &= (p ?? share) == first || System.Math.Abs((p ?? share) - first) <= 5e-7;
        }

        bool implied = equal && (System.Math.Abs(first - even) <= 5e-7 || first > even);
        for (int i = 0; i < colors.Length; i++)
        {
            sb.Append(i > 0 ? ", " : string.Empty).Append(Argument(colors[i]));
            if (!implied)
            {
                sb.Append(' ').Append(ComputedNumbers.Format(percents[i] ?? share)).Append('%');
            }
        }

        return sb.Append(')').ToString();
    }

    // `inner` holds the arguments of a relative color that has parsed: "from", the origin, for color() the space, then the channels and alpha.
    public static string Relative(TokenRange inner, string function, CssColor origin)
    {
        string name = function switch { "rgba" => "rgb", "hsla" => "hsl", _ => function };
        var sb = new StringBuilder(name).Append("(from ").Append(Argument(origin));
        int seen = 0;
        for (int i = inner.SkipWs(inner.From); i < inner.To; i = inner.SkipWs(inner.Next(i)))
        {
            // "from" and the origin are written above.
            if (seen++ < 2)
            {
                continue;
            }

            sb.Append(' ').Append(Channel(inner, i, isSpace: name == "color" && seen == 3));
        }

        return sb.Append(')').ToString();
    }

    internal static string Channel(TokenRange r, int i, bool isSpace)
    {
        switch (r.Kind(i))
        {
            case CssTokenKind.Ident:
            {
                string id = r.IdentString(i).AsciiLower();
                return isSpace && id == "xyz" ? "xyz-d65" : id;
            }

            case CssTokenKind.Number:
                return ColorSerializer.Num(r.Number(i));
            case CssTokenKind.Percentage:
                return ColorSerializer.Num(r.Number(i)) + "%";
            case CssTokenKind.Function when SpecifiedValueText.TryMath(r, i, out string? math):
                return math!;
        }

        if (CssQuantity.TryParse(r, i, QuantityKinds.Angle, null, out CssQuantity angle, out _) && angle.Calc is null)
        {
            return ColorSerializer.Num(angle.Value * CssUnits.GetCanonicalFactor(angle.Unit)) + "deg";
        }

        // The alpha separator, and math over channel keywords, are written as they stand.
        int end = r.Tree.Tokens[r.Next(i) - 1].End;
        return r.Tree.Text[r.Tree.Tokens[i].Start..end];
    }
}

using System.Text;
using OneRender.Style;
using RecursiveAI.OneHtml.Css;

namespace OneRender.Animation;

// CSS Values 5 "Interpolating calc-size()" and the interpolate-size property: a sizing keyword and a calc-size() animate as a calc-size() over the
// basis they share, with the two calculations weighted.
internal static partial class PropertyAnimator
{
    private enum SizeSide : byte
    {
        Length,
        Keyword,
        CalcSize,
        Other,
    }

    private static bool IsSizingProperty(PropertyId id) => id is PropertyId.Width or PropertyId.Height or PropertyId.MinWidth or PropertyId.MinHeight
        or PropertyId.MaxWidth or PropertyId.MaxHeight or PropertyId.FlexBasis;

    private static SizeSide SideOf(Length l) => l.Kind switch
    {
        LengthKind.Px or LengthKind.Percent or LengthKind.Calc => SizeSide.Length,
        LengthKind.Auto or LengthKind.MinContent or LengthKind.MaxContent or LengthKind.FitContent or LengthKind.Stretch => SizeSide.Keyword,
        LengthKind.CalcSize => SizeSide.CalcSize,
        _ => SizeSide.Other,
    };

    /// <summary>True when the pair animates as a <c>calc-size()</c>. A keyword meets a plain length only under <c>interpolate-size: allow-keywords</c>.</summary>
    private static bool CalcSizePair(Length a, Length b, bool allowKeywords)
    {
        SizeSide sa = SideOf(a), sb = SideOf(b);
        if (sa == SizeSide.Other || sb == SizeSide.Other)
        {
            return false;
        }

        if (sa != SizeSide.CalcSize && sb != SizeSide.CalcSize)
        {
            return allowKeywords && sa != sb;
        }

        return Prepare(a) is { } x && Prepare(b) is { } y && (x.Basis is null || y.Basis is null || x.Basis == y.Basis);
    }

    // CSS Sizing 4 section 7.2.1 "prepare for interpolation". The basis is null for any, or else a sizing keyword or 100%.
    private static (Length? Basis, string Calculation)? Prepare(Length l)
    {
        switch (SideOf(l))
        {
            case SizeSide.Keyword:
                return (l, "size");
            case SizeSide.Length:
                return (null, UnzoomedCss(l));
        }

        // A basis that is a calc-size() is taken apart: each inner calculation takes the place of size in the one around it.
        CalcSizeValue value = l.CalcSize!;
        string calculation = value.Expression;
        while (!value.Any && value.Basis.CalcSize is { } inner)
        {
            if (Substitute(calculation, inner.Expression) is not { } substituted)
            {
                return null;
            }

            calculation = substituted;
            value = inner;
        }

        Length? basis = value.Any ? null : value.Basis;
        if (basis is { } length && SideOf(length) == SizeSide.Length)
        {
            // A length takes the place of size; one with a percentage leaves the basis 100% and becomes a fraction of size.
            string css = UnzoomedCss(length);
            basis = length.IsPercentage ? Length.FromPercent(100) : null;
            if (Substitute(calculation, length.IsPercentage ? DePercentify(css) : css) is not { } substituted)
            {
                return null;
            }

            calculation = substituted;
        }

        return CalcSizeText.Simplify(calculation, value.Context, allowSize: true) is { } simplified ? (basis, simplified) : null;
    }

    // Null past the length limit, as for a var() that expands too far (CSS Variables 1 section 3.3).
    private static string? Substitute(string calculation, string value)
    {
        int sizes = 0;
        string marked = ReplaceSize(calculation, "\u0001");
        foreach (char c in marked)
        {
            sizes += c == '\u0001' ? 1 : 0;
        }

        return marked.Length + ((long)sizes * (value.Length + 1)) > CalcSizeText.MaxLength
            ? null
            : marked.Replace("\u0001", "(" + value + ")", System.StringComparison.Ordinal);
    }

    // Each percentage N% becomes (size * N/100).
    private static string DePercentify(string calculation)
    {
        var sb = new StringBuilder(calculation.Length + 16);
        int copied = 0;
        for (int at = 0; at < calculation.Length; at++)
        {
            if (calculation[at] != '%')
            {
                continue;
            }

            int from = at;
            while (from > copied && (char.IsAsciiDigit(calculation[from - 1]) || calculation[from - 1] is '.' or '-'))
            {
                from--;
            }

            if (double.TryParse(calculation.AsSpan(from, at - from), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double percent))
            {
                sb.Append(calculation, copied, from - copied).Append("(size * ").Append(CssText.Number(percent / 100)).Append(')');
                copied = at + 1;
            }
        }

        return sb.Append(calculation, copied, calculation.Length - copied).ToString();
    }

    private static string ReplaceSize(string expression, string with)
    {
        var sb = new StringBuilder(expression.Length);
        for (int i = 0; i < expression.Length;)
        {
            int end = i;
            while (end < expression.Length && (char.IsAsciiLetter(expression[end]) || expression[end] is '-' or '_'))
            {
                end++;
            }

            if (end == i)
            {
                sb.Append(expression[i++]);
                continue;
            }

            bool size = end - i == 4 && string.Compare(expression, i, "size", 0, 4, System.StringComparison.OrdinalIgnoreCase) == 0
                && (i == 0 || !char.IsAsciiDigit(expression[i - 1]));
            if (size)
            {
                sb.Append(with);
            }
            else
            {
                sb.Append(expression, i, end - i);
            }

            i = end;
        }

        return sb.ToString();
    }

    /// <summary>The <c>calc-size()</c> of <paramref name="a"/> times <paramref name="wa"/> plus <paramref name="b"/> times <paramref name="wb"/>.</summary>
    private static Length CombineCalcSize(Length a, double wa, Length b, double wb)
    {
        if (Prepare(a) is not { } x || Prepare(b) is not { } y)
        {
            return wa > wb ? a : b;
        }

        CalcSizeValue? written = b.CalcSize ?? a.CalcSize;
        Length? basis = x.Basis ?? y.Basis;
        LengthContext context = written is null ? LengthContext.Default : written.Context;
        string sum = "(" + x.Calculation + ") * " + CssText.Number(wa) + " + (" + y.Calculation + ") * " + CssText.Number(wb);

        // Each effect stacked on another adds its calculation to the sum, so the length is bounded here as in a substitution.
        if (sum.Length > CalcSizeText.MaxLength || CalcSizeText.Simplify(sum, context, allowSize: true) is not { } simplified)
        {
            return wa > wb ? a : b;
        }

        var value = new CalcSizeValue(basis ?? Length.Auto, basis is null, simplified, in context, written?.Zoom ?? AnimZoom);
        return value.TryEval(0, 0, out _) ? new Length(value) : wa > wb ? a : b;
    }
}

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

        return BasisOf(a) is not { } x || BasisOf(b) is not { } y || x == y;
    }

    // The keyword or calc-size() a side is measured over; null when it has none, as a length or the basis any.
    private static Length? BasisOf(Length l)
    {
        if (SideOf(l) == SizeSide.Keyword)
        {
            return l;
        }

        return l.CalcSize is { Any: false } value && SideOf(value.Basis) != SizeSide.Length ? value.Basis : null;
    }

    // The calculation of a side over that basis.
    private static string CalculationOf(Length l)
    {
        if (SideOf(l) == SizeSide.Keyword)
        {
            return "size";
        }

        if (l.CalcSize is not { } value)
        {
            return UnzoomedCss(l);
        }

        // A basis that is a length takes the place of size in the calculation.
        return !value.Any && SideOf(value.Basis) == SizeSide.Length ? ReplaceSize(value.Expression, "(" + UnzoomedCss(value.Basis) + ")") : value.Expression;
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
        CalcSizeValue? written = b.CalcSize ?? a.CalcSize;
        Length? basis = BasisOf(a) ?? BasisOf(b);
        string first = Weighted(CalculationOf(a), wa), second = Weighted(CalculationOf(b), wb);

        // A constant is written before a term in size (CSS Values 4 section 10.13 "Serialization").
        if (first.StartsWith("size", System.StringComparison.Ordinal) && IsPx(second, out _))
        {
            (first, second) = (second, first);
        }

        string sum = first.Length == 0 ? second : second.Length == 0 ? first : first + " + " + second;
        LengthContext context = written is null ? LengthContext.Default : written.Context;
        var value = new CalcSizeValue(basis ?? Length.Auto, basis is null, sum.Length == 0 ? "0px" : sum, in context, written?.Zoom ?? AnimZoom);
        return value.TryEval(0, 0, out _) ? new Length(value) : wa > wb ? a : b;
    }

    // Empty for a term that adds nothing.
    private static string Weighted(string calculation, double weight)
    {
        if (weight == 0)
        {
            return string.Empty;
        }

        if (IsPx(calculation, out double px))
        {
            return CssText.Px(px * weight);
        }

        if (weight == 1)
        {
            return calculation;
        }

        return (calculation == "size" ? calculation : "(" + calculation + ")") + " * " + CssText.Number(weight);
    }

    private static bool IsPx(string text, out double px)
    {
        px = 0;
        return text.EndsWith("px", System.StringComparison.Ordinal)
            && double.TryParse(text.AsSpan(0, text.Length - 2), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out px);
    }
}

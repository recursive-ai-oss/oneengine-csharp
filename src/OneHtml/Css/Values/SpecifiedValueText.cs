using System;
using System.Text;

namespace RecursiveAI.OneHtml.Css;

/// <summary>
/// Serializes a specified value with its math functions simplified (CSS Values 4 section 10.10 and 10.13): <c>calc(1px + 2PX)</c> is
/// <c>calc(3px)</c>, <c>calc(10px + 2em)</c> keeps its terms, a function that does not parse is left as written. Everything outside a math
/// function is copied from the source unchanged.
/// </summary>
public static class SpecifiedValueText
{
    /// <summary>The value as text with each <c>calc()</c> and math function (<c>min()</c>, <c>max()</c>, <c>clamp()</c>, ...) simplified, at any depth.</summary>
    /// <param name="value">The component values of a declaration's value, without <c>!important</c>.</param>
    /// <returns>The text, trimmed of leading and trailing whitespace.</returns>
    public static string Serialize(ComponentValueList value) => Serialize(value, computed: null);

    /// <summary>
    /// The canonical text of a declaration's value (CSSOM section 6.7.2): math functions simplified as above, the components in the order of
    /// the property's grammar, omitted defaults left out, and colours, basic shapes, paths and image sets in their serialized forms. A value
    /// with a substitution function such as <c>var()</c> only has its math functions simplified.
    /// </summary>
    /// <param name="property">The property's name in lower case, longhand or shorthand, aliases resolved.</param>
    /// <param name="value">The component values of a declaration's value that is valid for the property, without <c>!important</c>.</param>
    /// <returns>The text, trimmed of leading and trailing whitespace.</returns>
    public static string Serialize(string property, ComponentValueList value)
    {
        ArgumentNullException.ThrowIfNull(property);
        EndOfInput.Close(ref value);

        if (UrlModifiers.Reorder(TokenRange.Of(value).Trim()) is { } ordered)
        {
            value = CssTree.ParseComponentValueList(ordered).Values;
        }

        // A percentage of a length may resolve against a negative value, so which of two is smaller is not known until it does (CSS Values 4
        // §10.10); where a percentage is a number, as for the opacities, it folds.
        string text = Serialize(value, computed: null, keepPercentLists: !property.EndsWith("opacity", StringComparison.Ordinal) && property != "shape-image-threshold");
        if (text.Length == 0 || property.StartsWith("--", StringComparison.Ordinal))
        {
            return text;
        }

        if (text.Contains("random(", StringComparison.OrdinalIgnoreCase))
        {
            text = RandomFunction.Canonical(property, text);
        }

        return CanonicalValueText.Apply(property, text);
    }

    // A computed value is asked for with the element's length context, so its relative lengths are written in px. It also writes a math function that folded
    // to one number as that number (CSS Values 4 section 10.13): `min(40%, 0%)` is `0%`, where the specified value stays `calc(0%)`.
    internal static string Serialize(ComponentValueList value, LengthContext? computed, bool keepPercentLists = false)
    {
        TokenRange r = TokenRange.Of(value).Trim();
        if (r.IsEmpty)
        {
            return string.Empty;
        }

        string text = r.Tree.Text;
        var sb = new StringBuilder();
        int copied = r.Tree.Tokens[r.From].Start;
        int i = r.From;
        while (i < r.To)
        {
            if (r.Kind(i) == CssTokenKind.Function && (CalcParser.IsMathFunctionName(r.Name(i, out _)) ? TryMath(r, i, out string? simplified, computed, keepPercentLists)
                : computed is null && r.IsFunction(i, "calc-size") && CalcSizeText.TrySpecified(r, i, out simplified)))
            {
                int next = r.Next(i);
                sb.Append(text, copied, r.Tree.Tokens[i].Start - copied).Append(simplified);
                copied = r.Tree.Tokens[next - 1].End;
                i = next;
                continue;
            }

            // A calc-size() that does not parse is left whole: trying each calc-size() nested in it again would take quadratic time.
            i = computed is null && r.Kind(i) == CssTokenKind.Function && r.IsFunction(i, "calc-size") ? r.Next(i) : i + 1;
        }

        int end = r.Tree.Tokens[r.To - 1].End;
        sb.Append(text, copied, end - copied);
        return sb.ToString();
    }

    /// <summary>
    /// A computed <c>palette-mix()</c> with each math function written as the percentage it comes to, clamped to 0% to 100% with NaN
    /// as zero (CSS Values 4 section 10.9, CSS Fonts 4 section 9.2); null when one of them is not a percentage.
    /// </summary>
    internal static string? PaletteMix(ComponentValueList value, LengthContext computed)
    {
        TokenRange r = TokenRange.Of(value).Trim();
        if (r.IsEmpty)
        {
            return null;
        }

        string text = r.Tree.Text;
        var sb = new StringBuilder();
        int copied = r.Tree.Tokens[r.From].Start;
        int i = r.From;
        while (i < r.To)
        {
            if (r.Kind(i) != CssTokenKind.Function || !CalcParser.IsMathFunctionName(r.Name(i, out _)))
            {
                i++;
                continue;
            }

            if (r.Close(i) >= r.To || !CalcParser.TryParse(r, i, null, out CalcParser.Result result, computed)
                || !result.IsConstant || result.Unit != CssUnit.Percent)
            {
                return null;
            }

            double percent = double.IsNaN(result.Value) ? 0 : Math.Clamp(result.Value, 0, 100);
            int next = r.Next(i);
            sb.Append(text, copied, r.Tree.Tokens[i].Start - copied).Append(CssUnits.FormatNumber(percent)).Append('%');
            copied = r.Tree.Tokens[next - 1].End;
            i = next;
        }

        return sb.Append(text, copied, r.Tree.Tokens[r.To - 1].End - copied).ToString();
    }

    /// <summary>The simplified text of the math function at token <paramref name="i"/>, or false when it does not parse.</summary>
    internal static bool TryMath(TokenRange r, int i, out string? text, LengthContext? computed = null, bool keepPercentLists = false)
    {
        text = null;
        if (r.Close(i) >= r.To || !CalcParser.TryParse(r, i, null, out CalcParser.Result res, computed, keepPercentLists, computed is null ? CalcKeywords.TreeCounting : CalcKeywords.None))
        {
            return false;
        }

        // A specified random() keeps its own text unless it comes to one value.
        if (computed is null && !res.IsConstant && r.IsFunction(i, "random"))
        {
            return false;
        }

        // CSS Values 4 section 10.9: NaN does not leave a top-level calculation of a computed value.
        if (computed is not null && res.IsConstant && double.IsNaN(res.Value))
        {
            res = res with { Value = 0 };
        }

        // Seconds and other scaled units leave binary noise behind a subtraction: 0.6 - 0.5 is 0.1.
        double value = res.IsConstant && computed is null && Math.Abs(res.Value - Math.Round(res.Value, 10)) < 1e-15 * Math.Max(1, Math.Abs(res.Value))
            ? Math.Round(res.Value, 10)
            : res.Value;
        CssQuantity q = res.IsConstant ? new CssQuantity(value, res.Unit, null, !(computed is not null && double.IsFinite(res.Value))) : new CssQuantity(0, CssUnit.None, res.Expression, true);
        text = q.ToCss();
        // A power keeps the calc() it was written in: it does not resolve to a math function of its own kind.
        if (computed is null && text.StartsWith("pow(", StringComparison.Ordinal) && r.Name(i, out _).Equals("calc", StringComparison.OrdinalIgnoreCase))
        {
            text = "calc(" + text + ")";
        }

        return true;
    }
}

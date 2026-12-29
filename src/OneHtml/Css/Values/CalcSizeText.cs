using System;

namespace RecursiveAI.OneHtml.Css;

// CSS Sizing 4 section 7.2.1 "Simplifying calc-size()": the calculation is simplified as any calculation tree is (CSS Values 4 section 10.10),
// with size kept as a value that is not yet known.
internal static class CalcSizeText
{
    /// <summary>
    /// The canonical text of a <c>calc-size()</c> calculation, or null when it is not a <c>&lt;length-percentage&gt;</c>. With <paramref name="lengths"/>
    /// relative lengths are written in px, as a computed value has them.
    /// </summary>
    /// <param name="calculation">The calculation as written.</param>
    /// <param name="lengths">The element's length context; null for a specified value.</param>
    /// <param name="allowSize">False under the basis <c>any</c>, which leaves the <c>size</c> keyword nothing to stand for.</param>
    public static string? Simplify(string calculation, LengthContext? lengths, bool allowSize)
    {
        TokenRange r = TokenRange.Of(CssTree.ParseComponentValueList("calc(" + calculation + ")").Values).Trim();
        CalcKeywords keywords = (allowSize ? CalcKeywords.Size : CalcKeywords.None) | (lengths is null ? CalcKeywords.TreeCounting : CalcKeywords.None);
        if (r.IsEmpty || r.Kind(r.From) != CssTokenKind.Function || r.Next(r.From) != r.To
            || !CalcParser.TryParse(r, r.From, null, out CalcParser.Result res, lengths, keepPercentLists: true, keywords)
            || res.Type.Dimension is not (CssDimension.Length or CssDimension.Percent))
        {
            return null;
        }

        // CSS Values 4 section 10.13: a constant that is not finite is written as a keyword times one unit.
        string text = !res.IsConstant ? res.Expression!.ToCss()
            : double.IsFinite(res.Value) ? new CssQuantity(res.Value, res.Unit, null, false).ToCss()
            : (double.IsNaN(res.Value) ? "NaN" : res.Value > 0 ? "infinity" : "-infinity") + (res.Unit == CssUnit.Percent ? " * 1%" : " * 1px");
        return text.StartsWith("calc(", StringComparison.Ordinal) && text.EndsWith(')') ? text[5..^1] : text;
    }

    /// <summary>Whether a property takes <c>calc-size()</c> as a sizing property does (CSS Sizing 4 section 7).</summary>
    public static bool IsSizingProperty(string name, out bool maximum, out bool flexBasis)
    {
        maximum = name is "max-width" or "max-height" or "max-inline-size" or "max-block-size";
        flexBasis = name == "flex-basis";
        return maximum || flexBasis || name is "width" or "height" or "inline-size" or "block-size" or "min-width" or "min-height" or "min-inline-size" or "min-block-size";
    }

    /// <summary>Whether the <c>calc-size()</c> at the start of <paramref name="r"/> is valid for a sizing property.</summary>
    public static bool IsValid(TokenRange r, bool maximum, bool flexBasis)
    {
        if (!TrySpecified(r, r.From, out string? text))
        {
            return false;
        }

        // The innermost basis follows the last "calc-size(" of the canonical text that opens a basis.
        int from = 0;
        while (string.CompareOrdinal(text, from, "calc-size(", 0, 10) == 0)
        {
            from += 10;
        }

        string basis = text![from..text!.IndexOf(", ", from, StringComparison.Ordinal)];
        if (basis.Length == 0 || char.IsAsciiDigit(basis[0]) || basis[0] is '-' or '+' or '.' || basis.Contains('('))
        {
            return basis != "0" && basis.Length > 0;
        }

        return basis switch
        {
            "any" or "min-content" or "max-content" or "fit-content" or "stretch" or "-webkit-fill-available" => true,
            "auto" => !maximum,
            "content" => flexBasis,
            _ => false,
        };
    }

    /// <summary>
    /// The canonical text of the <c>calc-size()</c> function at token <paramref name="i"/> of a specified value: its basis and calculation
    /// simplified. A basis that is itself a <c>calc-size()</c> is taken apart without recursion, however deep it nests.
    /// </summary>
    public static bool TrySpecified(TokenRange r, int i, out string? text)
    {
        text = null;
        if (r.Close(i) >= r.To)
        {
            return false;
        }

        var calculations = new System.Collections.Generic.Stack<string>();
        TokenRange function = r;
        int at = i;
        string basis;
        while (true)
        {
            TokenRange inner = function.Inner(at);
            int comma = -1;
            for (int j = inner.From; j < inner.To; j = inner.Next(j))
            {
                if (inner.Kind(j) == CssTokenKind.Comma)
                {
                    comma = j;
                    break;
                }
            }

            if (comma < 0)
            {
                return false;
            }

            TokenRange first = inner.Sub(inner.From, comma).Trim(), second = inner.Sub(comma + 1, inner.To).Trim();
            if (first.IsEmpty || second.IsEmpty || second.Tree.Tokens[second.To - 1].End - second.Tree.Tokens[second.From].Start > MaxLength)
            {
                return false;
            }

            bool any = first.RawText().Equals("any", StringComparison.OrdinalIgnoreCase);
            if (Simplify(second.RawText(), null, !any) is not { } calculation || calculations.Count >= MaxNesting)
            {
                return false;
            }

            calculations.Push(calculation);
            if (first.IsFunction(first.From, "calc-size"))
            {
                // The basis is that one function and nothing after it.
                if (first.Next(first.From) != first.To || first.Close(first.From) >= first.To)
                {
                    return false;
                }

                function = first;
                at = first.From;
                continue;
            }

            string written = first.RawText();
            basis = Simplify(written, null, false) is { } sum ? sum : written.ToLowerInvariant();
            break;
        }

        while (calculations.Count > 0)
        {
            basis = "calc-size(" + basis + ", " + calculations.Pop() + ")";
        }

        text = basis;
        return true;
    }

    /// <summary>How deep a <c>calc-size()</c> basis may nest.</summary>
    public const int MaxNesting = 32;

    /// <summary>The longest calculation that is taken: a substitution of one into another multiplies their lengths.</summary>
    public const int MaxLength = 4096;
}

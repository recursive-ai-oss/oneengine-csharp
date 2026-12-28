using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace RecursiveAI.OneHtml.Css;

/// <summary>A parsed <c>&lt;random-key&gt;</c> (CSS Values 5 "Sharing Random Values").</summary>
internal readonly record struct RandomKey(double? Fixed, string? Name, bool ElementScoped, bool PropertyScoped, bool IndexScoped, string? Ua)
{
    /// <summary>What an omitted key and <c>auto</c> stand for.</summary>
    public static RandomKey Auto => new(null, null, true, false, true, null);
}

/// <summary>
/// The <c>random()</c> math function and the <c>random-item()</c> arbitrary substitution function (CSS Values 5 "Randomness"). Their random base
/// values are a hash of the cache name, so the same document gives the same values on every run.
/// </summary>
internal static class RandomFunction
{
    public static bool Contains(ComponentValueList value)
    {
        TokenRange r = TokenRange.Of(value);
        for (int i = r.From; i < r.To; i++)
        {
            if (Is(r, i))
            {
                return true;
            }
        }

        return false;
    }

    public static bool Is(TokenRange r, int i) => r.IsFunction(i, "random") || r.IsFunction(i, "random-item");

    /// <summary>The first comma at the level of <paramref name="r"/>, or its end.</summary>
    public static int Comma(TokenRange r, int from)
    {
        int i = from;
        while (i < r.To && r.Kind(i) != CssTokenKind.Comma)
        {
            i = r.Next(i);
        }

        return Math.Min(i, r.To);
    }

    /// <summary>True when a first argument is written as a key: no calculation starts with one of these words.</summary>
    public static bool StartsKey(TokenRange first)
    {
        int i = first.SkipWs(first.From);
        if (i >= first.To || first.Kind(i) != CssTokenKind.Ident)
        {
            return false;
        }

        string word = first.IdentString(i);
        return word.StartsWith("--", StringComparison.Ordinal) || word.StartsWith("ua-", StringComparison.Ordinal)
            || word.AsciiLower() is "auto" or "fixed" or "element-scoped" or "property-scoped" or "property-index-scoped";
    }

    public static bool TryParseKey(TokenRange r, out RandomKey key)
    {
        key = default;
        double? fixedValue = null;
        string? name = null, ua = null;
        bool element = false, property = false, index = false, auto = false;
        int i = r.SkipWs(r.From), words = 0;
        while (i < r.To)
        {
            if (r.Kind(i) != CssTokenKind.Ident)
            {
                return false;
            }

            string word = r.IdentString(i);
            string lower = word.AsciiLower();
            i = r.SkipWs(i + 1);
            words++;
            if (lower == "fixed" && words == 1)
            {
                if (!TryFixed(r, i, out double value) || r.SkipWs(r.Next(i)) < r.To)
                {
                    return false;
                }

                fixedValue = value;
                break;
            }

            if (lower == "auto" && words == 1 && i >= r.To)
            {
                auto = true;
            }
            else if (word.StartsWith("--", StringComparison.Ordinal) && name is null)
            {
                name = word;
            }
            else if (lower == "element-scoped" && !element)
            {
                element = true;
            }
            else if (lower == "property-scoped" && !property && !index && ua is null)
            {
                property = true;
            }
            else if (lower == "property-index-scoped" && !property && !index && ua is null)
            {
                index = true;
            }
            else if (word.StartsWith("ua-", StringComparison.Ordinal) && !property && !index && ua is null)
            {
                ua = word;
            }
            else
            {
                return false;
            }
        }

        key = auto ? RandomKey.Auto : new RandomKey(fixedValue, name, element, property, index, ua);
        return words > 0;
    }

    // A number from 0 to 1, or a calculation giving one. One that holds a random() of its own is refused, so that reading it never recurses.
    private static bool TryFixed(TokenRange r, int i, out double value)
    {
        value = 0;
        if (i >= r.To)
        {
            return false;
        }

        if (r.Kind(i) == CssTokenKind.Number)
        {
            value = r.Number(i);
            return value is >= 0 and <= 1;
        }

        if (r.Kind(i) != CssTokenKind.Function)
        {
            return false;
        }

        for (int j = i + 1; j < r.Close(i); j++)
        {
            if (r.IsFunction(j, "random"))
            {
                return false;
            }
        }

        if (!CalcParser.TryParse(r, i, null, out CalcParser.Result result) || !result.IsConstant || !result.Type.IsNumber)
        {
            return false;
        }

        value = double.IsNaN(result.Value) ? 0 : Math.Clamp(result.Value, 0, 1);
        return true;
    }

    /// <summary>
    /// The random base value, at least 0 and below 1, of the cache name <paramref name="key"/> makes for an element, a property, and the position
    /// of the function among the property value's random functions (from 1).
    /// </summary>
    public static double Base(in RandomKey key, int element, string property, int index, string call)
    {
        if (key.Fixed is { } given)
        {
            return given;
        }

        ulong h = 14695981039346656037UL;
        Add(ref h, key.Name ?? "");
        if (key.ElementScoped)
        {
            Add(ref h, "e" + element.ToString(CultureInfo.InvariantCulture) + call);
        }

        if (key.Ua is { } ua)
        {
            Add(ref h, ua);
        }
        else if (key.PropertyScoped || key.IndexScoped)
        {
            Add(ref h, "ua-" + property + (key.IndexScoped ? "-" + index.ToString(CultureInfo.InvariantCulture) : ""));
        }

        // The finisher of SplitMix64: names that differ in one character give unrelated values.
        h = (h ^ (h >> 30)) * 0xBF58476D1CE4E5B9UL;
        h = (h ^ (h >> 27)) * 0x94D049BB133111EBUL;
        h ^= h >> 31;

        // Nine decimal places, rounded down so that the text of a value is short and stays below 1.
        return Math.Floor((h >> 11) * (1.0 / (1UL << 53)) * 1e9) / 1e9;

        static void Add(ref ulong h, string text)
        {
            foreach (char c in text)
            {
                h = (h ^ c) * 1099511628211UL;
            }

            h = (h ^ 0xFFFF) * 1099511628211UL;
        }
    }

    /// <summary>The value of <c>random()</c> for a base value (CSS Values 5 "Evaluating Random Values"); a step of 0 is none.</summary>
    public static double Value(double random, double min, double max, double step)
    {
        if (double.IsNaN(min) || double.IsNaN(max) || double.IsNaN(step))
        {
            return double.NaN;
        }

        if (double.IsInfinity(min))
        {
            return min;
        }

        if (double.IsInfinity(max - min))
        {
            return double.NaN;
        }

        max = Math.Max(min, max);
        if (double.IsPositiveInfinity(step))
        {
            return min;
        }

        double steps = step > 0 ? (max - min) / step : double.PositiveInfinity;
        if (!(steps < 1L << 52))
        {
            return min + (random * (max - min));
        }

        // A last step that misses the maximum only by rounding error lands on it.
        double close = step * 1e-6;
        double count = Math.Floor(steps);
        if (min + ((count + 1) * step) - max <= close)
        {
            count++;
        }

        double k = Math.Min(Math.Floor(random * (count + 1)), count);
        double value = min + (k * step);
        return Math.Abs(value - max) <= close ? max : value;
    }

    // No block left open and no closing bracket without its opener.
    private static bool Balanced(TokenRange r)
    {
        var open = new Stack<CssTokenKind>();
        for (int i = r.From; i < r.To; i++)
        {
            CssTokenKind kind = r.Kind(i);
            switch (kind)
            {
                case CssTokenKind.Function or CssTokenKind.LeftParen:
                    open.Push(CssTokenKind.RightParen);
                    break;
                case CssTokenKind.LeftBracket:
                    open.Push(CssTokenKind.RightBracket);
                    break;
                case CssTokenKind.LeftBrace:
                    open.Push(CssTokenKind.RightBrace);
                    break;
                case CssTokenKind.RightParen or CssTokenKind.RightBracket or CssTokenKind.RightBrace:
                    if (!open.TryPop(out CssTokenKind expected) || expected != kind)
                    {
                        return false;
                    }

                    break;
            }
        }

        return open.Count == 0;
    }

    /// <summary>
    /// Whether the arguments of a <c>random()</c> or <c>random-item()</c> are well formed at parse time. A <c>random()</c> with a substitution inside
    /// is only known afterwards; a <c>random-item()</c> needs a first argument, a list, and braces only around a whole item.
    /// </summary>
    public static bool IsValidSyntax(TokenRange r, int fn)
    {
        TokenRange args = r.Inner(fn);
        bool item = r.IsFunction(fn, "random-item");
        int comma = Comma(args, args.From);
        TokenRange first = args.Sub(args.From, comma).Trim();
        if (item)
        {
            if (first.IsEmpty || comma >= args.To)
            {
                return false;
            }

            for (int from = comma + 1; from <= args.To; from = comma + 1)
            {
                comma = Comma(args, Math.Min(from, args.To));
                TokenRange part = args.Sub(Math.Min(from, comma), comma).Trim();
                for (int i = part.From; i < part.To; i = part.Next(i))
                {
                    if (part.Kind(i) == CssTokenKind.LeftBrace && (i != part.From || part.Next(i) < part.To))
                    {
                        return false;
                    }
                }
            }

            for (int i = args.From; i < args.To; i = args.Next(i))
            {
                if (args.Kind(i) == CssTokenKind.Semicolon || args.IsDelim(i, '!'))
                {
                    return false;
                }
            }

            return Balanced(args);
        }

        for (int i = args.From; i < args.To; i++)
        {
            if (args.IsFunction(i, "var") || args.IsFunction(i, "env") || args.IsFunction(i, "if") || args.IsFunction(i, "attr") || DashedFunction.Is(args, i))
            {
                return true;
            }
        }

        int calcFrom = args.From;
        if (StartsKey(first))
        {
            if (comma >= args.To || !TryParseKey(first, out _))
            {
                return false;
            }

            calcFrom = comma + 1;
        }

        int count = 0;
        for (int from = calcFrom; from <= args.To; from = comma + 1)
        {
            comma = Comma(args, Math.Min(from, args.To));
            if (args.Sub(Math.Min(from, comma), comma).Trim().IsEmpty)
            {
                return false;
            }

            count++;
        }

        return count is 2 or 3;
    }

    /// <summary>
    /// A specified value with the key of each <c>random()</c> written out (CSS Values 5 "Simplification of &lt;random-key&gt;"): the names the
    /// property and the function's position give, after the dashed name and <c>element-scoped</c>. Its calculations are simplified.
    /// </summary>
    public static string Canonical(string property, string value)
    {
        TokenRange r = TokenRange.Of(CssTree.ParseComponentValueList(value).Values);
        var sb = new StringBuilder();
        int copied = 0, index = 0;
        for (int i = r.From; i < r.To; i++)
        {
            if (!r.IsFunction(i, "random"))
            {
                continue;
            }

            index++;
            TokenRange args = r.Inner(i);
            int comma = Comma(args, args.From), next = args.From;
            RandomKey key = RandomKey.Auto;
            TokenRange first = args.Sub(args.From, comma);
            if (StartsKey(first))
            {
                if (comma >= args.To || !TryParseKey(first, out key))
                {
                    continue;
                }

                next = comma + 1;
            }

            if (next >= r.Tree.TokenCount)
            {
                continue;
            }

            next = r.SkipWs(next);
            sb.Append(r.Tree.Text, copied, r.Tree.Tokens[i].Start - copied).Append("random(");
            if (key.Fixed is not null)
            {
                sb.Append(r.Tree.Text, r.Tree.Tokens[r.SkipWs(args.From)].Start, r.Tree.Tokens[comma - 1].End - r.Tree.Tokens[r.SkipWs(args.From)].Start);
            }
            else
            {
                string? ua = key.Ua ?? (key.IndexScoped ? "ua-" + property + "-" + index.ToString(CultureInfo.InvariantCulture) : key.PropertyScoped ? "ua-" + property : null);
                string separator = "";
                foreach (string? part in (ReadOnlySpan<string?>)[key.Name is { } name ? CssSerializer.SerializeIdentifier(name) : null, key.ElementScoped ? "element-scoped" : null, ua is null ? null : CssSerializer.SerializeIdentifier(ua)])
                {
                    if (part is not null)
                    {
                        sb.Append(separator).Append(part);
                        separator = " ";
                    }
                }
            }

            sb.Append(", ");
            copied = r.Tree.Tokens[next].Start;
            i = next - 1;

            // A calculation written without calc() is simplified as inside one.
            for (int from = next; from < args.To;)
            {
                int end = Comma(args, from);
                TokenRange part = args.Sub(from, end).Trim();
                if (!part.IsEmpty && Simplified(part) is { } simple)
                {
                    sb.Append(r.Tree.Text, copied, r.Tree.Tokens[part.From].Start - copied).Append(simple);
                    copied = r.Tree.Tokens[part.To - 1].End;
                    i = part.To - 1;
                }

                from = end + 1;
            }
        }

        sb.Append(r.Tree.Text, copied, r.Tree.Text.Length - copied);
        return sb.ToString();
    }

    // The one term a calculation comes to, or null when it has a function of its own or stays a calculation.
    private static string? Simplified(TokenRange part)
    {
        for (int i = part.From; i < part.To; i++)
        {
            if (part.Kind(i) == CssTokenKind.Function)
            {
                return null;
            }
        }

        TokenRange wrapped = TokenRange.Of(CssTree.ParseComponentValueList("calc(" + part.RawText() + ")").Values);
        return SpecifiedValueText.TryMath(wrapped, wrapped.From, out string? text) && text!.StartsWith("calc(", StringComparison.Ordinal) && !text.Contains(' ', StringComparison.Ordinal)
            ? text[5..^1]
            : null;
    }

    /// <summary>
    /// The value with each <c>random()</c> written as a <c>max()</c> of its calculations, which has the same type: what the property's grammar can
    /// judge. Null when something else in the value is substituted, so nothing can be judged yet.
    /// </summary>
    public static string? TypeProbe(ComponentValueList value)
    {
        TokenRange r = TokenRange.Of(value);
        var sb = new StringBuilder();
        int copied = r.From < r.To ? r.Tree.Tokens[r.From].Start : 0;
        for (int i = r.From; i < r.To; i++)
        {
            if (r.IsFunction(i, "random-item") || r.IsFunction(i, "var") || r.IsFunction(i, "env") || r.IsFunction(i, "if") || r.IsFunction(i, "attr")
                || AttrFunction.IsTreeCounting(r, i) || DashedFunction.Is(r, i))
            {
                return null;
            }

            if (!r.IsFunction(i, "random"))
            {
                continue;
            }

            TokenRange args = r.Inner(i);
            int comma = Comma(args, args.From);
            int next = StartsKey(args.Sub(args.From, comma)) && comma < args.To ? comma + 1 : args.From;
            int start = r.Tree.Tokens[i].Start;
            int resume = next < r.Tree.TokenCount ? r.Tree.Tokens[next].Start : r.Tree.Text.Length;
            sb.Append(r.Tree.Text, copied, start - copied).Append("max(");
            copied = resume;
            i = next - 1;
        }

        int end = r.To > r.From ? r.Tree.Tokens[r.To - 1].End : 0;
        if (end > copied)
        {
            sb.Append(r.Tree.Text, copied, end - copied);
        }

        return sb.ToString();
    }
}

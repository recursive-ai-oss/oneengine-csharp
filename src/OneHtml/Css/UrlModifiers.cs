using System;
using System.Text;

namespace RecursiveAI.OneHtml.Css;

/// <summary>
/// The request URL modifiers a quoted <c>url()</c> or <c>src()</c> may carry after its address (CSS Values 5 "Request URL Modifiers"):
/// <c>cross-origin()</c>, <c>integrity()</c> and <c>referrer-policy()</c>, each at most once. Anything else there makes the value invalid.
/// </summary>
internal static class UrlModifiers
{
    private static readonly string[] Names = ["cross-origin", "integrity", "referrer-policy"];

    private static readonly string[] Policies =
    [
        "no-referrer", "no-referrer-when-downgrade", "same-origin", "origin", "strict-origin", "origin-when-cross-origin",
        "strict-origin-when-cross-origin", "unsafe-url",
    ];

    /// <summary>True when every <c>url()</c> of the value, at any depth, carries only well-formed modifiers.</summary>
    public static bool AreValid(TokenRange value) => Scan(value, out _);

    /// <summary>The value with each url's modifiers in their canonical order, or null when it is already written that way.</summary>
    public static string? Reorder(TokenRange value)
    {
        if (!Scan(value, out bool unordered) || !unordered)
        {
            return null;
        }

        string text = value.Tree.Text;
        var sb = new StringBuilder();
        int copied = value.Tree.Tokens[value.From].Start;
        Span<int> at = stackalloc int[3];
        for (int i = value.From; i < value.To; i++)
        {
            if (!IsUrl(value, i))
            {
                continue;
            }

            TokenRange inner = value.Inner(i);
            int address = inner.SkipWs(inner.From);
            if (address >= inner.To || inner.Kind(address) != CssTokenKind.QuotedString || !Modifiers(inner, address, at, out bool outOfOrder) || !outOfOrder)
            {
                continue;
            }

            sb.Append(text, copied, value.Tree.Tokens[address].End - copied);
            foreach (int m in at)
            {
                if (m >= 0)
                {
                    sb.Append(' ').Append(text, inner.Tree.Tokens[m].Start, inner.Tree.Tokens[inner.Next(m) - 1].End - inner.Tree.Tokens[m].Start);
                }
            }

            // Up to the closing parenthesis, which the next copy starts at.
            int close = value.Close(i);
            copied = close < value.To ? value.Tree.Tokens[close].Start : value.Tree.Tokens[value.To - 1].End;
        }

        int end = value.Tree.Tokens[value.To - 1].End;
        return sb.Append(text, copied, end - copied).ToString();
    }

    private static bool IsUrl(TokenRange r, int i) => r.IsFunction(i, "url") || r.IsFunction(i, "src");

    private static bool Scan(TokenRange value, out bool unordered)
    {
        unordered = false;
        Span<int> at = stackalloc int[3];
        for (int i = value.From; i < value.To; i++)
        {
            if (!IsUrl(value, i))
            {
                continue;
            }

            TokenRange inner = value.Inner(i);
            int address = inner.SkipWs(inner.From);
            // An address that waits for substitution (src(var(--a))) is judged when it has one.
            if (address >= inner.To || inner.Kind(address) != CssTokenKind.QuotedString)
            {
                continue;
            }

            if (!Modifiers(inner, address, at, out bool outOfOrder))
            {
                return false;
            }

            unordered |= outOfOrder;
        }

        return true;
    }

    // Fills at with the token of each modifier (-1 when it is not there), in canonical order.
    private static bool Modifiers(TokenRange inner, int address, Span<int> at, out bool outOfOrder)
    {
        outOfOrder = false;
        at.Fill(-1);
        int last = -1;
        for (int j = inner.SkipWs(inner.Next(address)); j < inner.To; j = inner.SkipWs(inner.Next(j)))
        {
            if (inner.Kind(j) != CssTokenKind.Function)
            {
                return false;
            }

            ReadOnlySpan<char> name = inner.Name(j, out _);
            int which = name.Equals(Names[0], StringComparison.OrdinalIgnoreCase) ? 0
                : name.Equals(Names[1], StringComparison.OrdinalIgnoreCase) ? 1
                : name.Equals(Names[2], StringComparison.OrdinalIgnoreCase) ? 2 : -1;
            if (which < 0 || at[which] >= 0)
            {
                return false;
            }

            TokenRange args = inner.Inner(j);
            int a = args.SkipWs(args.From);
            if (a >= args.To || args.SkipWs(args.Next(a)) < args.To)
            {
                return false;
            }

            bool ok = which switch
            {
                0 => args.IsIdent(a, "anonymous") || args.IsIdent(a, "use-credentials"),
                1 => args.Kind(a) == CssTokenKind.QuotedString,
                _ => args.Kind(a) == CssTokenKind.Ident && IsPolicy(args.Name(a, out _)),
            };
            if (!ok)
            {
                return false;
            }

            at[which] = j;
            outOfOrder |= which < last;
            last = which;
        }

        return true;
    }

    private static bool IsPolicy(ReadOnlySpan<char> name)
    {
        foreach (string policy in Policies)
        {
            if (name.Equals(policy, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}

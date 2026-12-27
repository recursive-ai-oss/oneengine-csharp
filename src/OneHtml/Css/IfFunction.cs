using System;
using System.Collections.Generic;

namespace RecursiveAI.OneHtml.Css;

/// <summary>One <c>condition: value</c> branch of an <c>if()</c>, as token positions of the range it was split from.</summary>
internal readonly record struct IfBranch(int ConditionFrom, int ConditionTo, int ValueFrom, int ValueTo);

/// <summary>
/// The <c>if()</c> arbitrary substitution function (CSS Values 5 "Conditional Value Selection"): its argument grammar, and its conditions, which
/// are asked of the element the value is substituted for.
/// </summary>
internal static class IfFunction
{
    // How many groups deep a condition is read, and how many substitutions deep its own text is.
    private const int MaxGroupDepth = 32;
    internal const int MaxConditionDepth = 16;

    public static bool Contains(ComponentValueList value)
    {
        TokenRange r = TokenRange.Of(value);
        for (int i = r.From; i < r.To; i++)
        {
            if (r.IsFunction(i, "if"))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// The branches of an <c>if()</c>'s arguments, separated by semicolons with one allowed after the last. False when there is none, or one has
    /// no colon or nothing before it.
    /// </summary>
    public static bool TrySplit(TokenRange args, List<IfBranch>? branches)
    {
        int count = 0;
        int i = args.From;
        while (i < args.To)
        {
            int start = i = args.SkipWs(i);
            if (start >= args.To)
            {
                break;
            }

            int colon = -1;
            for (; i < args.To && args.Kind(i) != CssTokenKind.Semicolon; i = args.Next(i))
            {
                if (colon < 0 && args.Kind(i) == CssTokenKind.Colon)
                {
                    colon = i;
                }
            }

            if (colon <= start)
            {
                return false;
            }

            branches?.Add(new IfBranch(start, colon, colon + 1, i));
            count++;
            i++;
        }

        return count > 0;
    }

    /// <summary>The truth of an <c>&lt;if-condition&gt;</c>; null when it does not parse, which skips its branch.</summary>
    public static bool? Evaluate(TokenRange condition, IReadOnlyDictionary<string, string> custom, AttrScope attrs)
    {
        TokenRange r = condition.Trim();
        if (r.IsEmpty)
        {
            return null;
        }

        if (r.Next(r.From) == r.To && r.IsIdent(r.From, "else"))
        {
            return true;
        }

        Tri? answer = Expression(r, custom, attrs, 0);
        return answer is null ? null : answer == Tri.True;
    }

    // <boolean-expr> (CSS Values 5): not <group> | <group> [ and <group> ]* | <group> [ or <group> ]*, with three-valued logic.
    private static Tri? Expression(TokenRange r, IReadOnlyDictionary<string, string> custom, AttrScope attrs, int depth)
    {
        int i = r.SkipWs(r.From);
        if (i >= r.To)
        {
            return null;
        }

        if (r.IsIdent(i, "not"))
        {
            i = r.SkipWs(i + 1);
            if (i >= r.To || r.SkipWs(r.Next(i)) < r.To || Group(r, i, custom, attrs, depth) is not { } negated)
            {
                return null;
            }

            return negated switch { Tri.True => Tri.False, Tri.False => Tri.True, _ => Tri.Unknown };
        }

        if (Group(r, i, custom, attrs, depth) is not { } result)
        {
            return null;
        }

        bool? and = null;
        for (i = r.SkipWs(r.Next(i)); i < r.To; i = r.SkipWs(r.Next(i)))
        {
            bool isAnd = r.IsIdent(i, "and");
            if ((!isAnd && !r.IsIdent(i, "or")) || (and is { } before && before != isAnd))
            {
                return null;
            }

            and = isAnd;
            i = r.SkipWs(i + 1);
            if (i >= r.To || Group(r, i, custom, attrs, depth) is not { } next)
            {
                return null;
            }

            result = isAnd
                ? result == Tri.False || next == Tri.False ? Tri.False : result == Tri.Unknown || next == Tri.Unknown ? Tri.Unknown : Tri.True
                : result == Tri.True || next == Tri.True ? Tri.True : result == Tri.Unknown || next == Tri.Unknown ? Tri.Unknown : Tri.False;
        }

        return result;
    }

    // A parenthesized expression, a test, or <general-enclosed>, which is unknown. Null when the token is none of these.
    private static Tri? Group(TokenRange r, int i, IReadOnlyDictionary<string, string> custom, AttrScope attrs, int depth)
    {
        if (depth >= MaxGroupDepth)
        {
            return null;
        }

        if (r.Kind(i) == CssTokenKind.LeftParen)
        {
            return Expression(r.Inner(i), custom, attrs, depth + 1) ?? Tri.Unknown;
        }

        if (r.Kind(i) != CssTokenKind.Function)
        {
            return null;
        }

        TokenRange inner = r.Inner(i).Trim();
        if (r.IsFunction(i, "style"))
        {
            return ContainerEvaluator.StyleTest(r, i, custom, attrs);
        }

        if (r.IsFunction(i, "media"))
        {
            return Media(inner);
        }

        if (r.IsFunction(i, "supports"))
        {
            return Supports(inner);
        }

        return Tri.Unknown;
    }

    // media( <media-feature> | <media-condition> ): a feature is written without its own parentheses, and a media type is not accepted.
    private static Tri Media(TokenRange inner)
    {
        if (inner.IsEmpty)
        {
            return Tri.Unknown;
        }

        string text = inner.RawText();
        if (inner.Kind(inner.From) != CssTokenKind.LeftParen && !inner.IsIdent(inner.From, "not"))
        {
            text = "(" + text + ")";
        }

        MediaFeatures features = ElementConditions.ReadMedia();
        return MediaQueryList.Parse(text).Matches(features) ? Tri.True : Tri.False;
    }

    // supports( <ident> : <declaration-value> | <supports-condition> )
    private static Tri Supports(TokenRange inner)
    {
        if (inner.IsEmpty)
        {
            return Tri.Unknown;
        }

        string text = inner.RawText();
        int after = inner.SkipWs(inner.From + 1);
        if (inner.Kind(inner.From) == CssTokenKind.Ident && after < inner.To && inner.Kind(after) == CssTokenKind.Colon)
        {
            text = "(" + text + ")";
        }

        return SupportsCondition.Parse(text, ElementConditions.Supports).Evaluate() ? Tri.True : Tri.False;
    }
}

using System;
using System.Collections.Generic;

namespace RecursiveAI.OneHtml.Css;

/// <summary>
/// The descriptors of an <c>@view-transition</c> rule (CSS View Transitions 2 section 8.3): whether a navigation between two documents that
/// both opt in has a view transition, and that transition's types. A descriptor that is unknown, invalid or <c>!important</c> is ignored
/// without making the rule invalid; of several of one name the last valid one wins.
/// </summary>
public sealed class ViewTransitionRule
{
    private const int MaxTypes = 1024;

    private ViewTransitionRule(string navigation, IReadOnlyList<string>? types) => (Navigation, Types) = (navigation, types);

    /// <summary>The <c>navigation</c> descriptor, <c>auto</c> or <c>none</c>; empty when the rule has no valid one, which means <c>none</c>.</summary>
    public string Navigation { get; }

    /// <summary>
    /// The <c>types</c> descriptor, escapes resolved, in the order written with repeats kept; empty for <c>types: none</c> and null when the rule
    /// has no valid <c>types</c> descriptor. At most 1,024 are read; a longer list is invalid.
    /// </summary>
    public IReadOnlyList<string>? Types { get; }

    /// <summary>Reads the descriptors of an <c>@view-transition</c> rule node, for a host's CSSOM.</summary>
    /// <param name="rule">An at-rule node named <c>view-transition</c>.</param>
    /// <exception cref="ArgumentException">The node is not an <c>@view-transition</c> at-rule.</exception>
    public static ViewTransitionRule Read(CssNode rule)
    {
        if (rule.Kind != CssNodeKind.AtRule || !rule.NameEqualsIgnoreCase("view-transition"))
        {
            throw new ArgumentException("Not an @view-transition rule.", nameof(rule));
        }

        string navigation = string.Empty;
        IReadOnlyList<string>? types = null;
        foreach (CssNode d in rule.Declarations)
        {
            if (d.IsImportant)
            {
                continue;
            }

            TokenRange v = TokenRange.Of(d.Value).Trim();
            if (d.NameEqualsIgnoreCase("navigation"))
            {
                if (!v.IsEmpty && v.Next(v.From) == v.To && v.Kind(v.From) == CssTokenKind.Ident)
                {
                    navigation = v.IsIdent(v.From, "auto") ? "auto" : v.IsIdent(v.From, "none") ? "none" : navigation;
                }
            }
            else if (d.NameEqualsIgnoreCase("types"))
            {
                types = ParseTypes(v) ?? types;
            }
        }

        return new ViewTransitionRule(navigation, types);
    }

    // none | <custom-ident>+, where a type is neither "none" nor a name starting with "-ua-" (section 9.3).
    private static List<string>? ParseTypes(TokenRange v)
    {
        if (v.IsEmpty)
        {
            return null;
        }

        if (v.Next(v.From) == v.To && v.Kind(v.From) == CssTokenKind.Ident && v.IsIdent(v.From, "none"))
        {
            return [];
        }

        var types = new List<string>();
        for (int i = v.From; i < v.To; i = v.Next(i))
        {
            if (v.Kind(i) is CssTokenKind.Whitespace)
            {
                continue;
            }

            if (types.Count >= MaxTypes || v.Kind(i) != CssTokenKind.Ident || !AnimationGrammar.IsCustomIdent(v, i) || v.IsIdent(i, "none"))
            {
                return null;
            }

            string type = v.IdentString(i);
            if (type.StartsWith("-ua-", StringComparison.Ordinal))
            {
                return null;
            }

            types.Add(type);
        }

        return types.Count == 0 ? null : types;
    }
}

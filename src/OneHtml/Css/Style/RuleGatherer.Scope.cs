using System;
using System.Collections.Generic;
using System.Text;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Selectors;

namespace RecursiveAI.OneHtml.Css;

/// <summary>
/// One <c>@scope</c> rule (CSS Cascade 6 section 3.5): where its scoping roots and limits are. The rules inside match only an element that is
/// an inclusive descendant of a root and not of a limit.
/// </summary>
internal sealed class ScopeBlock
{
    /// <summary>The <c>@scope</c> rule around this one, or null.</summary>
    public ScopeBlock? Outer;

    /// <summary>What a scoping root matches; null for the parent of the style sheet's owner node.</summary>
    public SelectorList? Start;

    /// <summary>What a scoping limit matches, or null for none.</summary>
    public SelectorList? End;

    public Node Owner;

    /// <summary>The node index of the owner's parent when the rule was gathered: an implicit root.</summary>
    public int OwnerParent;

    public int Depth;

    /// <summary>The prelude as written.</summary>
    public string Text = string.Empty;

    public static bool SameAs(ScopeBlock? a, ScopeBlock? b)
    {
        for (; a is not null && b is not null; a = a.Outer, b = b.Outer)
        {
            // An implicit root moves with its owner node, which can keep its index while it moves to another parent.
            if (!string.Equals(a.Text, b.Text, StringComparison.Ordinal) || a.Start is null && (a.Owner.Index != b.Owner.Index || a.OwnerParent != b.OwnerParent))
            {
                return false;
            }
        }

        return a is null && b is null;
    }
}

internal sealed partial class RuleGatherer
{
    // Matching a root of a nested scope walks the ancestors again for every level, so the levels are bounded.
    private const int MaxScopeNesting = 128;

    // CSS Cascade 6 section 3.5.2: `@scope [(<scope-start>)]? [to (<scope-end>)]?`. A rule with another prelude is dropped.
    private static readonly SelectorList ScopingRoot = SelectorList.Parse(":where(:scope)");

    private void ScopeRule(Stack<Frame> frames, Frame f, CssNode n)
    {
        if (!n.HasBlock)
        {
            return;
        }

        f.SawNonImport = true;
        string text = n.Prelude.Trimmed().Raw.ToString();
        if (!SplitScopePrelude(text, out string? start, out string? end))
        {
            Report(StyleDiagnosticKind.InvalidSelector, "The @scope prelude \"" + Truncate(text) + "\" is invalid, so the rule is dropped.");
            return;
        }

        var block = new ScopeBlock { Outer = f.Scope, Owner = f.Sheet.Owner, OwnerParent = f.Sheet.Owner.IsNull ? -1 : f.Sheet.Owner.Parent.Index, Depth = f.Scope is { } outer ? outer.Depth + 1 : 1, Text = text };
        if (block.Depth > MaxScopeNesting)
        {
            Report(StyleDiagnosticKind.UnsupportedRule, "@scope rules nested too deeply are skipped.");
            return;
        }

        // The scope-start is relative to the nesting context, the scope-end to the scoping root (section 3.5.5).
        if (start is not null)
        {
            string? selectors = f.ScopeBody ? RelativeToScope(start) : NestSelectorText(start, f.ParentText);
            if (selectors is null || (block.Start = ScopeSelectors(f, selectors)) is null)
            {
                return;
            }
        }

        if (end is not null && (RelativeToScope(end) is not { } limits || (block.End = ScopeSelectors(f, limits)) is null))
        {
            return;
        }

        // An implicit root is found from the owner node, so what was flattened under one owner is not taken over for another.
        for (ScopeBlock? b = block; b is not null; b = b.Outer)
        {
            NotReusable(b.Start is null);
        }

        PushGroup(frames, f, n, f.Layer);
        Frame body = frames.Peek();
        body.Scope = block;
        body.ScopeBody = true;
        // Declarations directly in the rule are `:where(:scope)` rules (section 3.5.6), marked like the others when there are any.
        body.ParentList = ScopingRoot;
        body.ParentSource = ":where(:scope)";
    }

    // A style rule inside @scope: relative to the scoping root when it stands directly in the scope, nested as usual inside a style rule.
    private ParsedPrelude ParseScopedPrelude(Frame f, CssNode n, out string? authored)
    {
        string written = n.Prelude.Trimmed().Raw.ToString();
        authored = f.ScopeBody ? RelativeToScope(written) : NestSelectorText(written, f.ParentText);
        if (authored is not null)
        {
            try
            {
                if (MarkScoped(f, f.Scope!, authored, SelectorList.Parse(authored, f.Sheet.Selectors)) is { } list)
                {
                    return new ParsedPrelude(list, null);
                }
            }
            catch (SelectorSyntaxException)
            {
            }
        }

        return new ParsedPrelude(null, "The rule's selector \"" + Truncate(written) + "\" is invalid, so the rule is dropped.");
    }

    private SelectorList? ScopeSelectors(Frame f, string text)
    {
        try
        {
            SelectorList list = SelectorList.Parse(text, f.Sheet.Selectors);
            bool pseudo = false;
            for (int i = 0; i < list.Count; i++)
            {
                pseudo |= list.HasPseudoElement(i);
            }

            if (!pseudo)
            {
                return list;
            }
        }
        catch (SelectorSyntaxException)
        {
        }

        Report(StyleDiagnosticKind.InvalidSelector, "The @scope selector \"" + Truncate(text) + "\" is invalid, so the rule is dropped.");
        return null;
    }

    // Restyling reads what a rule depends on from its selector. A scoped rule also depends on its roots and limits, on everything below them.
    // So the subject of each of its selectors gets a :where() that always matches (its first argument is *) and names all of that, with :scope
    // widened to any element.
    private SelectorList? MarkScoped(Frame f, ScopeBlock block, string authored, SelectorList list)
    {
        var sb = new StringBuilder(":where(*");
        // A shadow host can be the scoping root (section 3.5), and is featureless: only a part that names it matches it.
        bool hostRoot = block.Start is null;
        for (int i = 0; !hostRoot && i < block.Start!.Count; i++)
        {
            hostRoot = block.Start.Items[i].SubjectMentionsHost;
        }

        if (hostRoot)
        {
            sb.Append(", :host");
        }

        for (ScopeBlock? b = block; b is not null; b = b.Outer)
        {
            foreach (SelectorList? part in (ReadOnlySpan<SelectorList?>)[b.Start, b.End])
            {
                if (part is not null)
                {
                    string any = ReplaceScope(part.ToString());
                    sb.Append(", :is(").Append(any).Append("), :is(").Append(any).Append(") *");
                }
            }
        }

        sb.Append(", ").Append(ReplaceScope(authored)).Append(')');
        if (!ChargeNested(f.Sheet, sb.Length))
        {
            return null;
        }

        // The list is a function of these texts, so an earlier gather's still says the same.
        string key = f.Sheet.Sheet.NamespaceKey + "\n" + authored + "\n" + sb;
        if (_db.ScopedPreludes.TryGetValue(key, out SelectorList? made) || _before?.ScopedPreludes.TryGetValue(key, out made) == true)
        {
            return Kept(key, made);
        }

        try
        {
            Simple marker = SelectorList.Parse(sb.ToString(), f.Sheet.Selectors).Items[0].Compounds[0].Parts[0];
            _db.RulesParsed++;
            return Kept(key, list.WithSubjectPart(marker));
        }
        catch (SelectorSyntaxException)
        {
            Report(StyleDiagnosticKind.InvalidSelector, "A scoped rule's selectors exceed the selector limits, so the rule is dropped.");
            return null;
        }
    }

    // The segment keeps them too: a gather that takes it over flattens nothing, and the one after still looks here.
    private SelectorList Kept(string key, SelectorList list)
    {
        if (_segment is { } segment)
        {
            (segment.ScopedPreludes ??= new(StringComparer.Ordinal))[key] = list;
        }

        return _db.ScopedPreludes[key] = list;
    }

    private static bool SplitScopePrelude(string text, out string? start, out string? end)
    {
        start = end = null;
        int i = 0;
        if (Group(text, ref i, out start) is false)
        {
            return false;
        }

        Skip(text, ref i);
        if (i == text.Length)
        {
            return true;
        }

        if (string.Compare(text, i, "to", 0, 2, StringComparison.OrdinalIgnoreCase) != 0)
        {
            return false;
        }

        i += 2;
        Skip(text, ref i);
        if (!Group(text, ref i, out end) || end is null)
        {
            return false;
        }

        Skip(text, ref i);
        return i == text.Length;

        static void Skip(string s, ref int i)
        {
            while (i < s.Length)
            {
                if (char.IsWhiteSpace(s[i]))
                {
                    i++;
                }
                else if (s[i] == '/' && i + 1 < s.Length && s[i + 1] == '*')
                {
                    int close = s.IndexOf("*/", i + 2, StringComparison.Ordinal);
                    i = close < 0 ? s.Length : close + 2;
                }
                else
                {
                    break;
                }
            }
        }

        // A parenthesized group at i, if there is one; false when it is empty or not closed.
        static bool Group(string s, ref int i, out string? inner)
        {
            inner = null;
            Skip(s, ref i);
            if (i >= s.Length || s[i] != '(')
            {
                return true;
            }

            int depth = 0;
            char quote = '\0';
            for (int j = i; j < s.Length; j++)
            {
                char c = s[j];
                if (c == '\\')
                {
                    j++;
                }
                else if (quote != '\0')
                {
                    if (c == quote)
                    {
                        quote = '\0';
                    }
                }
                else if (c is '"' or '\'')
                {
                    quote = c;
                }
                else if (c == '(')
                {
                    depth++;
                }
                else if (c == ')' && --depth == 0)
                {
                    inner = s[(i + 1)..j].Trim();
                    i = j + 1;
                    return inner.Length > 0;
                }
            }

            return false;
        }
    }

    // Section 3.5.3: an item that names neither & nor :scope is relative to the scoping root, and both add no specificity of their own here
    // (& is :where(:scope)).
    private static string? RelativeToScope(string selectors)
    {
        var sb = new StringBuilder();
        foreach (string item in SplitTopLevelCommas(selectors))
        {
            string t = item.Trim();
            if (t.Length == 0)
            {
                return null;
            }

            if (sb.Length > 0)
            {
                sb.Append(", ");
            }

            if (ContainsAmpersand(t))
            {
                AppendReplacingAmpersand(sb, t, ":where(:scope)", MaxNestedText);
            }
            else
            {
                if (FindScope(t, 0) < 0)
                {
                    sb.Append(":where(:scope) ");
                }

                sb.Append(t);
            }

            if (sb.Length > MaxNestedText)
            {
                return null;
            }
        }

        return sb.ToString();
    }

    // Selectors inside a style rule, or at the top level, where & is :scope (CSS Nesting 1 section 3).
    private static string? NestSelectorText(string selectors, string? parent)
    {
        foreach (string item in SplitTopLevelCommas(selectors))
        {
            if (item.AsSpan().Trim().IsEmpty)
            {
                return null;
            }
        }

        return NestSelectorsOf(selectors, parent);
    }

    private static int FindScope(string t, int from)
    {
        char quote = '\0';
        for (int i = from; i < t.Length; i++)
        {
            char c = t[i];
            if (c == '\\')
            {
                i++;
            }
            else if (quote != '\0')
            {
                if (c == quote)
                {
                    quote = '\0';
                }
            }
            else if (c is '"' or '\'')
            {
                quote = c;
            }
            else if (c == ':' && (i == 0 || t[i - 1] != ':') && string.Compare(t, i, ":scope", 0, 6, StringComparison.OrdinalIgnoreCase) == 0
                && (i + 6 == t.Length || !(char.IsLetterOrDigit(t[i + 6]) || t[i + 6] is '-' or '_' or '\\' or '(')))
            {
                return i;
            }
        }

        return -1;
    }

    private static string ReplaceScope(string t)
    {
        for (int at = FindScope(t, 0); at >= 0; at = FindScope(t, at + 9))
        {
            t = string.Concat(t.AsSpan(0, at), ":where(*)", t.AsSpan(at + 6));
        }

        return t;
    }
}

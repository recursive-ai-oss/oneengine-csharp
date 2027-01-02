using System;
using System.Collections.Generic;

namespace RecursiveAI.OneHtml.Css;

// A declared value that substitutes to a CSS-wide keyword stands for that keyword (CSS Values 5 section 8: substitution works on tokens, and a
// keyword in a declaration's place is the keyword), so it takes part in the cascade as one: revert, revert-layer and revert-rule roll back to
// the declarations below it, and in a custom property initial, inherit and unset act as they would if written.
internal sealed partial class StyleEngine
{
    private static readonly IReadOnlyDictionary<string, string> NoCustom = new Dictionary<string, string>(0);

    private void SubstitutedKeywords(Node el, CascadeScratch s, ComputedStyle? parent)
    {
        s.KeywordCustom = null;
        for (int i = 0; s.MaySubstitute && i < s.Touched.Count; i++)
        {
            Keyworded(el, s, parent, ref s.Best[s.Touched[i]]);
        }

        List<string>? names = null;
        foreach (KeyValuePair<string, Cand> kv in s.Custom)
        {
            StyleValue v = kv.Value.V!;
            if (v.Keyword == CssWideKeyword.None && (v.NeedsAttrs || v.MaySubstituteKeyword))
            {
                (names ??= []).Add(kv.Key);
            }
        }

        if (names is null)
        {
            return;
        }

        names.Sort(StringComparer.Ordinal);
        foreach (string name in names)
        {
            // What this finds depends on the other properties of the element and its parent, so the set is not one to keep for other elements.
            if (s.Custom[name].V!.MaySubstituteKeyword)
            {
                s.RememberWinners = false;
            }

            Cand cand = s.Custom[name];
            Keyworded(el, s, parent, ref cand);
            s.Custom[name] = cand;
        }
    }

    // Makes the candidate its keyword, when its value substitutes to one. In place: this is asked of every property with a var().
    private void Keyworded(Node el, CascadeScratch s, ComputedStyle? parent, ref Cand c)
    {
        StyleValue v = c.V!;
        // initial, inherit and unset in an ordinary property's value are acted on where it is substituted; looking for them here as well would
        // resolve the custom properties of every element for the common fallback that names one.
        bool reads = v.CustomName is not null ? v.MaySubstituteKeyword : v.Pending && v.MaySubstituteRollback;
        if (v.Keyword != CssWideKeyword.None || !(v.NeedsAttrs || reads))
        {
            return;
        }

        CssWideKeyword? keyword = reads
            ? SubstitutedKeyword(AttrOwner(el, s, c.Rule), v, KeywordCustom(s, parent))
            : AttrKeyword(AttrOwner(el, s, c.Rule), v);
        if (keyword is { } found)
        {
            c.V = WithKeyword(v, found);
            s.MayRollBack |= IsRollback(found);
        }
    }

    // The custom properties as the winners stand, before any of them rolls back: enough to tell whether a var() takes its fallback.
    private static IReadOnlyDictionary<string, string> KeywordCustom(CascadeScratch s, ComputedStyle? parent)
    {
        if (s.KeywordCustom is { } held)
        {
            return held;
        }

        IReadOnlyDictionary<string, string> inherited = parent?.Custom.Values ?? NoCustom;
        if (s.Custom.Count == 0 && s.Winners is null)
        {
            return s.KeywordCustom = inherited;
        }

        var winners = new Dictionary<string, StyleValue>(StringComparer.Ordinal);
        foreach (KeyValuePair<string, Cand> kv in s.Custom)
        {
            if (kv.Value.V!.Keyword is CssWideKeyword.None or CssWideKeyword.Initial)
            {
                winners[kv.Key] = kv.Value.V;
            }
        }

        // A remembered set stands in for the declarations that were not offered to this cascade.
        if (s.Winners is { } known)
        {
            for (int i = 0; i < known.Names.Length; i++)
            {
                if (known.Values[i].Keyword is CssWideKeyword.None or CssWideKeyword.Initial)
                {
                    winners.TryAdd(known.Names[i], known.Values[i]);
                }
            }
        }

        var specified = new WinnerTokens(winners);
        Dictionary<string, string> own = VarSubstitution.ResolveCustomProperties(specified, inherited, null, null);
        return s.KeywordCustom = new ScopedLookup(own, specified, inherited);
    }

    private static CssWideKeyword? SubstitutedKeyword(Node el, StyleValue v, IReadOnlyDictionary<string, string> custom)
    {
        SubstitutionResult sub = VarSubstitution.Substitute(v.Tokens, custom, null, new AttrScope(el.GetAttribute), textOnly: false);
        if (!sub.IsValid)
        {
            return null;
        }

        CssWideKeyword k = CssWideKeywords.Detect(sub.Value);
        return k == CssWideKeyword.None ? null : k;
    }

    // A value that is one attr() and nothing else to substitute: the keyword may come from the attribute, so the text does not tell.
    private static CssWideKeyword? AttrKeyword(Node el, StyleValue v)
    {
        if (v.Declaration?.ShorthandName is not null)
        {
            return null;
        }

        TokenRange r = TokenRange.Of(v.Tokens).Trim();
        return r.IsEmpty || !r.IsFunction(r.From, "attr") || r.Next(r.From) != r.To ? null : SubstitutedKeyword(el, v, NoCustom);
    }
}

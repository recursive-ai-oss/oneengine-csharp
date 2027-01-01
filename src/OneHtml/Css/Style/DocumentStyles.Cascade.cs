using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Selectors;

namespace RecursiveAI.OneHtml.Css;

public sealed partial class DocumentStyles
{
    // The styles of a document with the rules gathered from it, taking over what has not changed from the earlier ones.
    internal static DocumentStyles Gathered(Document document, StyleContext context, StyleSourceOptions options, DocumentStyles? earlier)
    {
        var gatherer = new RuleGatherer(document, context, options, default);
        if (earlier is not null)
        {
            gatherer.Follow(earlier._engine.Db, earlier._engine.FrameOf(earlier._doc)?.RootOfKey);
        }

        RuleDatabase db = gatherer.Build();
        return new DocumentStyles(document, context, options, new StyleEngine(document, context, db, options, earlier?._engine), null);
    }

    // The same document and rules with no computed style kept: for when what the fonts measure has changed. Each is computed again when asked for.
    internal DocumentStyles Remeasured()
    {
        DocumentStyles styles = Gathered(_doc, _context, _options, this);
        styles._match.Custom = _match.Custom;
        return styles;
    }

    // No styles yet, over another state of the tree under the same rules: what the engine shares between elements stays.
    internal DocumentStyles Over(Document document, StyleContext context) => new(document, context, _options, _engine, null);

    internal void SetCustomElementProbe(ICustomElementProbe probe) => _match.Custom = probe;

    // The element's style, as the object it had before when nothing about it changed: its descendants' styles are then shared.
    internal ComputedStyle Keep(int element, ComputedStyle? earlier)
    {
        ComputedStyle style = StyleOf(element);
        if (earlier is null || !style.IsBuiltAs(earlier))
        {
            return style;
        }

        _styles![element] = earlier;
        return earlier;
    }

    // Takes a style known to be current, so that it is not computed again.
    internal void Adopt(int element, ComputedStyle style) => _styles![element] = style;

    internal bool LimitsMatching => _match.Budget is not null;

    // Whether each selector of the index answers for the element as `before`, the matches of its last cascade, says it did. False
    // also where matching the selector alone does not tell: a rule that reads state, another tree's, or a pseudo-element's.
    internal bool MatchesAsBefore(Node el, RuleIndex index, RuleSel[] before, List<List<RuleSel>> candidates, List<RuleSel> matched)
    {
        StyleEngine.MatchSet(el, index, _match, candidates, matched);
        foreach (List<RuleSel> list in candidates)
        {
            foreach (RuleSel rs in list)
            {
                SelectorList selectors = rs.Rule.Selectors!;
                ComplexSelector selector = selectors.Items[rs.Sel];
                Compound subject = selector.Compounds[^1];
                if (rs.Rule.Dynamic || selectors.HasPseudoElement(rs.Sel) || selector.SubjectMentionsHost || (subject.Slotted ?? subject.Part) is not null
                    || rs.Rule.CssScope is not null)
                {
                    return false;
                }

                bool did = false, does = false;
                foreach (RuleSel m in before)
                {
                    did |= ReferenceEquals(m.Rule, rs.Rule) && m.Sel == rs.Sel;
                }

                foreach (RuleSel m in matched)
                {
                    does |= ReferenceEquals(m.Rule, rs.Rule) && m.Sel == rs.Sel;
                }

                if (did != does)
                {
                    return false;
                }
            }
        }

        return true;
    }

    // The elements whose dynamic rules match differently under another context over this tree.
    internal void StateDifferences(StyleContext other, HashSet<int> affected)
    {
        DocumentStyles before = Over(_doc, other);
        before._match.Custom = _match.Custom;
        if (_engine.Db.HasDynamicScoped)
        {
            AddScopedDifferences(before, null, affected, dynamicOnly: true, default);
        }

        if (_engine.Db.HasDynamicScoped && _engine.Db.PseudoAnyDynamic)
        {
            before.AddScopedPseudoDifferences(this, null, affected, default);
        }

        // Where only the focused element moved, the rules' focus anchors say what to look at.
        RuleIndex dynamic = _engine.Db.DynamicIndex;
        bool elements = dynamic.Count > 0 && !before.TryFocusAffected(other, _context, _match, affected, default);
        List<RuleIndex> pseudos = _engine.Db.PseudoAnyDynamic ? [.. _engine.Db.PseudoIndex.Values] : [];
        if (!elements && pseudos.Count == 0)
        {
            return;
        }

        var candidates = new List<List<RuleSel>>();
        var was = new List<RuleSel>();
        var now = new List<RuleSel>();
        foreach (Node e in AllElements(_doc))
        {
            if (elements)
            {
                Compare(e, dynamic, pseudo: false);
            }

            foreach (RuleIndex index in pseudos)
            {
                Compare(e, index, pseudo: true);
            }
        }

        void Compare(Node e, RuleIndex index, bool pseudo)
        {
            if (!affected.Contains(e.Index))
            {
                StyleEngine.MatchSet(e, index, before._match, candidates, was, pseudo);
                StyleEngine.MatchSet(e, index, _match, candidates, now, pseudo);
                if (!SameMatches(was, now))
                {
                    affected.Add(e.Index);
                }
            }
        }
    }

    // The elements a state rule could have as its subject: all that can change when a state is taken from elements no context can name.
    internal bool TryStateSubjects(HashSet<int> affected)
    {
        if (_engine.Db.HasDynamicScoped)
        {
            return false;
        }

        var indexes = new List<RuleIndex> { _engine.Db.DynamicIndex };
        if (_engine.Db.PseudoAnyDynamic)
        {
            indexes.AddRange(_engine.Db.PseudoIndex.Values);
        }

        AddSubjects(indexes, affected);
        return true;
    }

    private void AddSubjects(List<RuleIndex> indexes, HashSet<int> affected)
    {
        var candidates = new List<List<RuleSel>>();
        foreach (Node e in AllElements(_doc))
        {
            foreach (RuleIndex index in indexes)
            {
                candidates.Clear();
                index.Collect(e, candidates);
                if (candidates.Count > 0)
                {
                    affected.Add(e.Index);
                    break;
                }
            }
        }
    }

    // This view's rules were gathered again after `earlier`'s. Adds the elements that can have another style for it to `affected`,
    // and those whose whole subtree can to `deep`. False when any element can.
    internal bool TryReachAfterGather(DocumentStyles earlier, bool resized, bool recolored, bool moved, HashSet<int> affected, HashSet<int> deep)
    {
        RuleDatabase old = earlier._engine.Db, db = _engine.Db;
        StyleContext from = earlier._context, to = _context;
        if (!ReferenceEquals(from.RegisteredProperties, to.RegisteredProperties) || !string.Equals(from.DefaultFontFamily, to.DefaultFontFamily, System.StringComparison.Ordinal)
            || from.VisitedPass != to.VisitedPass || !from.DisabledScrollButtons.Equals(to.DisabledScrollButtons) || !from.ScrollPartStates.Equals(to.ScrollPartStates)
            || !from.Environment.Equals(to.Environment)
            || !ReferenceEquals(from.ActiveViewTransitionTypes, to.ActiveViewTransitionTypes) || !ReferenceEquals(from.ScopedViewTransitionTypes, to.ScopedViewTransitionTypes) || FullReason(old, db) != FullRecomputeReason.None
            || old.HasImplicitScopes || db.HasImplicitScopes || !SameRegistrations(old, db) || (_engine.ConditionsReadMedia && !from.Media.Equals(to.Media)))
        {
            return false;
        }

        MediaDependencies? reads = resized || recolored ? db.MediaDependencies : null;
        if ((resized && (reads!.SizeEverywhere || to.RegisteredProperties.Any(static p => p.InitialValue is { } v && MediaDependencies.ReadsSize(v))))
            || (recolored && reads!.SchemeEverywhere))
        {
            return false;
        }

        DocumentStyles before = earlier.Over(_doc, to);
        before._match.Custom = _match.Custom;
        RuleChanges changes = RuleChanges.Between(old.Rules, db.Rules);
        var generated = new HashSet<int>();
        if (moved && changes.Removed.Count > 0)
        {
            // What a rule that left matched can be gone from the tree too: every element it could have as its subject.
            var index = new RuleIndex(db.Quirks);
            foreach (StyleRule r in changes.Removed)
            {
                for (int s = 0; s < r.Selectors!.Count; s++)
                {
                    index.AddSelector(new RuleSel(r, s, r.Selectors.GetSpecificity(s)), r.Selectors.GetKey(s));
                }
            }

            AddSubjects([index], affected);
        }

        before.AddRuleReach(this, db, changes, null, affected, generated, default);
        if (_doc.Shadow.HasRoots && (changes.Removed.Count > 0 || changes.Added.Count > 0))
        {
            before.AddScopedDifferences(this, null, affected, dynamicOnly: false, default);
            before.AddScopedPseudoDifferences(this, null, generated, default);
        }

        if (reads is not null)
        {
            List<StyleRule> size = resized ? reads.SizeRules : [], scheme = recolored ? reads.SchemeRules : [];
            before.AddMediaReaders(this, size, scheme, resized, recolored, deep, default);
            AddGeneratedReaders(size.Count == 0 ? scheme : [.. size, .. scheme], generated);
        }

        affected.UnionWith(generated);
        return true;
    }

    // The elements whose pseudo-elements one of the rules styles.
    private void AddGeneratedReaders(List<StyleRule> rules, HashSet<int> affected)
    {
        var index = new RuleIndex(_engine.Db.Quirks);
        foreach (StyleRule r in rules)
        {
            for (int s = 0; s < r.Selectors!.Count; s++)
            {
                if (r.Selectors.HasPseudoElement(s))
                {
                    index.AddSelector(new RuleSel(r, s, r.Selectors.GetSpecificity(s)), r.Selectors.GetKey(s));
                }
            }
        }

        if (index.Count > 0)
        {
            AddSubjects([index], affected);
        }
    }
}

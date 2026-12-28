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

    // The styles of another state of the tree under the same rules, where the caller derives from what changed which elements the
    // selectors can answer otherwise for. Everything after that is what a restyle does. Null where the change needs more than the
    // caller's derivation: the rules gathered again, shadow trees or a match limit.
    internal RestyleResult? RestyleDerived(
        Document newDocument, StyleChange change, StyleSourceOptions options, Func<DocumentStyles, HashSet<int>?> derive, CancellationToken ct)
    {
        if (_match.Budget is not null || change.SheetsChanged || _doc.Shadow.HasRoots || newDocument.Shadow.HasRoots || _doc.Mode != newDocument.Mode
            || !string.Equals(PresentationalHints.BodyLinkColor(_doc), PresentationalHints.BodyLinkColor(newDocument), StringComparison.Ordinal))
        {
            return null;
        }

        int[]? oldToNew = OldToNewOf(newDocument, change);
        bool sameShape = SameShape(_doc, newDocument);
        if (!sameShape && oldToNew is null)
        {
            return null;
        }

        if (oldToNew is not null && sameShape && IsIdentity(oldToNew, newDocument.NodeCount))
        {
            oldToNew = null;
        }

        // A scope without a scope-start starts at its style sheet's owner node, which is looked up where the sheets were gathered.
        if (_engine.Db.HasImplicitScopes && (oldToNew is not null || !sameShape))
        {
            return null;
        }

        StyleContext context = NewContext(newDocument, change, oldToNew);
        int[]? newToOld = null;
        DocumentStyles fallback = this;
        if (oldToNew is not null)
        {
            newToOld = Inverse(oldToNew, newDocument.NodeCount);
            fallback = Remapped(newDocument, context, _engine, newToOld, oldToNew);
        }

        var view = new DocumentStyles(newDocument, context, options, _engine, fallback);
        if (!ReferenceEquals(fallback, this))
        {
            view._match.Budget = fallback._match.Budget;
        }

        HashSet<int>? affected = derive(view);
        if (affected is null)
        {
            return null;
        }

        HashSet<int>? pseudoAffected = _engine.Db.PseudoIndex.Count > 0 ? new HashSet<int>(affected) : null;
        AddContainerAttributeReach(_engine.Db, newDocument, change, affected, pseudoAffected);
        CarryFormAttributed(view, change);
        // An element removed and put back looks as before in the tree and has lost its top layer state.
        if (StateChainsChanged(view, oldToNew) || FullscreenReachChanged(view, oldToNew) || change.EndedStates is not null)
        {
            AddStateReach(view, newToOld, affected, pseudoAffected, ct);
        }

        ulong[]? customOnly = view.RunWorklist(affected, false, ct, inheritOnlyFrom: _doc, newToOld: newToOld, reinherit: MayReinherit(_engine), classify: true);
        if (pseudoAffected is not null)
        {
            view.NameControls(pseudoAffected, ref customOnly);
        }

        var changed = new List<int>(view._overlay!.Keys);
        changed.Sort();
        List<int> pseudoList = [];
        if (pseudoAffected is not null)
        {
            pseudoAffected.UnionWith(changed);
            AddHighlightReach(_engine.Db, view._doc.Arena, pseudoAffected);
            pseudoList.AddRange(pseudoAffected);
            pseudoList.Sort();
        }

        view.Flatten(changed);
        view._pseudo = _pseudo.Carry(oldToNew, pseudoAffected is null ? changed : pseudoList, null);
        var result = new RestyleResult(view, changed, false, pseudoList) { CustomPropertiesOnly = Marked(changed, customOnly) };
        return result with { ClearedContexts = ClearedBy(_context, view._context) };
    }

    // A highlight pseudo-element's style is inherited by those of the descendants, so theirs may differ with it.
    private static void AddHighlightReach(RuleDatabase db, Arena arena, HashSet<int> pseudoAffected)
    {
        if (db.PseudoIndex.ContainsKey("selection") || db.PseudoIndex.ContainsKey("spelling-error") || db.PseudoIndex.ContainsKey("grammar-error")
            || db.PseudoIndex.Keys.Any(PseudoNames.IsNamedHighlightIndex))
        {
            AddHighlightDescendants(arena, pseudoAffected);
        }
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

        if (_engine.Db.DynamicIndex.Count == 0)
        {
            return;
        }

        var candidates = new List<List<RuleSel>>();
        var was = new List<RuleSel>();
        var now = new List<RuleSel>();
        foreach (Node e in AllElements(_doc))
        {
            foreach (bool pseudo in (System.ReadOnlySpan<bool>)[false, true])
            {
                StyleEngine.MatchSet(e, _engine.Db.DynamicIndex, before._match, candidates, was, pseudo);
                StyleEngine.MatchSet(e, _engine.Db.DynamicIndex, _match, candidates, now, pseudo);
                if (!SameMatches(was, now))
                {
                    affected.Add(e.Index);
                }
            }
        }
    }
}

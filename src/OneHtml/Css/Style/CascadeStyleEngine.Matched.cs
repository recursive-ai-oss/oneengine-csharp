using System.Collections.Generic;
using System.Runtime.InteropServices;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Selectors;

namespace RecursiveAI.OneEngine;

// The selectors that matched each element when it was last cascaded. A change reaches an element through particular selectors:
// when each of those answers for it as it did then, its cascade stands and only they were matched.
public sealed partial class CascadeStyleEngine
{
    // The matches of each element, good while Update is the update that last confirmed its cascaded style.
    private readonly NodeColumn<(RuleSel[]? Rules, int Update)> _matched;

    // Elements share their matches.
    private readonly Dictionary<RuleSel[], RuleSel[]> _matchSets = new(new SameRules());

    // Queued elements that are cascaded whatever their selectors say, and the selectors that reached the others.
    private readonly HashSet<int> _must = [];
    private readonly Dictionary<int, List<RuleIndex>> _through = [];

    // Elements a flush confirmed by matching alone.
    private readonly HashSet<int> _confirmedByMatching = [];
    private readonly List<RuleSel> _now = [];
    private readonly List<List<RuleSel>> _tried = [];

    // The selectors that read a place among siblings, for the elements a change of a child list moves.
    private RuleIndex? _positional;
    private StyleEngine? _positionalOf;

    // Whether the flush in progress may confirm elements by matching.
    private bool _narrow;

    // Elements whose cascaded style a flush kept because the selectors that reached them answer as before, for the tests.
    internal int Confirmed { get; private set; }

    private void NoteMatched(Node el, List<RuleSel> matched)
    {
        if (!ReferenceEquals(el.Document, _tree))
        {
            return;
        }

        RuleSel[] rules = [];
        if (matched.Count > 0 && !_matchSets.GetAlternateLookup<System.ReadOnlySpan<RuleSel>>().TryGetValue(CollectionsMarshal.AsSpan(matched), out rules!))
        {
            if (_matchSets.Count > 4096 + Store.Count)
            {
                _matchSets.Clear();
            }

            rules = [.. matched];
            _matchSets.Add(rules, rules);
        }

        _matched[el.Index] = (rules, _update);
    }

    // After the rules are gathered again the kept matches name rules that may be gone.
    private void ForgetMatched()
    {
        for (int slot = 0; slot < Store.Count; slot++)
        {
            _matched[slot] = default;
        }

        _matchSets.Clear();
    }

    // Whether the element's last cascade is still the one it would get.
    private bool Confirms(int slot)
    {
        if (!_narrow || _must.Contains(slot) || (ParentOf(NodeOf(slot)) is { IsNull: false, IsElement: true } parent && _differs.Contains(parent.Index)))
        {
            return false;
        }

        // Nothing that changed reaches an element that is not queued.
        if (!_through.TryGetValue(slot, out List<RuleIndex>? indexes))
        {
            return true;
        }

        (RuleSel[]? rules, int update) = _matched[slot];
        if (rules is null || update != _kept[slot])
        {
            return false;
        }

        foreach (RuleIndex index in indexes)
        {
            if (!_styles!.MatchesAsBefore(NodeOf(slot), index, rules, _tried, _now))
            {
                return false;
            }
        }

        return true;
    }

    // Queues an element to be cascaded only if one of these selectors answers otherwise than it did.
    private void QueueThrough(int slot, RuleIndex index)
    {
        ref List<RuleIndex>? list = ref CollectionsMarshal.GetValueRefOrAddDefault(_through, slot, out _);
        list ??= [];
        if (!list.Contains(index))
        {
            list.Add(index);
        }

        if (_queued.Add(slot))
        {
            _work.Add(slot);
        }
    }

    private RuleIndex Positional()
    {
        StyleEngine engine = _styles!.Engine;
        if (_positional is null || !ReferenceEquals(_positionalOf, engine))
        {
            _positionalOf = engine;
            _positional = new RuleIndex(engine.Db.Quirks);
            Add(engine.Db.Shared?.Rules);
            Add(engine.Db.Rules);
        }

        return _positional;

        void Add(List<StyleRule>? rules)
        {
            foreach (StyleRule rule in rules ?? [])
            {
                SelectorList selectors = rule.Selectors!;
                for (int i = 0; i < selectors.Count; i++)
                {
                    if ((selectors.Items[i].Deps & (SelectorDependencies.Structural | SelectorDependencies.SiblingCombinator | SelectorDependencies.Empty)) != 0)
                    {
                        _positional.AddSelector(new RuleSel(rule, i, selectors.GetSpecificity(i)), selectors.GetKey(i));
                    }
                }
            }
        }
    }

    private sealed class SameRules : IEqualityComparer<RuleSel[]>, IAlternateEqualityComparer<System.ReadOnlySpan<RuleSel>, RuleSel[]>
    {
        public bool Equals(RuleSel[]? x, RuleSel[]? y) => System.MemoryExtensions.SequenceEqual<RuleSel>(x, y);

        public int GetHashCode(RuleSel[] obj) => GetHashCode((System.ReadOnlySpan<RuleSel>)obj);

        public bool Equals(System.ReadOnlySpan<RuleSel> alternate, RuleSel[] other) => System.MemoryExtensions.SequenceEqual(alternate, other);

        public int GetHashCode(System.ReadOnlySpan<RuleSel> alternate)
        {
            var hash = new System.HashCode();
            foreach (RuleSel rs in alternate)
            {
                hash.Add(rs);
            }

            return hash.ToHashCode();
        }

        public RuleSel[] Create(System.ReadOnlySpan<RuleSel> alternate) => alternate.ToArray();
    }
}

using OneRender.Style;
using RecursiveAI.OneHtml.Css;

namespace OneRender.Tree;

// CSS Animations and Transitions on the elements of an inline svg. Those elements are not part of the styled tree (the svg is replaced
// content, drawn from markup), so the ones that can move, and their ancestors up to the svg, get a slot of their own: a styled node that
// is in no child list and that no box is made from, but that has a computed style, a source element and a place for animated values.
public sealed partial class StyledTree
{
    /// <summary>The kind of a node that stands for an element inside an inline svg; it is in no child list.</summary>
    internal const byte SvgMotionKind = 253;

    /// <summary>What one svg element that can move, or the outermost svg of such a drawing, holds beside its styled node.</summary>
    internal sealed class SvgMotionState
    {
        public int Node;
        public int Owner; // the styled node of the outermost svg

        // The custom properties and the SVG properties of the element, computed: the values transitions start from and animations fall back to.
        public Dictionary<string, string> Values = new(StringComparer.Ordinal);
        public Dictionary<string, string> OldValues = new(StringComparer.Ordinal);
        public StyleId OldStyle;
        public bool Added = true; // no before-change style yet

        // For an element of the instance a use element makes (SVG 2 section 5.6): the source nodes of the use and of the element it
        // was made from, and the instance's own cascade. Such a node has no source of its own, so that its effects are not the element's.
        public int Use = -1;
        public int Element = -1;
        public ComputedStyle? Cascade;
        public SvgLengthEnv? Lengths;

        // What the running effects show now, as the drawing takes it; null when they show nothing.
        public Dictionary<string, string>? Animated;
        public StyleId AnimatedStyle;
        public bool Transforms, TransformDeclared, OriginDeclared;
    }

    private Dictionary<int, SvgMotionState>? _svgStates;
    private readonly Dictionary<int, int> _svgBySource = [];
    private readonly Dictionary<int, List<int>> _svgByOwner = [];

    /// <summary>True when some element of an inline svg can move.</summary>
    internal bool HasSvgMotion => _svgStates is { Count: > 0 };

    /// <summary>The nodes whose style was computed again since transitions and animations last looked.</summary>
    internal List<int> SvgRestyled { get; } = [];

    /// <summary>The source elements of nodes that left their drawing since transitions and animations last looked.</summary>
    internal List<int> SvgDropped { get; } = [];

    /// <summary>The outermost svg elements whose animated values differ from what their markup was last made with.</summary>
    internal List<int> SvgDirty { get; } = [];

    private readonly HashSet<int> _svgDirtySet = [];

    internal SvgMotionState? SvgStateOf(int node) => _svgStates is { } s && s.TryGetValue(node, out SvgMotionState? state) ? state : null;

    /// <summary>The motion node of an element inside an svg, or -1.</summary>
    internal int SvgMotionNodeOf(int sourceIndex) => _svgBySource.Count > 0 && _svgBySource.TryGetValue(sourceIndex, out int n) ? n : -1;

    /// <summary>The node that has the box an element's effects show in: the svg of a motion node, else the node itself.</summary>
    internal int BoxNodeOf(int node) => (uint)node < (uint)_count && _kind[node] == SvgMotionKind && SvgStateOf(node) is { } s ? s.Owner : node;

    internal List<int>? SvgNodesOf(int owner) => _svgByOwner.GetValueOrDefault(owner);

    internal SvgMotionState? AddSvgMotionNode(int owner, int parent, StyleId style, int sourceIndex)
    {
        int i = NewNode(StyledNodeKind.Element, -1, style, -1, detached: true);
        if (i < 0)
        {
            return null;
        }

        _kind[i] = SvgMotionKind;
        _parent[i] = parent;
        _depth[i] = _depth[parent] + 1;
        _source[i] = sourceIndex;
        var state = new SvgMotionState { Node = i, Owner = owner, OldStyle = style };
        (_svgStates ??= [])[i] = state;
        if (sourceIndex >= 0)
        {
            _svgBySource[sourceIndex] = i;
        }

        if (!_svgByOwner.TryGetValue(owner, out List<int>? nodes))
        {
            _svgByOwner[owner] = nodes = [];
        }

        nodes.Add(i);
        return state;
    }

    // The nodes of use instances, by use and element, and by drawing the use elements that have them.
    private readonly Dictionary<(int Use, int Element), int> _svgInstances = [];
    private readonly Dictionary<int, List<int>> _svgMovingUses = [];

    internal int SvgInstanceNodeOf(int use, int element) => _svgInstances.TryGetValue((use, element), out int n) ? n : -1;

    internal List<int>? SvgMovingUses(int owner) => _svgMovingUses.GetValueOrDefault(owner);

    internal SvgMotionState? AddSvgInstanceNode(int owner, int parent, StyleId style, int use, int element)
    {
        if (AddSvgMotionNode(owner, parent, style, -1) is not { } state)
        {
            return null;
        }

        (state.Use, state.Element) = (use, element);
        _svgInstances[(use, element)] = state.Node;
        return state;
    }

    // What a drawing's use instances are now; nodes of the drawing's instances that are not among those kept go.
    internal void KeepSvgInstances(int owner, HashSet<int> kept, List<int> uses)
    {
        if (uses.Count > 0)
        {
            _svgMovingUses[owner] = uses;
        }
        else
        {
            _svgMovingUses.Remove(owner);
        }

        if (_svgByOwner.TryGetValue(owner, out List<int>? nodes))
        {
            foreach (int node in nodes.ToArray())
            {
                if (SvgStateOf(node) is { Use: >= 0 } && !kept.Contains(node))
                {
                    RemoveSvgMotionNode(node);
                }
            }
        }
    }

    // The outermost svg has its styled node already; only its SVG property values are kept beside it.
    internal SvgMotionState SvgRootState(int node)
    {
        _svgStates ??= [];
        if (!_svgStates.TryGetValue(node, out SvgMotionState? state))
        {
            _svgStates[node] = state = new SvgMotionState { Node = node, Owner = node, OldStyle = new StyleId(_style[node]) };
        }

        return state;
    }

    // A drawing built again in the same tree takes over the nodes of its elements, and so their effects and before-change styles.
    internal void MoveSvgMotionNode(SvgMotionState state, int owner, int parent)
    {
        _svgByOwner.GetValueOrDefault(state.Owner)?.Remove(state.Node);
        state.Owner = owner;
        _parent[state.Node] = parent;
        _depth[state.Node] = _depth[parent] + 1;
        if (!_svgByOwner.TryGetValue(owner, out List<int>? nodes))
        {
            _svgByOwner[owner] = nodes = [];
        }

        nodes.Add(state.Node);
    }

    /// <summary>Removes the inner nodes of a drawing whose source element is not among those kept.</summary>
    internal void KeepSvgNodes(int owner, HashSet<int> sources)
    {
        if (!_svgByOwner.TryGetValue(owner, out List<int>? nodes))
        {
            return;
        }

        // The list is taken out while its nodes go, so that each removal does not search it.
        _svgByOwner.Remove(owner);
        var kept = new List<int>(nodes.Count);
        foreach (int node in nodes)
        {
            if (sources.Contains(_source[node]) || SvgStateOf(node) is { Use: >= 0 })
            {
                kept.Add(node);
            }
            else
            {
                RemoveSvgMotionNode(node);
            }
        }

        _svgByOwner[owner] = kept;
    }

    internal void RemoveSvgMotionNode(int node)
    {
        if (SvgStateOf(node) is not { } state)
        {
            return;
        }

        _svgStates!.Remove(node);
        if (state.Owner == node)
        {
            return;
        }

        if (_source[node] >= 0)
        {
            SvgDropped.Add(_source[node]);
        }

        if (_svgBySource.TryGetValue(_source[node], out int n) && n == node)
        {
            _svgBySource.Remove(_source[node]);
        }

        if (state.Use >= 0 && SvgInstanceNodeOf(state.Use, state.Element) == node)
        {
            _svgInstances.Remove((state.Use, state.Element));
        }

        _svgByOwner.GetValueOrDefault(state.Owner)?.Remove(node);
        FreeSlot(node);
    }

    private void RemoveSvgMotionOf(int owner)
    {
        _svgMovingUses.Remove(owner);
        if (_svgByOwner.Remove(owner, out List<int>? nodes))
        {
            foreach (int node in nodes)
            {
                RemoveSvgMotionNode(node);
            }
        }

        RemoveSvgMotionNode(owner);
    }

    // The inline svgs whose markup paints with currentColor, by styled node, and the colour it was made with. An animation or transition
    // of `color` above one of them changes the colour of its row and nothing else (CSS Color 4 section 4.4), so the markup has to follow.
    private readonly Dictionary<int, ColorValue> _svgInk = [];

    /// <summary>How often the markup of a drawing was made again outside a restyle.</summary>
    internal int SvgRemakes { get; set; }

    /// <summary>How often the filters, clip paths and masks of the drawings were read again: what refers to them is then painted anew.</summary>
    internal int SvgDefsVersion { get; set; }

    /// <summary>Records what a drawing's markup was made with; only one that says currentColor depends on it.</summary>
    // What each inline svg that has been written again was last written from, by styled node.
    private Dictionary<int, SvgWriteCache>? _svgWrites;

    internal SvgWriteCache? SvgWritesOf(int node) => _svgWrites?.GetValueOrDefault(node);

    /// <summary>Keeps what the svg is written from as of now: a drawing changed once is likely to change again.</summary>
    internal void KeepSvgWrites(int node) => (_svgWrites ??= []).TryAdd(node, new SvgWriteCache());

    internal void NoteSvgInk(int node, string? markup, ColorValue color)
    {
        if (markup is not null && markup.Contains("currentColor", StringComparison.OrdinalIgnoreCase))
        {
            _svgInk[node] = color;
        }
        else
        {
            _svgInk.Remove(node);
        }
    }

    /// <summary>Marks the drawings whose node shows another colour than their markup was made with. Allocates nothing when none does.</summary>
    internal void MarkRecolouredSvgs()
    {
        foreach (KeyValuePair<int, ColorValue> ink in _svgInk)
        {
            if (!IsFreeSlot(ink.Key) && !Styles[StyleOf(ink.Key)].Color.Equals(ink.Value))
            {
                MarkSvgDirty(ink.Key);
            }
        }
    }

    internal void MarkSvgDirty(int owner)
    {
        if (_svgDirtySet.Add(owner))
        {
            SvgDirty.Add(owner);
        }
    }

    private void ClearSvgMotion()
    {
        _svgInk.Clear();
        _svgStates = null;
        _svgBySource.Clear();
        _svgByOwner.Clear();
        _svgInstances.Clear();
        _svgMovingUses.Clear();
        SvgRestyled.Clear();
        SvgDropped.Clear();
        SvgSettled();
    }

    /// <summary>The dirty drawings have been made again.</summary>
    internal void SvgSettled()
    {
        SvgDirty.Clear();
        _svgDirtySet.Clear();
    }

    // After the document's nodes were renumbered (the slots' own source indices have moved already).
    private void RemapSvgMotion(ReadOnlySpan<int> oldToNew)
    {
        RemapSvgInstances(oldToNew);
        if (_svgBySource.Count == 0)
        {
            return;
        }

        _svgBySource.Clear();
        foreach (KeyValuePair<int, SvgMotionState> kv in _svgStates!)
        {
            if (kv.Value.Owner != kv.Key && _source[kv.Key] >= 0)
            {
                _svgBySource[_source[kv.Key]] = kv.Key;
            }
        }
    }

    // An instance whose use or element is gone keeps an id that names nothing until its drawing is read again, which drops it.
    private void RemapSvgInstances(ReadOnlySpan<int> oldToNew)
    {
        if (_svgInstances.Count == 0)
        {
            return;
        }

        _svgInstances.Clear();
        foreach (SvgMotionState state in _svgStates!.Values)
        {
            if (state.Use >= 0)
            {
                state.Use = state.Use < oldToNew.Length ? oldToNew[state.Use] : -1;
                state.Element = state.Element >= 0 && state.Element < oldToNew.Length ? oldToNew[state.Element] : -1;
                if (state.Use >= 0 && state.Element >= 0)
                {
                    _svgInstances[(state.Use, state.Element)] = state.Node;
                }
                else
                {
                    state.Use = int.MaxValue;
                }
            }
        }

        foreach (List<int> uses in _svgMovingUses.Values)
        {
            for (int i = uses.Count - 1; i >= 0; i--)
            {
                int moved = uses[i] < oldToNew.Length ? oldToNew[uses[i]] : -1;
                if (moved >= 0)
                {
                    uses[i] = moved;
                }
                else
                {
                    uses.RemoveAt(i);
                }
            }
        }
    }

    private void MarkSvgStyles(StyleTable table)
    {
        if (_svgStates is not null)
        {
            foreach (SvgMotionState s in _svgStates.Values)
            {
                table.Mark(s.OldStyle.Index);
            }
        }
    }

    /// <summary>Records what the effects of a node show now; true, and the svg listed as dirty, when the drawing must be made again.</summary>
    internal bool SetSvgAnimated(SvgMotionState state, Dictionary<string, string>? values, StyleId style, bool transforms)
    {
        bool same = state.Transforms == transforms && state.AnimatedStyle.Equals(style) && Same(state.Animated, values);
        if (same)
        {
            return false;
        }

        state.Animated = values;
        state.AnimatedStyle = style;
        state.Transforms = transforms;
        if (_svgDirtySet.Add(state.Owner))
        {
            SvgDirty.Add(state.Owner);
        }

        return true;
    }

    private static bool Same(Dictionary<string, string>? a, Dictionary<string, string>? b) =>
        a is null || b is null ? ReferenceEquals(a, b) : a.Count == b.Count && SameEntries(a, b);
}

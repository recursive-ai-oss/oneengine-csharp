using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Selectors;
using OneRender.Style;

namespace RecursiveAI.OneEngine;

// What a flush computes again and which dirt it leaves. The change record says what happened; the cascade's rules say which other
// elements that reaches. Each of those is cascaded again and keeps its old style object when the same declarations win over the
// same parent style; where the object is new, the element is converted and compared (ComputedStyle.Difference) and its children
// follow. The derivation only has to name the elements whose own rules may differ: inheritance follows from the objects.
public sealed partial class CascadeStyleEngine
{
    private const Dirt StyleDirt = Dirt.Style | Dirt.StyleSubtree;

    // Elements with each state the cascade follows, as the change record told.
    private readonly HashSet<int> _hovered = [];
    private readonly HashSet<int> _activated = [];
    private readonly HashSet<int> _focused = [];
    private readonly HashSet<int> _targeted = [];

    // The cascaded style each slot had when last asked for, and the update at which it was last confirmed.
    private readonly NodeColumn<OneHtml.Css.ComputedStyle?> _cascaded;
    private readonly NodeColumn<int> _kept;
    private int _update = 1;

    // What this flush has to look at.
    private readonly List<int> _work = [];
    private readonly HashSet<int> _queued = [];
    private readonly HashSet<int> _deepened = [];
    private readonly Stack<int> _walk = new();
    private readonly List<int> _path = [];
    private readonly HashSet<int> _affected = [];

    // Those whose cascaded style this update found to be another object.
    private readonly HashSet<int> _differs = [];

    // What the change record named since the last flush.
    private readonly List<(int Slot, Atom Name, string? Old)> _attributes = [];
    private readonly List<(int Slot, int Parent, bool Inserted)> _moves = [];
    private readonly List<int> _texts = [];
    private readonly List<int> _states = [];

    // Where :hover, :active, focus and :target stood at the last update.
    private Holders _holders;

    private readonly record struct Holders(NodeId Hover, NodeId Active, NodeId Focus, NodeId Target, bool FocusVisible);

    private StyleContext? _nextContext;
    private bool _gather;
    private bool _all;
    private bool _forms;
    private bool _convertAll;

    // The table was emptied: the ids the slots hold say nothing about what they showed.
    private bool _emptied;

    // The record lost entries: what changed is unknown.
    private bool _lost;

    // Elements whose whole subtree is cascaded anew.
    private readonly HashSet<int> _deep = [];

    private const ElementState Pointed = ElementState.Hover | ElementState.Active | ElementState.Focus | ElementState.FocusVisible | ElementState.Target;

    private static readonly HashSet<string> s_stateAttributes = new(StringComparer.Ordinal)
    {
        "autofocus", "checked", "contenteditable", "content", "controls", "default", "dir", "disabled", "for", "form", "href", "inert", "kind", "lang", "list",
        "max", "maxlength", "min", "minlength", "multiple", "name", "novalidate", "open", "pattern", "placeholder", "popover", "readonly", "required",
        "selected", "size", "src", "step", "switch", "type", "value", "xml:lang",
    };

    // Subtrees to look through once everything is derived: only elements a selector of a list could have as its subject are queued.
    private readonly Dictionary<(int Root, bool ChildrenOnly), List<RuleIndex>> _searches = [];
    private readonly List<RuleIndex> _everywhere = [];
    private readonly List<List<RuleSel>> _candidates = [];

    // The shadow hosts the rules were last gathered with, and those that are new since.
    private readonly HashSet<NodeId> _hosts = [], _hostsNow = [];
    private readonly List<int> _newHosts = [];

    // Elements converted again and elements cascaded again by flushes, for the tests.
    internal int Restyled { get; private set; }

    internal int Visited { get; private set; }

    /// <summary>
    /// Sets the media environment the document is styled in. The next flush restyles under it and marks what changed.
    /// </summary>
    /// <param name="context">
    /// The media environment. Element states come from <see cref="NodeStore.SetState"/>, form states from
    /// <c>MutableDocument.SetFormState</c>.
    /// </param>
    public void SetContext(StyleContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        _nextContext = context;
        Store.NoteEnvironment();
    }

    /// <inheritdoc/>
    public void Flush(int slot)
    {
        if (IsStale)
        {
            Update();
        }

        EnsureStyle(slot);
    }

    private void Update()
    {
        bool first = _styles is null;
        bool treeMoved = !first && _document.TreeVersion != _treeVersion;
        bool recorded = ReadRecord();
        // The rules lose a sheet with the element that carries it.
        // The page's color schemes are read from a meta element and are part of every value.
        bool gather = _gather || first || (_moves.Count > 0 && LostSource())
            || (!first && (treeMoved || _attributes.Count > 0) && PageColorScheme.Of(_document.CascadeDocument()) != (byte)_styles!.PageSchemes);
        if (!gather && !first && !treeMoved && TryRestyleStates())
        {
            return;
        }

        _live = null;
        if (_nextContext is { } next)
        {
            (_context, _nextContext) = (next, null);
        }

        DocumentStyles? earlier = _styles;
        Document tree = _document.CascadeDocument();
        _tree = tree;

        // The rules name the trees of shadow roots. A new tree changes nothing outside its host.
        FindNewHosts(tree);
        // A change of the tree that the record does not name (a manual slot assignment) can have changed anything.
        _all |= (treeMoved && !recorded && _newHosts.Count == 0) || (treeMoved && tree.ManualSlotAssignments is not null);
        bool regathered = gather;
        gather |= _newHosts.Count > 0;
        StyleContext plain = WithHostStates(WithFedFormState(tree, WithContainerSizes(tree, _document.CascadeContext(tree, _context))));
        Holders before = _holders;
        _holders = FindHolders();
        StyleContext context = WithStates(plain, _holders);
        _styles = gather
            ? DocumentStyles.Gathered(tree, context, _document.CascadeSourceOptions(tree, _options ?? new StyleSourceOptions()), earlier)
            : earlier!.Over(tree, context);
        _styles.SetCustomElementProbe(_document.CascadeProbe);
        _styles.Engine.Matched = NoteMatched;
        if (gather)
        {
            FindSources();
            ForgetTyped();
            ForgetMatched();
        }

        _update++;
        _differs.Clear();
        _cursor = Store.StyleCursor = Store.Changes.Version;
        _treeVersion = _document.TreeVersion;
        // No id is held here but the slots' own, so rows no slot has any more can go.
        Store.Styles.ReclaimIfNeeded();
        (bool resized, bool recolored) = SetEnvironment(tree, !first);
        if (!first && !_all)
        {
            if (regathered)
            {
                bool moved = _attributes.Count + _moves.Count + _texts.Count + _states.Count > 0;
                _all = _lost || !_styles.TryReachAfterGather(earlier!, resized, recolored, moved, _affected, _deep);
            }
            else
            {
                _all = resized || recolored;
            }

            QueueReached();
        }

        SetRootEnvironment(!first);
        if (!first)
        {
            QueueHostStates();
            if (!_all && _holders != before)
            {
                DeriveHolders(WithStates(plain, before), before);
            }

            QueueResized();
            _narrow = !regathered && _newHosts.Count == 0 && !_styles.LimitsMatching;
            Restyle();
        }

        _newHosts.Clear();
        _searches.Clear();
        _everywhere.Clear();
        _resized.Clear();
        ForgetHostChanges();
        _attributes.Clear();
        _moves.Clear();
        _texts.Clear();
        _states.Clear();
        _work.Clear();
        _queued.Clear();
        _must.Clear();
        _through.Clear();
        _confirmedByMatching.Clear();
        _deepened.Clear();
        _differs.Clear();
        _narrow = false;
        _gather = _all = _forms = _convertAll = _emptied = _lost = false;
        CleanStyleBits();
    }

    // Hosts that were not connected the last time, whether the tree is new or back in the document.
    private void FindNewHosts(Document tree)
    {
        _hostsNow.Clear();
        foreach (int host in tree.Shadow.Hosts)
        {
            if (_document.IsConnectedSlot(host))
            {
                NodeId id = Store.IdOf(host);
                _hostsNow.Add(id);
                if (!_hosts.Contains(id))
                {
                    _newHosts.Add(host);
                }
            }
        }

        _hosts.Clear();
        _hosts.UnionWith(_hostsNow);
    }

    // Takes in what happened since the last read. False when nothing was recorded.
    private bool ReadRecord()
    {
        bool any = false;
        while (true)
        {
            ChangeRead read = Store.Changes.Read(ref _cursor, out Change change);
            if (read == ChangeRead.End)
            {
                return any;
            }

            any = true;
            if (read == ChangeRead.Lost)
            {
                // What was missed is unknown: the cascade starts again from the document.
                _gather = _lost = true;
                for (int slot = 0; slot < Store.Count; slot++)
                {
                    NoteState(slot);
                }

                return any;
            }

            if (change.Kind is ChangeKind.Sheets or ChangeKind.Environment)
            {
                _gather = true;
                continue;
            }

            bool alive = Store.IsAlive(change.Node);
            int node = change.Node.Slot;
            switch (change.Kind)
            {
                case ChangeKind.Inserted:
                    _gather = _gather || (alive && HasSource(node)) || IsSourceParent(change.Parent);
                    if (alive)
                    {
                        _moves.Add((node, change.Parent, true));
                    }

                    break;
                case ChangeKind.Removed:
                    _gather = _gather || IsSourceParent(change.Parent);
                    _moves.Add((alive ? node : -1, change.Parent, false));
                    break;
                case ChangeKind.Attribute:
                    _gather = _gather || _sources.Contains(change.Node);
                    if (alive)
                    {
                        string? old = change.OldLength < 0 ? null : Store.Changes.OldValue(_cursor, change).ToString();
                        _attributes.Add((node, change.Name, old));
                    }

                    break;
                case ChangeKind.Text:
                    if (alive && Store.Parent(node) is int parent and >= 0)
                    {
                        _gather = _gather || _sources.Contains(Store.IdOf(parent));
                        _texts.Add(parent);
                    }

                    break;
                case ChangeKind.State:
                    if (alive)
                    {
                        NoteState(node);
                        // Where :hover and the like stand is compared by matching; anything else is derived from the rules.
                        ElementState was = (ElementState)change.Detail, now = Store.State(node);
                        if (was == now || ((was ^ now) & ~Pointed) != 0)
                        {
                            _states.Add(node);
                        }
                    }

                    break;
                default:
                    break;
            }
        }
    }

    // The text of a style element is its sheet.
    private bool IsSourceParent(int parent) => parent >= 0 && _sources.Contains(Store.IdOf(parent));

    private bool LostSource()
    {
        foreach (NodeId source in _sources)
        {
            if (!Store.IsAlive(source) || !_document.IsConnectedSlot(source.Slot))
            {
                return true;
            }
        }

        return false;
    }

    private void NoteState(int slot)
    {
        ElementState state = Store.IsElement(slot) ? Store.State(slot) : ElementState.None;
        Note(_hovered, ElementState.Hover);
        Note(_activated, ElementState.Active);
        Note(_focused, ElementState.Focus);
        Note(_targeted, ElementState.Target);

        void Note(HashSet<int> set, ElementState bit)
        {
            if ((state & bit) != 0)
            {
                set.Add(slot);
            }
            else
            {
                set.Remove(slot);
            }
        }
    }

    // The element a state points at: the deepest that has it, since :hover and :active also match the ancestors (Selectors 4 section 9).
    private Node Holder(HashSet<int> set, ElementState bit)
    {
        Node best = default;
        int bestDepth = -1;
        foreach (int slot in set)
        {
            Node node = Store.IsElement(slot) && (Store.State(slot) & bit) != 0 ? NodeOf(slot) : default;
            if (node.IsNull)
            {
                continue;
            }

            int depth = 0;
            for (Node p = node.FlatParent; !p.IsNull; p = p.FlatParent)
            {
                depth++;
            }

            if (depth > bestDepth)
            {
                (best, bestDepth) = (node, depth);
            }
        }

        return best;
    }

    private Holders FindHolders()
    {
        Node focus = Holder(_focused, ElementState.Focus);
        return new Holders(
            IdOf(Holder(_hovered, ElementState.Hover)), IdOf(Holder(_activated, ElementState.Active)), IdOf(focus), IdOf(Holder(_targeted, ElementState.Target)),
            !focus.IsNull && (Store.State(focus.Index) & ElementState.FocusVisible) != 0);
    }

    private NodeId IdOf(Node node) => node.IsNull ? default : Store.IdOf(node.Index);

    private Node Held(NodeId id) => Store.IsAlive(id) ? NodeOf(id.Slot) : default;

    // The states given to the store, over what the document and the context already say.
    private StyleContext WithStates(StyleContext context, Holders holders)
    {
        Node hover = Held(holders.Hover), active = Held(holders.Active), focus = Held(holders.Focus), target = Held(holders.Target);
        if (hover.IsNull && active.IsNull && focus.IsNull && target.IsNull)
        {
            return context;
        }

        return context with
        {
            Hover = hover.IsNull ? context.Hover : hover,
            Active = active.IsNull ? context.Active : active,
            Focus = focus.IsNull ? context.Focus : focus,
            FocusSource = focus.IsNull ? context.FocusSource : holders.FocusVisible ? FocusSource.Keyboard : FocusSource.PointingDevice,
            Target = target.IsNull ? context.Target : target,
        };
    }

    // A state moved: the elements whose rules match differently under the old states and the new, over the tree as it is now.
    private void DeriveHolders(StyleContext old, Holders before)
    {
        // A holder that has left the tree took what it matched with it, and no context can name it now.
        foreach (NodeId id in (ReadOnlySpan<NodeId>)[before.Hover, before.Active, before.Focus, before.Target])
        {
            if (!id.IsNone && Held(id).IsNull)
            {
                _all |= !_styles!.TryStateSubjects(_affected);
                break;
            }
        }

        _styles!.StateDifferences(old, _affected);
        QueueReached();
    }

    private void QueueReached()
    {
        foreach (int slot in _affected)
        {
            Queue(slot);
        }

        // Nothing cascaded before is kept below these.
        foreach (int root in _deep)
        {
            _walk.Push(root);
            while (_walk.TryPop(out int slot))
            {
                if (_cascaded[slot] is { } was)
                {
                    _previous?.TryAdd(slot, was);
                    _cascaded[slot] = null;
                }

                if (Store.IsElement(slot) && Store.ShadowRoot(slot) is >= 0 and int shadow)
                {
                    _walk.Push(shadow);
                }

                for (int c = Store.FirstChild(slot); c >= 0; c = Store.NextSibling(c))
                {
                    _walk.Push(c);
                }
            }

            QueueSubtree(root);
        }

        _affected.Clear();
        _deep.Clear();
    }

    // The viewport and preferences the computed values are made under. After a change the table keeps its rows, so old and new
    // compare. Says whether the size or the color scheme moved, which only some elements read; anything else is read by all.
    private (bool Resized, bool Recolored) SetEnvironment(Document tree, bool shown)
    {
        StyleTable table = Store.Styles;
        MediaFeatures media = _context.Media;
        bool dark = media.ColorScheme == PrefersColorScheme.Dark;
        double width = Math.Max(0, media.Width), height = Math.Max(0, media.Height);
        double ratio = media.DevicePixelRatio > 0 && double.IsFinite(media.DevicePixelRatio) ? media.DevicePixelRatio : 1;
        bool resized = shown && (width != table.ViewportWidth || height != table.ViewportHeight);
        bool recolored = shown && dark != table.PrefersDarkScheme;
        bool other = shown && (media.ForcedColors != table.ForcedColors || ratio != table.DevicePixelRatio);
        if (resized || recolored || other || !shown)
        {
            table.SetEnvironmentKeepingRows(width, height, dark, media.ForcedColors, ratio);
            ForgetTyped();
            _all |= other;
            _convertAll |= other;
        }

        table.QuirkyLengths = tree.Mode == QuirksMode.Quirks;
        table.PageSchemes = _styles!.PageSchemes;
        // A table that something else emptied says nothing about what the slots showed.
        if (table.Generation != _tableGeneration)
        {
            _tableGeneration = table.Generation;
            ForgetTyped();
            _emptied = shown;
            _all |= shown;
            _convertAll |= shown;
        }

        return (resized, recolored);
    }

    // The root's values decide what rem and the other root units mean to every other element.
    private void SetRootEnvironment(bool shown)
    {
        Node root = _tree!.DocumentElement;
        if (root.IsNull)
        {
            return;
        }

        Cascaded(root);
        StyleTable table = Store.Styles;
        table.NoteRoot(Typed(root));
        if (table.RootEnvironment != _root)
        {
            _root = table.RootEnvironment;
            ForgetTyped();
            _all |= shown;
            _convertAll |= shown;
        }
    }

    // The element's cascaded style, the same object as before when nothing it is built from changed. Those it inherits from
    // are confirmed first, so that the objects compare.
    private OneHtml.Css.ComputedStyle Cascaded(Node element)
    {
        _path.Clear();
        for (Node at = element; !at.IsNull && at.IsElement && _kept[at.Index] != _update; at = ParentOf(at))
        {
            _path.Add(at.Index);
        }

        for (int i = _path.Count - 1; i >= 0; i--)
        {
            int slot = _path[i];
            OneHtml.Css.ComputedStyle? earlier = _cascaded[slot];
            OneHtml.Css.ComputedStyle now;
            if (earlier is not null && _live is null && Confirms(slot))
            {
                now = earlier;
                _styles!.Adopt(slot, now);
                (RuleSel[]? rules, int update) = _matched[slot];
                _matched[slot] = (rules, update == _kept[slot] ? _update : 0);
                if (_through.ContainsKey(slot))
                {
                    Confirmed++;
                    _confirmedByMatching.Add(slot);
                }
            }
            else
            {
                now = _live?.GetStyle(slot) ?? _styles!.Keep(slot, earlier);
            }

            _cascaded[slot] = now;
            _kept[slot] = _update;
            if (earlier is not null && !ReferenceEquals(earlier, now))
            {
                _differs.Add(slot);
                Queue(slot);
                _previous?.TryAdd(slot, earlier);
            }
        }

        return _cascaded[element.Index]!;
    }

    private void Queue(int slot)
    {
        _must.Add(slot);
        if (_queued.Add(slot))
        {
            _work.Add(slot);
        }
    }

    private void Restyle()
    {
        if (!_all)
        {
            foreach (int host in _newHosts)
            {
                QueueSubtree(host);
            }

            Derive();
        }

        if (_all)
        {
            QueueSubtree(0);
        }
        else if (_forms)
        {
            QueueForms();
        }

        if (!_all)
        {
            Search();
        }

        // The list grows as changed styles reach children.
        for (int i = 0; i < _work.Count; i++)
        {
            Restyle(_work[i]);
        }
    }

    private void Derive()
    {
        foreach (int slot in _states)
        {
            if (Store.IsElement(slot))
            {
                Queue(slot);
                _forms |= IsFormName(Store.Atoms.NameOf(Store.Name(slot)));
                ApplyState(slot);
            }
        }

        foreach ((int slot, Atom name, string? old) in _attributes)
        {
            DeriveAttribute(slot, Store.Atoms.NameOf(name), old);
        }

        foreach ((int slot, int parent, bool inserted) in _moves)
        {
            if (slot >= 0 && inserted)
            {
                QueueSubtree(slot);
                _forms |= HoldsForm(slot);
            }
            else if (slot >= 0)
            {
                _forms |= HoldsForm(slot);
                if (NodeOf(slot).IsNull)
                {
                    Retire(slot);
                }
            }

            DeriveShape(parent);
            if (_document.HasShadowRoots)
            {
                DeriveAssignment(slot, parent);
            }
        }

        foreach (int parent in _texts)
        {
            if (!Store.IsElement(parent))
            {
                continue;
            }

            Queue(parent);
            Apply(parent, FeatureKind.Empty, string.Empty);
            if (Store.Parent(parent) is int up and >= 0)
            {
                DeriveShape(up, ownChildren: false);
            }

            DeriveDirection(parent);
            _forms |= HoldsFormValue(parent);
        }

    }

    private void DeriveAttribute(int slot, string name, string? old)
    {
        Node node = NodeOf(slot);
        if (node.IsNull)
        {
            return;
        }

        Queue(slot);
        string lower = name.ToLowerInvariant();
        Apply(slot, FeatureKind.Attribute, lower);
        string? now = node.GetAttribute(name);
        if (lower == "class")
        {
            ApplyTokens(slot, old, now);
            ApplyTokens(slot, now, old);
        }
        else if (lower == "id")
        {
            if (old is { Length: > 0 })
            {
                Apply(slot, FeatureKind.Id, old.ToLowerInvariant());
            }

            if (now is { Length: > 0 })
            {
                Apply(slot, FeatureKind.Id, now.ToLowerInvariant());
            }
        }
        else if (_document.HasShadowRoots && lower == "exportparts")
        {
            // ::part() rules outside reach the parts of the trees inside; a part's own change is the element's own.
            QueueCross(slot);
        }
        else if (_document.HasShadowRoots && lower == "slot")
        {
            QueueSubtree(slot);
            QueueFallbacks(Store.Parent(slot));
        }
        else if (lower == "name" && node.LocalName == "slot" && HostOf(slot) is >= 0 and int host)
        {
            QueueSubtree(host);
        }

        // Presentational hints and inherited languages reach below the element. A MathML script's accents are hints on its children.
        if (lower is "dir" or "lang" or "xml:lang" || node.LocalName is "table" or "colgroup" || (lower is "accent" or "accentunder" && node.Namespace == ElementNamespace.MathMl))
        {
            QueueSubtree(slot);
        }

        if (s_stateAttributes.Contains(lower))
        {
            ApplyState(slot);
            _forms |= IsFormName(node.LocalName) || HoldsForm(slot);
        }
    }

    // Tokens of one list that the other does not have.
    private void ApplyTokens(int slot, string? tokens, string? without)
    {
        if (tokens is null)
        {
            return;
        }

        var other = new HashSet<string>((without ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries), StringComparer.Ordinal);
        foreach (string token in tokens.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            if (!other.Contains(token))
            {
                Apply(slot, FeatureKind.Class, token.ToLowerInvariant());
            }
        }
    }

    // Children came or went: what the rules say of the ones that stayed, and of the parent.
    private void DeriveShape(int parent, bool ownChildren = true)
    {
        // The parent of the top of a shadow tree is its root, which is not an element: the elements beside are its children.
        if (parent < 0 || (Store.IsElement(parent) && NodeOf(parent).IsNull))
        {
            return;
        }

        bool element = Store.IsElement(parent);
        if (ownChildren && Has())
        {
            ApplyHas(parent);
        }

        if (ownChildren && element)
        {
            QueueThrough(parent, Positional());
            Apply(parent, FeatureKind.Empty, string.Empty);
        }

        // The children of some MathML elements have hints by their place (PresentationalHints).
        if (ownChildren && element && NodeOf(parent).Namespace == ElementNamespace.MathMl && PresentationalHints.StylesByPlace(NodeOf(parent).LocalName))
        {
            for (int c = Store.FirstChild(parent); c >= 0; c = Store.NextSibling(c))
            {
                if (Store.IsElement(c))
                {
                    Queue(c);
                }
            }
        }

        StyleEngine engine = _styles!.Engine;
        // sibling-index() and sibling-count() read the place among siblings, which no selector says.
        if (engine.UsesStructure || engine.CountsTree)
        {
            for (int c = Store.FirstChild(parent); c >= 0; c = Store.NextSibling(c))
            {
                if (engine.CountsTree)
                {
                    QueueSubtree(c);
                }
                else if (engine.UsesStructureBelow)
                {
                    QueueMoved(c);
                }
                else if (Store.IsElement(c))
                {
                    QueueThrough(c, Positional());
                }
            }
        }

        if (ownChildren && element)
        {
            DeriveDirection(parent);
            _forms |= HoldsFormValue(parent);
        }
    }

    // Something came or went below the parent: every :has() that can hold there, the anchor being at or above it, or beside
    // one of those.
    private void ApplyHas(int parent)
    {
        InvalidationMap map = _styles!.Engine.Db.Invalidation;
        foreach (bool pseudo in (ReadOnlySpan<bool>)[false, true])
        {
            foreach (Invalidation set in map.Get(FeatureKind.Has, string.Empty, pseudo))
            {
                if (set.Reach.Outside || set.Reach.Up >= 3)
                {
                    Anywhere(set);

                    continue;
                }

                // A later sibling relation: the anchor may stand beside what came or went.
                if (set.Reach.Up == 2)
                {
                    for (int c = Store.FirstChild(parent); c >= 0; c = Store.NextSibling(c))
                    {
                        From(c, set, anchored: true);
                    }
                }

                FromAbove(parent, set, depth: 0);
            }
        }
    }

    // Which light children a shadow tree's slots take, and so what they inherit, changes with the slots in it.
    private void DeriveAssignment(int slot, int parent)
    {
        if (parent < 0)
        {
            return;
        }

        if (HostOf(parent) is >= 0 and int host && (slot < 0 || HoldsSlot(slot)))
        {
            QueueSubtree(host);
        }

        QueueFallbacks(parent);
    }

    // Whether a slot's own children show, and inherit from it, depends on the host's children filling it or not.
    private void QueueFallbacks(int host)
    {
        if (!Store.IsElement(host) || Store.ShadowRoot(host) is not (>= 0 and int shadow))
        {
            return;
        }

        for (int at = shadow; at >= 0; at = Next(at, shadow))
        {
            if (Store.IsElement(at) && Store.Atoms.NameOf(Store.Name(at)) == "slot")
            {
                for (int c = Store.FirstChild(at); c >= 0; c = Store.NextSibling(c))
                {
                    QueueSubtree(c);
                }
            }
        }
    }

    // The host of the shadow tree a node is in, or -1.
    private int HostOf(int slot)
    {
        while (Store.Parent(slot) is int up and >= 0)
        {
            slot = up;
        }

        if (slot != 0)
        {
            foreach (int host in _tree!.Shadow.Hosts)
            {
                if (Store.ShadowRoot(host) == slot)
                {
                    return host;
                }
            }
        }

        return -1;
    }

    private bool HoldsSlot(int root)
    {
        for (int at = root; at >= 0; at = Next(at, root))
        {
            if (Store.IsElement(at) && Store.Atoms.NameOf(Store.Name(at)) == "slot")
            {
                return true;
            }
        }

        return false;
    }

    // An automatic direction is read from the text inside. What it gives the elements below is inherited, unless a selector
    // reads it (:dir()), which shares its entry with the other state pseudo-classes.
    private void DeriveDirection(int slot)
    {
        InvalidationMap map = _styles!.Engine.Db.Invalidation;
        for (Node at = NodeOf(slot); !at.IsNull && at.IsElement; at = at.Parent)
        {
            if (at.LocalName == "bdi" || string.Equals(at.GetAttribute("dir"), "auto", StringComparison.OrdinalIgnoreCase))
            {
                if (map.Get(FeatureKind.State, string.Empty, false).Count + map.Get(FeatureKind.State, string.Empty, true).Count > 0)
                {
                    QueueSubtree(at.Index);
                }
                else
                {
                    Queue(at.Index);
                }
            }
        }
    }

    private bool Has() => _styles!.Engine.UsesHas;

    private void ApplyState(int slot)
    {
        Apply(slot, FeatureKind.State, string.Empty);
        Apply(slot, FeatureKind.State, InvalidationMap.CustomStates);
        Apply(slot, FeatureKind.State, InvalidationMap.Validity);
        Apply(slot, FeatureKind.State, InvalidationMap.Default);
    }

    // Queues what the selectors that read a feature of an element can reach from it (see Reach).
    private void Apply(int slot, FeatureKind kind, string name)
    {
        InvalidationMap map = _styles!.Engine.Db.Invalidation;
        foreach (bool pseudo in (ReadOnlySpan<bool>)[false, true])
        {
            foreach (Invalidation set in map.Get(kind, name, pseudo))
            {
                switch (set.Reach.Up)
                {
                    case 0:
                        From(slot, set, anchored: false);
                        break;
                    case 1 or 2:
                        FromAbove(slot, set, set.Reach.Depth);
                        break;
                    default:
                        Anywhere(set);
                        break;
                }
            }
        }
    }

    // The selector can lead from the feature to any element (to any with a shadow tree about, for one that needs a host).
    private void Anywhere(Invalidation set)
    {
        if ((set.Reach.Up != 4 || _document.HasShadowRoots) && !_everywhere.Contains(set.Index))
        {
            _everywhere.Add(set.Index);
        }
    }

    // A feature read inside :has(): the anchor is the element or an ancestor of it (that many levels up, when known), and for
    // a sibling relation also an earlier sibling of one of those.
    private void FromAbove(int slot, Invalidation set, int depth)
    {
        for (int at = slot, level = 0; at >= 0 && Store.IsElement(at); at = Store.Parent(at), level++)
        {
            if (depth != 0 && level != depth)
            {
                continue;
            }

            for (int s = at; s >= 0; s = set.Reach.Up == 2 ? Store.PreviousSibling(s) : -1)
            {
                From(s, set, anchored: true);
            }
        }
    }

    // The elements the rest of the selector reaches from the one that holds the feature, or from the anchor.
    private void From(int slot, Invalidation set, bool anchored)
    {
        Reach reach = set.Reach;
        if (!Store.IsElement(slot) || (anchored && !IsAnchor(slot, reach.Anchor)))
        {
            return;
        }

        if (reach.Side == 0)
        {
            Into(slot);
            return;
        }

        for (int s = Store.NextSibling(slot); s >= 0; s = Store.NextSibling(s))
        {
            if (Store.IsElement(s))
            {
                Into(s);
            }
        }

        void Into(int at)
        {
            if (reach.Cross)
            {
                QueueCross(at);
            }
            else if (reach.Down == 0)
            {
                if (MayBeSubject(at, set.Index))
                {
                    QueueThrough(at, set.Index);
                }
            }
            else
            {
                ref List<RuleIndex>? list = ref CollectionsMarshal.GetValueRefOrAddDefault(_searches, (at, reach.Down == 1), out _);
                list ??= [];
                if (!list.Contains(set.Index))
                {
                    list.Add(set.Index);
                }
            }
        }
    }

    private bool IsAnchor(int slot, string? anchor)
    {
        if (anchor is null)
        {
            return true;
        }

        if (anchor[0] == '#')
        {
            return Store.Id(slot) is var id && id != default && Store.Atoms.NameOf(id).AsSpan().Equals(anchor.AsSpan(1), StringComparison.OrdinalIgnoreCase);
        }

        if (anchor[0] != '.')
        {
            return Store.Atoms.NameOf(Store.Name(slot)).Equals(anchor, StringComparison.OrdinalIgnoreCase);
        }

        foreach (Atom name in Store.Classes(slot))
        {
            if (Store.Atoms.NameOf(name).AsSpan().Equals(anchor.AsSpan(1), StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    // By the last compound alone, as rules are filed: no selector is matched.
    private bool MayBeSubject(int slot, RuleIndex index)
    {
        Node node = NodeOf(slot);
        if (node.IsNull)
        {
            return false;
        }

        _candidates.Clear();
        index.Collect(node, _candidates);
        return _candidates.Count > 0;
    }

    private void Search()
    {
        foreach (((int root, bool childrenOnly), List<RuleIndex> lists) in _searches)
        {
            for (int c = Store.FirstChild(root); c >= 0; c = childrenOnly ? Store.NextSibling(c) : NextAfter(c, root))
            {
                if (!Store.IsElement(c) || _must.Contains(c))
                {
                    continue;
                }

                foreach (RuleIndex index in lists)
                {
                    if (MayBeSubject(c, index))
                    {
                        QueueThrough(c, index);
                    }
                }
            }
        }

        if (_everywhere.Count > 0)
        {
            _walk.Push(0);
            while (_walk.TryPop(out int slot))
            {
                if (Store.IsElement(slot))
                {
                    foreach (RuleIndex index in _everywhere)
                    {
                        if (!_must.Contains(slot) && MayBeSubject(slot, index))
                        {
                            QueueThrough(slot, index);
                        }
                    }

                    if (Store.ShadowRoot(slot) is >= 0 and int shadow)
                    {
                        _walk.Push(shadow);
                    }
                }

                for (int c = Store.LastChild(slot); c >= 0; c = Store.PreviousSibling(c))
                {
                    _walk.Push(c);
                }
            }
        }

        int NextAfter(int at, int root) => Next(at, root);
    }

    // The elements of a subtree a sibling rule reaches into.
    private void QueueMoved(int root)
    {
        RuleIndex positional = Positional();
        _walk.Push(root);
        while (_walk.TryPop(out int slot))
        {
            if (Store.IsElement(slot))
            {
                QueueThrough(slot, positional);
                if (Store.ShadowRoot(slot) is >= 0 and int shadow)
                {
                    _walk.Push(shadow);
                }
            }

            for (int c = Store.LastChild(slot); c >= 0; c = Store.PreviousSibling(c))
            {
                _walk.Push(c);
            }
        }
    }

    // Everything inside an element, its shadow trees and what is slotted there.
    private void QueueCross(int root)
    {
        _walk.Push(root);
        while (_walk.TryPop(out int slot))
        {
            if (!Store.IsElement(slot))
            {
                continue;
            }

            Queue(slot);
            if (Store.ShadowRoot(slot) is >= 0 and int shadow)
            {
                for (int c = Store.FirstChild(shadow); c >= 0; c = Store.NextSibling(c))
                {
                    _walk.Push(c);
                }
            }

            for (int c = Store.FirstChild(slot); c >= 0; c = Store.NextSibling(c))
            {
                _walk.Push(c);
            }

            if (Store.Atoms.NameOf(Store.Name(slot)) == "slot")
            {
                foreach (int child in Store.FlatChildren(slot))
                {
                    _walk.Push(child);
                }
            }
        }
    }

    private static bool IsFormName(string name) =>
        name is "input" or "select" or "textarea" or "button" or "option" or "optgroup" or "fieldset" or "form" or "label" or "output";

    // Whether a control's state is read from this element's content.
    private bool HoldsFormValue(int slot) => Store.Atoms.NameOf(Store.Name(slot)) is "textarea" or "option" or "optgroup" or "select" or "fieldset";

    private bool HoldsForm(int root)
    {
        for (int at = root; at >= 0; at = Next(at, root))
        {
            if (Store.IsElement(at) && IsFormName(Store.Atoms.NameOf(Store.Name(at))))
            {
                return true;
            }
        }

        return false;
    }

    // Form state is shared: a radio group, a form's validity, a default button, a label's hover.
    private void QueueForms()
    {
        for (int at = 0; at >= 0; at = Next(at, 0))
        {
            if (Store.IsElement(at) && IsFormName(Store.Atoms.NameOf(Store.Name(at))))
            {
                Queue(at);
                ApplyState(at);
            }
        }

        if (_all)
        {
            QueueSubtree(0);
        }
    }

    private void QueueSubtree(int root)
    {
        if (!_deepened.Add(root))
        {
            return;
        }

        _walk.Push(root);
        while (_walk.TryPop(out int slot))
        {
            if (Store.IsElement(slot))
            {
                Queue(slot);
                if (Store.ShadowRoot(slot) is >= 0 and int shadow)
                {
                    _walk.Push(shadow);
                }
            }

            // Pushed last to first, so that they are taken in order.
            for (int c = Store.LastChild(slot); c >= 0; c = Store.PreviousSibling(c))
            {
                _walk.Push(c);
            }
        }
    }

    // What left the tree keeps its styles in the store but not as current ones.
    private void Retire(int root)
    {
        for (int at = root; at >= 0; at = Next(at, root))
        {
            _current[at] = 0;
        }
    }

    private void Restyle(int slot)
    {
        Visited++;
        // An element no one has asked about has nothing below it that anyone has asked about either.
        if (Store.Style(slot).IsNone && _cascaded[slot] is null)
        {
            return;
        }

        Node node = NodeOf(slot);
        if (node.IsNull)
        {
            return;
        }

        _reached?.Add(slot);
        OneHtml.Css.ComputedStyle? earlier = _cascaded[slot];
        OneHtml.Css.ComputedStyle now = Cascaded(node);
        bool changed = !ReferenceEquals(earlier, now) || _convertAll || _differs.Contains(slot);
        StyleId old = Store.Style(slot);
        // Matched as before: its pseudo-elements and values are as they were.
        if (!changed && !_emptied && _confirmedByMatching.Contains(slot) && !old.IsNone && Typed(node) == old)
        {
            _current[slot] = _generation;
            return;
        }

        if (!old.IsNone)
        {
            StyleId id = Typed(node);
            _current[slot] = _generation;
            if (id != old || _emptied)
            {
                Restyled++;
                Mark(slot, old, id);
            }

            SyncPseudo(slot, node, id, mark: true);
        }

        if (changed)
        {
            foreach (int child in Store.FlatChildren(slot))
            {
                if (Store.IsElement(child))
                {
                    Queue(child);
                }
            }
        }
    }

    // The old id is good until the slot lets go of it, so it is compared first.
    private void Mark(int slot, StyleId old, StyleId id)
    {
        Dirt dirt = _emptied ? Dirt.Boxes | Dirt.Layout | Dirt.Paint | Dirt.Accessibility : ComputedValues.Difference(in Store.Styles[old], in Store.Styles[id]);
        Store.SetStyle(slot, id);
        if (dirt != Dirt.None)
        {
            Store.Invalidate(slot, dirt);
        }
    }

    // Pseudo-element slots exist where a rule gives the element one. One that comes or goes changes the element's boxes.
    private void SyncPseudo(int slot, Node node, StyleId element, bool mark)
    {
        Sync(PseudoKind.Before, PseudoElementKind.Before);
        Sync(PseudoKind.After, PseudoElementKind.After);
        Sync(PseudoKind.Marker, PseudoElementKind.Marker);

        void Sync(PseudoKind kind, PseudoElementKind cascadeKind)
        {
            OneHtml.Css.ComputedStyle? style = PseudoStyleOf(node, cascadeKind, ScrollbarState.None);
            int pseudo = Store.PseudoElement(slot, kind);
            if (style is null)
            {
                if (pseudo >= 0)
                {
                    Store.SetStyle(pseudo, default);
                    Store.RemovePseudoElement(slot, kind);
                    if (mark)
                    {
                        Store.Invalidate(slot, Dirt.Boxes);
                    }
                }

                return;
            }

            StyleId id = Convert(style, element);
            if (pseudo < 0)
            {
                Store.SetStyle(Store.AddPseudoElement(slot, kind), id);
                if (mark)
                {
                    Store.Invalidate(slot, Dirt.Boxes);
                }
            }
            else if (Store.Style(pseudo) != id || _emptied)
            {
                Mark(pseudo, Store.Style(pseudo), id);
            }
        }
    }

    private void CleanStyleBits()
    {
        _walk.Push(0);
        while (_walk.TryPop(out int slot))
        {
            Store.Clean(slot, StyleDirt);
            if ((Store.DirtBelow(slot) & StyleDirt) == 0)
            {
                continue;
            }

            Store.CleanBelow(slot, StyleDirt);
            foreach (int child in Store.FlatChildren(slot))
            {
                _walk.Push(child);
            }
        }
    }
}

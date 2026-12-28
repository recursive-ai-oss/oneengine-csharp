using System;
using System.Collections.Generic;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Selectors;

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

    // Those whose cascaded style this update found to be another object.
    private readonly HashSet<int> _differs = [];

    // What the change record named since the last flush.
    private readonly List<(int Slot, Atom Name, string? Old)> _attributes = [];
    private readonly List<(int Slot, int Parent, bool Inserted)> _moves = [];
    private readonly List<int> _texts = [];
    private readonly List<int> _states = [];

    private StyleContext? _nextContext;
    private bool _gather;
    private bool _all;
    private bool _forms;
    private bool _convertAll;

    private static readonly HashSet<string> s_stateAttributes = new(StringComparer.Ordinal)
    {
        "autofocus", "checked", "contenteditable", "content", "controls", "default", "dir", "disabled", "for", "form", "href", "inert", "kind", "lang", "list",
        "max", "maxlength", "min", "minlength", "multiple", "name", "novalidate", "open", "pattern", "placeholder", "popover", "readonly", "required",
        "selected", "size", "src", "step", "switch", "type", "value", "xml:lang",
    };

    // Elements converted again by flushes, for the tests.
    internal int Restyled { get; private set; }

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
        bool gather = _gather || first;
        // A change of the tree that the record does not name can have changed anything.
        _all |= gather || (treeMoved && !recorded);
        if (_nextContext is { } next)
        {
            (_context, _nextContext) = (next, null);
        }

        DocumentStyles? earlier = _styles;
        Document tree = _document.CascadeDocument();
        _tree = tree;
        StyleContext context = WithStates(_document.CascadeContext(tree, _context));
        _styles = gather
            ? DocumentStyles.Gathered(tree, context, _document.CascadeSourceOptions(tree, _options ?? new StyleSourceOptions()), earlier)
            : earlier!.Over(tree, context);
        _styles.SetCustomElementProbe(_document.CascadeProbe);
        if (gather)
        {
            FindSources();
            ForgetTyped();
        }

        _update++;
        _differs.Clear();
        _cursor = Store.StyleCursor = Store.Changes.Version;
        _treeVersion = _document.TreeVersion;
        SetRootEnvironment();
        if (!first)
        {
            Restyle();
        }

        _attributes.Clear();
        _moves.Clear();
        _texts.Clear();
        _states.Clear();
        _work.Clear();
        _queued.Clear();
        _deepened.Clear();
        _differs.Clear();
        _gather = _all = _forms = _convertAll = false;
        CleanStyleBits();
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
                _gather = true;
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
                    _gather = _gather || (alive && HasSource(node));
                    if (alive)
                    {
                        _moves.Add((node, change.Parent, true));
                    }

                    break;
                case ChangeKind.Removed:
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
                        _states.Add(node);
                    }

                    break;
                default:
                    break;
            }
        }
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

    // The states given to the store, over what the document and the context already say.
    private StyleContext WithStates(StyleContext context)
    {
        if (_hovered.Count + _activated.Count + _focused.Count + _targeted.Count == 0)
        {
            return context;
        }

        Node hover = Holder(_hovered, ElementState.Hover);
        Node active = Holder(_activated, ElementState.Active);
        Node focus = Holder(_focused, ElementState.Focus);
        Node target = Holder(_targeted, ElementState.Target);
        bool visible = !focus.IsNull && (Store.State(focus.Index) & ElementState.FocusVisible) != 0;
        return context with
        {
            Hover = hover.IsNull ? context.Hover : hover,
            Active = active.IsNull ? context.Active : active,
            Focus = focus.IsNull ? context.Focus : focus,
            FocusSource = focus.IsNull ? context.FocusSource : visible ? FocusSource.Keyboard : FocusSource.PointingDevice,
            Target = target.IsNull ? context.Target : target,
        };
    }

    // What the root element's font size is decides what rem means to every other element.
    private void SetRootEnvironment()
    {
        LengthContext lengths = _styles!.Engine.BaseLength;
        Node root = _tree!.DocumentElement;
        if (!root.IsNull)
        {
            Cascaded(root);
            _environment = new StyleEnvironment { Lengths = lengths };
            lengths = lengths with { RootFontSize = Store.Styles[Typed(root)].Text.FontSize };
        }

        if (lengths.RootFontSize != _rootFontSize)
        {
            _rootFontSize = lengths.RootFontSize;
            ForgetTyped();
            _all = _convertAll = true;
        }

        _environment = new StyleEnvironment { Lengths = lengths };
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
            OneHtml.Css.ComputedStyle now = _styles!.Keep(slot, earlier);
            _cascaded[slot] = now;
            _kept[slot] = _update;
            if (earlier is not null && !ReferenceEquals(earlier, now))
            {
                _differs.Add(slot);
                Queue(slot);
            }
        }

        return _cascaded[element.Index]!;
    }

    private void Queue(int slot)
    {
        if (_queued.Add(slot))
        {
            _work.Add(slot);
        }
    }

    private void Restyle()
    {
        if (!_all && _document.HasShadowRoots && (_attributes.Count + _moves.Count + _texts.Count + _states.Count) > 0)
        {
            // Selectors reach across tree boundaries in ways the sets below do not follow.
            _all = true;
        }

        if (!_all)
        {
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
            // :hover, :active and :focus-within also answer for the ancestors.
            for (int at = slot; at >= 0 && Store.IsElement(at); at = Store.FlatParent(at))
            {
                Queue(at);
                _forms |= Store.Name(at) is Atom name && IsFormName(Store.Atoms.NameOf(name));
                ApplyState(at);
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
        }

        foreach (int parent in _texts)
        {
            if (Store.IsElement(parent))
            {
                Queue(parent);
                Apply(parent, FeatureKind.Empty, string.Empty);
                if (Has())
                {
                    _all = true;
                }

                if (Store.Parent(parent) is int up and >= 0)
                {
                    DeriveShape(up, ownChildren: false);
                }

                DeriveDirection(parent);
                _forms |= IsFormName(Store.Atoms.NameOf(Store.Name(parent)));
            }
        }

        // A state holder that was moved takes what its state matched with it.
        if (_moves.Count > 0)
        {
            foreach (HashSet<int> set in (ReadOnlySpan<HashSet<int>>)[_hovered, _activated, _focused, _targeted])
            {
                foreach (int slot in set)
                {
                    for (int at = slot; at >= 0 && Store.IsElement(at); at = Store.FlatParent(at))
                    {
                        Queue(at);
                        ApplyState(at);
                    }
                }
            }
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
        else if (lower is "slot" or "part" or "exportparts")
        {
            _all |= _document.HasShadowRoots;
        }

        // Presentational hints and inherited languages reach below the element.
        if (lower is "dir" or "lang" or "xml:lang" || node.LocalName is "table" or "colgroup")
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
        if (parent < 0 || !Store.IsElement(parent) || NodeOf(parent).IsNull)
        {
            return;
        }

        if (Has())
        {
            _all = true;
            return;
        }

        if (ownChildren)
        {
            Queue(parent);
            Apply(parent, FeatureKind.Empty, string.Empty);
        }

        StyleEngine engine = _styles!.Engine;
        if (engine.UsesStructure)
        {
            for (int c = Store.FirstChild(parent); c >= 0; c = Store.NextSibling(c))
            {
                if (engine.UsesStructureBelow)
                {
                    QueueSubtree(c);
                }
                else if (Store.IsElement(c))
                {
                    Queue(c);
                }
            }
        }

        if (ownChildren)
        {
            DeriveDirection(parent);
            _forms |= IsFormName(Store.Atoms.NameOf(Store.Name(parent)));
        }
    }

    // An automatic direction is read from the text inside.
    private void DeriveDirection(int slot)
    {
        for (Node at = NodeOf(slot); !at.IsNull && at.IsElement; at = at.Parent)
        {
            if (at.LocalName == "bdi" || string.Equals(at.GetAttribute("dir"), "auto", StringComparison.OrdinalIgnoreCase))
            {
                QueueSubtree(at.Index);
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

    // Queues what the selectors that read a feature of an element can reach from it.
    private void Apply(int slot, FeatureKind kind, string name)
    {
        InvalidationMap map = _styles!.Engine.Db.Invalidation;
        Reach(map.Get(kind, name, false));
        Reach(map.Get(kind, name, true));

        void Reach(IReadOnlyList<Invalidation> sets)
        {
            foreach (Invalidation set in sets)
            {
                Reach reach = set.Reach;
                if (reach.Up != 0 || reach.Outside)
                {
                    _all = true;
                }
                else if (reach.Side != 0)
                {
                    for (int s = Store.NextSibling(slot); s >= 0; s = Store.NextSibling(s))
                    {
                        if (reach.Down != 0)
                        {
                            QueueSubtree(s);
                        }
                        else if (Store.IsElement(s))
                        {
                            Queue(s);
                        }
                    }
                }
                else if (reach.Down != 0)
                {
                    QueueSubtree(slot);
                }
            }
        }
    }

    private static bool IsFormName(string name) =>
        name is "input" or "select" or "textarea" or "button" or "option" or "optgroup" or "fieldset" or "form" or "label" or "output";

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

        OneHtml.Css.ComputedStyle? earlier = _cascaded[slot];
        OneHtml.Css.ComputedStyle now = Cascaded(node);
        bool changed = !ReferenceEquals(earlier, now) || _convertAll || _differs.Contains(slot);
        StyleId old = Store.Style(slot);
        if (!old.IsNone)
        {
            StyleId id = Typed(node);
            _current[slot] = _generation;
            if (id != old)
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
        Dirt dirt = ComputedStyle.Difference(Store.Styles[old], Store.Styles[id]);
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
            else if (Store.Style(pseudo) != id)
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

using System;
using System.Collections.Generic;
using RecursiveAI.OneHtml.Selectors;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Mutation;

namespace RecursiveAI.OneEngine;

// What a flush restyles and which dirt it leaves. The change record says what happened; the cascade's rules say which elements that
// reaches; each of those that had a style is converted again and compared with what it had (ComputedStyle.Difference).
public sealed partial class CascadeStyleEngine
{
    private const Dirt StyleDirt = Dirt.Style | Dirt.StyleSubtree;

    // The elements that have each state the cascade follows, as the change record told.
    private readonly HashSet<int> _hovered = [];
    private readonly HashSet<int> _activated = [];
    private readonly HashSet<int> _focused = [];
    private readonly HashSet<int> _targeted = [];

    // Elements whose styles this flush compares, in cascade order: parents before children.
    private readonly List<int> _restyled = [];
    private readonly HashSet<int> _queued = [];
    private readonly List<int> _inserted = [];
    private readonly Stack<int> _walk = new();

    // Elements whose form state may have moved.
    private readonly HashSet<int> _forms = [];
    private readonly List<FormStateChange> _formChanges = [];
    private bool _formsSeen;

    private LiveDocumentStyles? _live;
    private StyleContext? _nextContext;
    private bool _everything;
    private bool _stateMoved;
    private bool _allPseudo;

    // Elements converted again by flushes, for the tests.
    internal int Restyled { get; private set; }

    /// <summary>
    /// Sets the media environment the document is styled in. The next flush restyles under it and marks what changed.
    /// </summary>
    /// <param name="context">
    /// The media environment. Element states come from <see cref="NodeStore.SetState"/>, form states from
    /// <see cref="MutableDocument.SetFormState"/>.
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

    private bool IsStale => _styles is null || Store.Changes.Version != Store.StyleCursor || _document.HasPendingChanges || _snapshot!.Version != _document.Version;

    private void Update()
    {
        if (_document.HasPendingChanges)
        {
            _document.Commit();
        }

        ReadRecord();
        WorkingSnapshot? from = _snapshot;
        if (_styles is null)
        {
            WorkingSnapshot first = _document.Snapshot();
            _styles = DocumentStyles.Create(first.Document, WithForms(_nextContext ?? _context, first), first.Source.CreateStyleSourceOptions(first, _options));
            _snapshot = first;
            _nextContext = null;
            SetEnvironment();
        }
        else if (from!.Version != _document.Version)
        {
            WorkingSnapshot to = _document.Snapshot();
            DocumentStyles before = _live?.ToSnapshot() ?? _styles;
            RestyleResult result = before.Restyle(_document.ChangesSince(from), from, to);
            if (_live is not null)
            {
                _live = LiveDocumentStyles.Rebase(_live, result, from, to).Styles;
            }

            _styles = result.Styles;
            _snapshot = to;
            if (result.FullRecompute)
            {
                _everything = true;
            }
            else
            {
                Queue(result.RestyledElements);
                Queue(result.PseudoElementsMayDiffer);
            }
        }

        if (_nextContext is { } context)
        {
            _styles = (_live?.ToSnapshot() ?? _styles).WithContext(WithForms(context, _snapshot!));
            _live = null;
            _nextContext = null;
            _stateMoved = true;
            _everything = true;
        }

        ApplyForms();
        ApplyState();
        MarkChanged();
        CleanStyleBits();
        Store.StyleCursor = Store.Changes.Version;
    }

    private void ReadRecord()
    {
        long cursor = Store.StyleCursor;
        while (true)
        {
            ChangeRead read = Store.Changes.Read(ref cursor, out Change change);
            if (read == ChangeRead.End)
            {
                break;
            }

            if (read == ChangeRead.Lost)
            {
                // What was missed is unknown: the cascade starts again from the document.
                _everything = true;
                _styles = null;
                _live = null;
                for (int slot = 0; slot < Store.Count; slot++)
                {
                    NoteState(slot);
                }

                break;
            }

            if (!Store.IsAlive(change.Node))
            {
                continue;
            }

            if (change.Kind == ChangeKind.State)
            {
                NoteState(change.Node.Slot);
                _forms.Add(change.Node.Slot);
            }
            else if (change.Kind == ChangeKind.Inserted)
            {
                // A node that was out of the tree kept the style it had there.
                _inserted.Add(change.Node.Slot);
            }
        }

        Store.StyleCursor = cursor;
    }

    private StyleContext WithForms(StyleContext context, WorkingSnapshot snapshot)
    {
        FormStateOverrides forms = _document.GetFormStateOverrides(snapshot);
        _formsSeen |= _document.HasFormStates;
        return _document.HasFormStates ? context with { FormState = forms } : context;
    }

    // Gives the live view the form state the document now has for the elements the record named.
    private void ApplyForms()
    {
        // A node that comes back into the tree brings the state it was given outside it.
        if (_inserted.Count > 0 && _document.HasFormStates)
        {
            _forms.UnionWith(_document.FormStateSlots());
        }

        if (_forms.Count == 0 || (!_formsSeen && !_document.HasFormStates))
        {
            _forms.Clear();
            return;
        }

        _formsSeen = true;
        foreach (int slot in _forms)
        {
            Node node = Store.IsElement(slot) ? NodeOf(slot) : default;
            if (node.IsNull)
            {
                continue;
            }

            MutableNode element = _document.Make(slot);
            for (FormStateKind kind = FormStateKind.Checked; kind <= FormStateKind.Fullscreen; kind++)
            {
                if (kind != FormStateKind.Value)
                {
                    _formChanges.Add(new FormStateChange(node, kind, _document.FormFlag(element, kind)));
                }
                else if (node.LocalName is "input" or "textarea")
                {
                    _formChanges.Add(FormStateChange.InputValue(node, _document.FormValue(element)));
                }
            }
        }

        _forms.Clear();
        if (_formChanges.Count == 0)
        {
            return;
        }

        _live ??= LiveDocumentStyles.Create(_styles!);
        _live.ApplyFormState(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_formChanges));
        _formChanges.Clear();
        QueueLive();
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
            if ((state & bit) != 0 ? set.Add(slot) : set.Remove(slot))
            {
                _stateMoved = true;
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

    private void ApplyState()
    {
        if (_live is null && (!_stateMoved || _hovered.Count + _activated.Count + _focused.Count + _targeted.Count == 0))
        {
            _stateMoved = false;
            return;
        }

        _stateMoved = false;
        _live ??= LiveDocumentStyles.Create(_styles!);
        Node focus = Holder(_focused, ElementState.Focus);
        bool visible = !focus.IsNull && (Store.State(_snapshot!.ToMutable(focus).Slot) & ElementState.FocusVisible) != 0;
        _live.ApplyState(ElementStateChange.Hover(Holder(_hovered, ElementState.Hover))
            .WithActive(Holder(_activated, ElementState.Active))
            .WithFocus(focus, visible ? FocusSource.Keyboard : FocusSource.PointingDevice)
            .WithTarget(Holder(_targeted, ElementState.Target)));
        QueueLive();
    }

    // What the last change of the live view reached.
    private void QueueLive()
    {
        foreach (int index in _live!.ChangedElementIndices)
        {
            Queue(index);
        }

        if (_live.TryGetPseudoElementReach(out ReadOnlySpan<int> reach))
        {
            foreach (int index in reach)
            {
                Queue(index);
            }
        }
        else
        {
            _allPseudo = true;
        }
    }

    private void Queue(IReadOnlyList<int>? indices)
    {
        for (int i = 0; i < (indices?.Count ?? 0); i++)
        {
            Queue(indices![i]);
        }
    }

    // An element of the current snapshot, by index, that has a style to compare.
    private void Queue(int index) => QueueSlot(_snapshot!.ToMutable(_snapshot.Document.GetNode(index)).Slot);

    private void QueueSlot(int slot)
    {
        if (!Store.Style(slot).IsNone && _queued.Add(slot))
        {
            _restyled.Add(slot);
        }
    }

    // Converts again what the flush reached and leaves dirt for what is different.
    private void MarkChanged()
    {
        foreach (int slot in _inserted)
        {
            QueueSubtree(slot);
        }

        if (_everything)
        {
            Forget();
            QueueSubtree(0);
        }
        else
        {
            foreach (int slot in _restyled)
            {
                _current[slot] = 0;
            }
        }

        StyleId rootBefore = RootStyle();
        foreach (int slot in _restyled)
        {
            Restyle(slot);
        }

        // rem and the other root-relative units are resolved in every typed style.
        if (!_everything && RootChanged(rootBefore))
        {
            Forget();
            _restyled.Clear();
            _queued.Clear();
            QueueSubtree(0);
            foreach (int slot in _restyled)
            {
                Restyle(slot);
            }
        }
        else if (_allPseudo && !_everything)
        {
            _restyled.Clear();
            _queued.Clear();
            QueueSubtree(0);
            foreach (int slot in _restyled)
            {
                Node node = NodeOf(slot);
                if (!node.IsNull)
                {
                    SyncPseudo(slot, node, Store.Style(slot), mark: true);
                }
            }
        }

        _restyled.Clear();
        _queued.Clear();
        _inserted.Clear();
        _everything = false;
        _allPseudo = false;

        // The cache is of this flush's cascade objects: elements keep their styles by their own references.
        ReleaseTyped();
    }

    private StyleId RootStyle()
    {
        Node root = _snapshot!.Document.DocumentElement;
        return root.IsNull ? default : Store.Style(_snapshot.ToMutable(root).Slot);
    }

    private bool RootChanged(StyleId before)
    {
        StyleId now = RootStyle();
        if (before.IsNone || now.IsNone || before == now)
        {
            return false;
        }

        ComputedStyle old = Store.Styles[before], fresh = Store.Styles[now];
        return !ReferenceEquals(old.Inherited, fresh.Inherited) || !ReferenceEquals(old.Text, fresh.Text);
    }

    private void QueueSubtree(int root)
    {
        _walk.Push(root);
        while (_walk.TryPop(out int slot))
        {
            if (Store.IsElement(slot))
            {
                QueueSlot(slot);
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

    private void Restyle(int slot)
    {
        Node node = NodeOf(slot);
        if (node.IsNull)
        {
            return;
        }

        Restyled++;
        StyleId old = Store.Style(slot);
        StyleId id = Typed(node);
        _current[slot] = _generation;
        if (id != old)
        {
            Mark(slot, old, id);
        }

        SyncPseudo(slot, node, id, mark: true);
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

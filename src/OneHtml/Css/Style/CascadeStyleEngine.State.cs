using System;
using System.Collections.Generic;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Selectors;

namespace RecursiveAI.OneEngine;

// A change of element states alone, over a tree that stands: restyled in place by the live view of the cascade, which matches
// only the selectors that read what moved, over only what they reach. A change of the tree drops the view.
public sealed partial class CascadeStyleEngine
{
    private const int FormKinds = (int)FormStateKind.Value + 1;

    private LiveDocumentStyles? _live;

    // The form state a host keeps itself, over what the document says.
    private Dictionary<(NodeId Node, FormStateKind Kind), (bool? Value, string? Text)>? _fed;

    private readonly List<FormStateChange> _formChanges = [];

    // Updates that restyled states in place, for the tests.
    internal int StateUpdates { get; private set; }

    /// <summary>
    /// Gives a form state of an element that the host keeps itself; it stands over the document's. The change goes into the
    /// change record.
    /// </summary>
    internal void SetFormState(int slot, FormStateKind kind, bool? value) => Feed(slot, kind, (value, null));

    /// <summary>Gives the value of a text control that the host edits; see <see cref="SetFormState"/>.</summary>
    internal void SetInputValue(int slot, string? text) => Feed(slot, FormStateKind.Value, (null, text));

    private void Feed(int slot, FormStateKind kind, (bool? Value, string? Text) state)
    {
        if (!Store.IsElement(slot))
        {
            return;
        }

        (NodeId, FormStateKind) key = (Store.IdOf(slot), kind);
        _fed ??= [];
        if (state is (null, null))
        {
            if (!_fed.Remove(key))
            {
                return;
            }
        }
        else if (_fed.TryGetValue(key, out var was) && was == state)
        {
            return;
        }
        else
        {
            _fed[key] = state;
        }

        Store.NoteState(slot);
    }

    private StyleContext WithFedFormState(Document tree, StyleContext context)
    {
        if (_fed is null || _fed.Count == 0)
        {
            return context;
        }

        FormStateOverrides form = FormStateOverrides.CreateLive(tree);
        form.CopyFrom(context.FormState);
        foreach (((NodeId id, FormStateKind kind), (bool? value, string? text)) in _fed)
        {
            if (Held(id) is { IsNull: false } node)
            {
                if (kind == FormStateKind.Value)
                {
                    form.SetText(node.Index, text);
                }
                else
                {
                    form.Set(node.Index, kind, value);
                }
            }
        }

        return context with { FormState = form };
    }

    // False when the record holds more than state changes that the live view can take.
    private bool TryRestyleStates()
    {
        if (_all || _nextContext is not null || (_states.Count == 0 && !_hostChanged) || _attributes.Count + _moves.Count + _texts.Count + _resized.Count > 0)
        {
            return false;
        }

        foreach (int slot in _states)
        {
            // What a custom element's states were before is not to be had.
            if (Store.IsElement(slot) && Store.Atoms.NameOf(Store.Name(slot)).Contains('-', StringComparison.Ordinal))
            {
                return false;
            }
        }

        Document tree = _tree!;
        if (_live is null)
        {
            // Every style the last update left is current: the view starts from those objects.
            for (int slot = 0; slot < Store.Count; slot++)
            {
                if (_cascaded[slot] is { } style && _kept[slot] != _update && !NodeOf(slot).IsNull)
                {
                    _styles!.Adopt(slot, style);
                }
            }

            _live = LiveDocumentStyles.Create(_styles!);
            _live.SetCustomElementProbe(_document.CascadeProbe);
        }

        _update++;
        _differs.Clear();
        _cursor = Store.StyleCursor = Store.Changes.Version;
        _holders = FindHolders();
        StyleContext context = WithStates(WithHostStates(WithFedFormState(tree, _document.CascadeContext(tree, _context))), _holders);

        ElementStateChange change = ElementStateChange.Hover(context.Hover).WithActive(context.Active).WithFocus(context.Focus, context.FocusSource)
            .WithTarget(context.Target).WithTargetCurrent(context.TargetCurrent).WithTargetOrder(context.TargetBeforeSet, context.TargetAfterSet);
        _live.ApplyState(_targets is null ? change : change.WithTargetCurrentSet(context.TargetCurrentSet));
        QueueLive();
        if (_hostChanged)
        {
            if (_buttons is not null)
            {
                _live.SetDisabledScrollButtons(context.DisabledScrollButtons);
            }

            if (_parts is not null)
            {
                _live.SetScrollPartStates(context.ScrollPartStates);
            }

            _live.ApplyEnvironment(context.Environment);
            QueueLive();
            QueueHostStates();
        }

        _formChanges.Clear();
        foreach (int slot in _states)
        {
            Node node = NodeOf(slot);
            if (node.IsNull)
            {
                continue;
            }

            for (int k = 0; k < FormKinds; k++)
            {
                var kind = (FormStateKind)k;
                _formChanges.Add(kind == FormStateKind.Value
                    ? FormStateChange.InputValue(node, context.FormState.TextOf(slot))
                    : new FormStateChange(node, kind, context.FormState.ValueOf(slot, kind)));
            }
        }

        _live.ApplyFormState(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_formChanges));
        QueueLive();

        for (int i = 0; i < _work.Count; i++)
        {
            Restyle(_work[i]);
        }

        StateUpdates++;
        ForgetHostChanges();
        _states.Clear();
        _work.Clear();
        _queued.Clear();
        _deepened.Clear();
        _differs.Clear();
        CleanStyleBits();
        return true;
    }

    // What the live view's last change restyled, and the elements whose pseudo-elements it may have changed.
    private void QueueLive()
    {
        foreach (int slot in _live!.ChangedElementIndices)
        {
            Queue(slot);
        }

        if (_live.TryGetPseudoElementReach(out ReadOnlySpan<int> reach))
        {
            foreach (int slot in reach)
            {
                Queue(slot);
            }

            return;
        }

        for (int slot = 0; slot < Store.Count; slot++)
        {
            if (_cascaded[slot] is not null)
            {
                Queue(slot);
            }
        }
    }
}

using System.Collections.Generic;

namespace RecursiveAI.OneHtml.Mutation;

// The element state that is not in the tree, kept in step on the node store, where selectors read it and each change is
// recorded. :hover, :active and :focus-within hold for an element and its flat-tree ancestors, so their bits are set on
// all of them.
public sealed partial class MutableDocument
{
    private List<OneEngine.NodeId>? _hoverChain;
    private List<OneEngine.NodeId>? _activeChain;
    private List<OneEngine.NodeId>? _focusChain;
    private OneEngine.NodeId _focusStated;
    private OneEngine.NodeId _targetStated;

    internal void ForwardFocus()
    {
        MutableNode focused = _events is null ? default : _events.Focused;
        ForwardChain(ref _focusChain, focused, OneEngine.ElementState.FocusWithin);
        ForwardOne(ref _focusStated, focused, OneEngine.ElementState.Focus | OneEngine.ElementState.FocusVisible,
            _focusVisible ? OneEngine.ElementState.Focus | OneEngine.ElementState.FocusVisible : OneEngine.ElementState.Focus);
    }

    private void ForwardTarget() => ForwardOne(ref _targetStated, _target, OneEngine.ElementState.Target, OneEngine.ElementState.Target);

    // Takes the bits from the element that had them and gives the new one those it is to have.
    private void ForwardOne(ref OneEngine.NodeId had, MutableNode now, OneEngine.ElementState all, OneEngine.ElementState set)
    {
        int s = now.IsNull || now.IsStale ? -1 : now.RawSlot;
        if (_store.IsAlive(had) && had.Slot != s)
        {
            _store.SetState(had.Slot, all, false);
        }

        had = _store.IdOf(s);
        if (s >= 0)
        {
            _store.SetState(s, all & ~set, false);
            _store.SetState(s, set, true);
        }
    }

    private void ForwardChain(ref List<OneEngine.NodeId>? had, MutableNode now, OneEngine.ElementState bit)
    {
        if (had is null && now.IsNull)
        {
            return;
        }

        var chain = new List<OneEngine.NodeId>();
        for (int s = now.IsNull || now.IsStale ? -1 : now.RawSlot; s >= 0; s = _store.FlatParent(s))
        {
            if (_store.IsElement(s))
            {
                chain.Add(_store.IdOf(s));
            }
        }

        if (had is not null)
        {
            foreach (OneEngine.NodeId id in had)
            {
                if (_store.IsAlive(id) && !chain.Contains(id))
                {
                    _store.SetState(id.Slot, bit, false);
                }
            }
        }

        foreach (OneEngine.NodeId id in chain)
        {
            _store.SetState(id.Slot, bit, true);
        }

        had = chain;
    }

    // A host's override of a state: recorded whether or not the bit moves, since "off" may differ from the element's own.
    private void ForwardFormState(int slot, Selectors.FormStateKind kind, bool on) => _store.NoteState(slot, kind switch
    {
        Selectors.FormStateKind.Checked => OneEngine.ElementState.Checked,
        Selectors.FormStateKind.Disabled => OneEngine.ElementState.Disabled,
        Selectors.FormStateKind.Indeterminate => OneEngine.ElementState.Indeterminate,
        Selectors.FormStateKind.PopoverOpen => OneEngine.ElementState.PopoverOpen,
        Selectors.FormStateKind.Modal => OneEngine.ElementState.Modal,
        Selectors.FormStateKind.Open => OneEngine.ElementState.Open,
        Selectors.FormStateKind.Fullscreen => OneEngine.ElementState.Fullscreen,
        _ => OneEngine.ElementState.None,
    }, on);
}

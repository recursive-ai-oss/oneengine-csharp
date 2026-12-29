using OneRender.Tree;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Mutation;
using HtmlStateChange = RecursiveAI.OneHtml.Css.ElementStateChange;

namespace OneRender.Interaction;

// :target and :target-within (Selectors 4 section 9.3) follow MutableDocument.TargetElement, which the host sets on navigation. Setting it
// edits nothing, so it is compared with what the cascade has wherever pending edits are shown, and a change restyles like a state change.
public sealed partial class InteractivePage
{

    // Whether the host set another target than the styles have; a style query shows it first.
    private bool TargetMoved()
    {
        if (_snap is null || _mutable is not { } md)
        {
            return false;
        }

        Node applied = _live is null ? _view.Context.Target : _live.Target;
        MutableNode wanted = md.TargetElement;
        return (!wanted.IsNull || !applied.IsNull) && !applied.Equals(_snap.ToNode(wanted));
    }

    private InputOutcome SyncTargetElement(CancellationToken ct)
    {
        if (_mutable is null || _snap is null || _flushing || _disposed)
        {
            return InputOutcome.None;
        }

        Node applied = _live is null ? _view.Context.Target : _live.Target;
        // Asked before every query, and most documents have no target.
        MutableNode wanted = _mutable.TargetElement;
        return wanted.IsNull && applied.IsNull ? InputOutcome.None : ApplyTargetElement(wanted, applied, ct);
    }

    // A method of its own, so that asking before every query does not pay for setting up what applying a target needs.
    private InputOutcome ApplyTargetElement(MutableNode wanted, Node applied, CancellationToken ct)
    {
        Node target = _snap!.ToNode(wanted);
        if (applied.Equals(target))
        {
            return InputOutcome.None;
        }

        var live = EnsureLive();
        live.ApplyState(HtmlStateChange.Target(InSnapshot(target)));
        _viewStale = true;
        InputOutcome outcome = InputOutcome.StatesChanged;
        if (live.ChangedElementCount == 0 && !MayMovePseudoElements(live))
        {
            return outcome;
        }

        return outcome | ShowStyles(new StyleSource(live), live.ChangedElementIndices, false, false, -1, null, ct);
    }

}

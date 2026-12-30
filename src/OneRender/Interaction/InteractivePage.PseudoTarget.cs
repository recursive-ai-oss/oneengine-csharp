using RecursiveAI.OneHtml;
using H = RecursiveAI.OneHtml.Events;

namespace OneRender.Interaction;

public sealed partial class InteractivePage
{
    // The event on its way that the input put on a pseudo-element. A value, so that a dispatch from inside a listener saves and restores it.
    private readonly record struct EventPseudo(H.DomEvent? Event, H.EventTargetRef Origin, PseudoElementTarget Element, PseudoElementTarget Owner);

    private EventPseudo _eventPseudo;
    private bool _inputOnPseudoElement;

    /// <summary>
    /// The pseudo-element a pointer, mouse or click event is on while this page dispatches it: what a script runtime answers
    /// <c>event.pseudoTarget</c> with (the <c>pseudoTarget</c> attribute of UI Events, returning a <c>CSSPseudoElement</c> of CSSOM and CSS
    /// Pseudo-Elements 4). Each event is looked up as it is dispatched, so one dispatched after a listener removed the box has none.
    /// The originating element is the event's target. A listener for which the event is retargeted, outside the shadow tree that holds
    /// that element, gets false.
    /// </summary>
    /// <param name="e">The event a listener received.</param>
    /// <param name="pseudoElement">Before, After, Marker or Backdrop; None when the method returns false.</param>
    /// <param name="owner">Before or After when <paramref name="pseudoElement"/> is the marker of that pseudo-element; None otherwise.</param>
    /// <returns>False for an event on no pseudo-element, an event a script or the keyboard made, a retargeted one and any event after its dispatch.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="e"/> is null.</exception>
    public bool TryGetEventPseudoElement(H.DomEvent e, out PseudoElementTarget pseudoElement, out PseudoElementTarget owner)
    {
        ArgumentNullException.ThrowIfNull(e);
        // DOM retargeting hides a target in a shadow tree from listeners outside it, and its pseudo-element with it.
        bool found = ReferenceEquals(e, _eventPseudo.Event) && e.IsDispatching && e.Target == _eventPseudo.Origin;
        pseudoElement = found ? _eventPseudo.Element : PseudoElementTarget.None;
        owner = found ? _eventPseudo.Owner : PseudoElementTarget.None;
        return found;
    }

    // Looks up the pseudo-element under the input for an event about to be dispatched at the target; returns what to restore afterwards.
    private EventPseudo NotePseudoElement(DomEvent e, Node target, in PointerInput p)
    {
        EventPseudo outer = _eventPseudo;
        if (_inputOnPseudoElement && _hits.HitTest(p.X, p.Y, out HitResult hit) && hit.PseudoElement is var pseudo && pseudo != PseudoElementTarget.None
            && Renode(hit.Node).Equals(Renode(target)))
        {
            _eventPseudo = new EventPseudo(e.Inner, _bridge.ToRef(TargetOf(target)), pseudo, hit.PseudoElementOwner);
        }

        return outer;
    }

    private bool DispatchOnPseudoElement(DomEvent e, Node target, in PointerInput p)
    {
        EventPseudo outer = NotePseudoElement(e, target, in p);
        bool notCanceled = _events.Dispatch(e, TargetOf(target));
        _eventPseudo = outer;
        return notCanceled;
    }
}

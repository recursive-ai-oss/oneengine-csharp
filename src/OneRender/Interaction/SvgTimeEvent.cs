namespace OneRender.Interaction;

/// <summary>
/// The <c>TimeEvent</c> of SVG Animations 2: <c>beginEvent</c>, <c>endEvent</c> and <c>repeatEvent</c>, dispatched at an animation
/// element. It does not bubble and cannot be cancelled.
/// </summary>
public sealed class SvgTimeEvent : DomEvent
{
    /// <summary>Creates an event of the given type.</summary>
    /// <param name="type"><c>beginEvent</c>, <c>endEvent</c> or <c>repeatEvent</c>.</param>
    /// <param name="detail">The repeat iteration, counted from 1, for <c>repeatEvent</c>; 0 otherwise.</param>
    public SvgTimeEvent(string type, long detail = 0)
        : base(type, bubbles: false, cancelable: false) => Detail = detail;

    /// <summary>The repeat iteration for <c>repeatEvent</c>, 0 otherwise.</summary>
    public long Detail { get; }
}

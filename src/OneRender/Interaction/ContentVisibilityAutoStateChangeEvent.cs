namespace OneRender.Interaction;

/// <summary>
/// The <c>contentvisibilityautostatechange</c> event of CSS Contain 2 §4.4: an element with <c>content-visibility: auto</c> started or stopped
/// skipping its contents, or an interactive page determined for the first time whether it does. It is fired at the element at the frame
/// (<see cref="InteractivePage.Advance"/>), neither bubbles nor can be canceled, and the page reuses one instance per dispatch, so read what
/// you need inside the listener.
/// </summary>
public sealed class ContentVisibilityAutoStateChangeEvent : DomEvent
{
    /// <summary>The event type.</summary>
    internal const string TypeName = "contentvisibilityautostatechange";

    /// <summary>Creates the event.</summary>
    /// <param name="skipped">The value of <see cref="Skipped"/>.</param>
    public ContentVisibilityAutoStateChangeEvent(bool skipped = false)
        : base(TypeName)
    {
        Skipped = skipped;
    }

    /// <summary>True when the element now skips its contents (CSS Contain 2 §4.4).</summary>
    public bool Skipped { get; internal set; }
}

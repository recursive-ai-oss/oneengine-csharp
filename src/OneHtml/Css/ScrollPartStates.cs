using System;

namespace RecursiveAI.OneHtml.Css;

/// <summary>
/// The interaction states of one generated scroll part (a scroll marker, scroll marker group or scroll button, CSS Overflow 5 section 3), which the
/// host works out from hit testing and focus. The pseudo-classes written after such a pseudo-element (<c>::scroll-marker:hover</c>) read them.
/// </summary>
[Flags]
public enum ScrollPartStates
{
    /// <summary>No state.</summary>
    None = 0,

    /// <summary>The pointer is over the part, or over a part inside it (<c>:hover</c>).</summary>
    Hover = 1,

    /// <summary>The part, or a part inside it, is being activated (<c>:active</c>).</summary>
    Active = 2,

    /// <summary>The part has focus (<c>:focus</c>).</summary>
    Focus = 4,

    /// <summary>The part has focus that should be shown (<c>:focus-visible</c>).</summary>
    FocusVisible = 8,

    /// <summary>The part, or a part inside it, has focus (<c>:focus-within</c>).</summary>
    FocusWithin = 16,
}

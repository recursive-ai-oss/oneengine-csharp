using System;

namespace RecursiveAI.OneEngine;

/// <summary>Element state that selectors can see and that is not in the tree. Whoever owns the state writes it with <see cref="NodeStore.SetState"/>.</summary>
[Flags]
public enum ElementState : uint
{
    /// <summary>None.</summary>
    None = 0,
    /// <summary>:hover</summary>
    Hover = 1 << 0,
    /// <summary>:active</summary>
    Active = 1 << 1,
    /// <summary>:focus</summary>
    Focus = 1 << 2,
    /// <summary>:focus-visible</summary>
    FocusVisible = 1 << 3,
    /// <summary>:focus-within</summary>
    FocusWithin = 1 << 4,
    /// <summary>:target</summary>
    Target = 1 << 5,
    /// <summary>:checked</summary>
    Checked = 1 << 6,
    /// <summary>:indeterminate</summary>
    Indeterminate = 1 << 7,
    /// <summary>:disabled</summary>
    Disabled = 1 << 8,
    /// <summary>:read-write</summary>
    ReadWrite = 1 << 9,
    /// <summary>:placeholder-shown</summary>
    PlaceholderShown = 1 << 10,
    /// <summary>:invalid</summary>
    Invalid = 1 << 11,
    /// <summary>:user-invalid</summary>
    UserInvalid = 1 << 12,
    /// <summary>:autofill</summary>
    Autofill = 1 << 13,
    /// <summary>:open</summary>
    Open = 1 << 14,
    /// <summary>:popover-open</summary>
    PopoverOpen = 1 << 15,
    /// <summary>:modal</summary>
    Modal = 1 << 16,
    /// <summary>:fullscreen</summary>
    Fullscreen = 1 << 17,
    /// <summary>:defined</summary>
    Defined = 1 << 18,
}

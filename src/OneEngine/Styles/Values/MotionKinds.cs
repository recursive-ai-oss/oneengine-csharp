using System;
using System.Collections.Generic;
using System.Threading;
namespace OneRender.Style;

/// <summary>What one entry of <c>transition-property</c> names (CSS Transitions 1 §2.1).</summary>
internal enum TransitionTargetKind : byte
{
    /// <summary><c>none</c>: no property.</summary>
    None,

    /// <summary><c>all</c>: every animatable property.</summary>
    All,

    /// <summary>A property the engine computes.</summary>
    Property,

    /// <summary>A shorthand name such as <c>margin</c>; it names every longhand it sets.</summary>
    Shorthand,

    /// <summary>A name the engine does not know (an unsupported or unregistered property): kept for serialization, never transitions.</summary>
    Unknown,
}

/// <summary>One entry of <c>transition-property</c>.</summary>
internal readonly record struct TransitionTarget(TransitionTargetKind Kind, PropertyId Property, string Name)
{
    /// <summary>The initial value, <c>all</c>.</summary>
    public static TransitionTarget All { get; } = new(TransitionTargetKind.All, default, "all");

    /// <summary><c>none</c>.</summary>
    public static TransitionTarget None { get; } = new(TransitionTargetKind.None, default, "none");
}

/// <summary><c>animation-direction</c> (CSS Animations 1 §3.5).</summary>
internal enum AnimationDirectionKind : byte
{
    /// <summary><c>normal</c>.</summary>
    Normal,

    /// <summary><c>reverse</c>.</summary>
    Reverse,

    /// <summary><c>alternate</c>.</summary>
    Alternate,

    /// <summary><c>alternate-reverse</c>.</summary>
    AlternateReverse,
}

/// <summary><c>animation-fill-mode</c> (CSS Animations 1 §3.7).</summary>
internal enum AnimationFillKind : byte
{
    /// <summary><c>none</c>.</summary>
    None,

    /// <summary><c>forwards</c>.</summary>
    Forwards,

    /// <summary><c>backwards</c>.</summary>
    Backwards,

    /// <summary><c>both</c>.</summary>
    Both,
}

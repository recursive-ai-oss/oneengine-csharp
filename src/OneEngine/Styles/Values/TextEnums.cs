using System;
using System.Collections.Generic;
using System.Text;

namespace OneRender.Style;

/// <summary><c>text-underline-position</c> keywords (Text Decoration 4 §3.2). The vertical part (<see cref="FromFont"/>, <see cref="Under"/>) and the side (<see cref="Left"/>, <see cref="Right"/>) combine.</summary>
[Flags]
public enum TextUnderlinePositionKind : byte
{
    /// <summary><c>auto</c> (initial).</summary>
    Auto = 0,

    /// <summary><c>from-font</c>.</summary>
    FromFont = 1,

    /// <summary><c>under</c>.</summary>
    Under = 2,

    /// <summary><c>left</c>: in vertical text the underline is on the left of the text.</summary>
    Left = 4,

    /// <summary><c>right</c>: in vertical text the underline is on the right of the text.</summary>
    Right = 8,
}

/// <summary><c>image-rendering</c> (Images 3 §5.3).</summary>
public enum ImageRenderingKind : byte
{
    /// <summary><c>auto</c> (initial): smooth.</summary>
    Auto,

    /// <summary><c>smooth</c> / <c>high-quality</c>.</summary>
    Smooth,

    /// <summary><c>crisp-edges</c>.</summary>
    CrispEdges,

    /// <summary><c>pixelated</c>.</summary>
    Pixelated,
}

/// <summary>The <c>pointer-events</c> property as it applies to HTML content (CSS UI 4 §6.3).</summary>
public enum PointerEventsKind : byte
{
    /// <summary><c>auto</c>, and the SVG-only painted/fill/stroke keywords, which behave as <c>auto</c> outside SVG.</summary>
    Auto,

    /// <summary><c>none</c>: the element is never the target of a pointer event; its descendants still can be.</summary>
    None,
}

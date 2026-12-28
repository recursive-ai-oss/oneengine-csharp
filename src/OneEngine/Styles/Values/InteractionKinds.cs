using System;
using System.Collections.Generic;
using System.Threading;
namespace OneRender.Style;

/// <summary>The computed value of <c>app-region</c>, the non-standard property application shells use to mark the parts of a frameless window that move it.</summary>
public enum AppRegionKind : byte
{
    /// <summary><c>none</c>, the initial value: the element is not part of a drag region.</summary>
    None,

    /// <summary><c>drag</c>: the element's border box moves the window.</summary>
    Drag,

    /// <summary><c>no-drag</c>: the element's border box is cut out of a drag region.</summary>
    NoDrag,
}

/// <summary>The computed value of <c>resize</c> (CSS UI 4 §5.1): which dimensions the user may change by dragging the box's resize handle.</summary>
public enum ResizeKind : byte
{
    /// <summary><c>none</c>, the initial value: no handle.</summary>
    None,

    /// <summary><c>both</c>: width and height.</summary>
    Both,

    /// <summary><c>horizontal</c>: width only.</summary>
    Horizontal,

    /// <summary><c>vertical</c>: height only.</summary>
    Vertical,

    /// <summary><c>block</c>: the block dimension of the box's writing mode.</summary>
    Block,

    /// <summary><c>inline</c>: the inline dimension of the box's writing mode.</summary>
    Inline,
}

using RecursiveAI.OneEngine;

namespace OneRender.Style;

public partial struct ComputedValues
{
    /// <summary>The computed value of a longhand as <c>getComputedStyle</c> writes it, or null for a property that has no text here.</summary>
    /// <param name="property">The property's name.</param>
    public readonly string? GetPropertyValue(string property) => ComputedValueText.Get(property, in this);

    // What changing an element's style from a to b leaves to do.
    internal static Dirt Difference(in ComputedValues a, in ComputedValues b)
    {
        if (ValueEquals(in a, in b))
        {
            return Dirt.None;
        }

        // Neither layout nor paint reads these: hit testing and input ask the style when they need them.
        ComputedValues t = a;
        t.PointerEvents = b.PointerEvents;
        t.Cursor = b.Cursor;
        t.CursorUrl = b.CursorUrl;
        t.CursorHasHotspot = b.CursorHasHotspot;
        t.CursorHotspotX = b.CursorHotspotX;
        t.CursorHotspotY = b.CursorHotspotY;

        Dirt dirt = a.Visibility != b.Visibility || a.Inert != b.Inert || a.Ext.InteractivityInert != b.Ext.InteractivityInert ? Dirt.Accessibility : Dirt.None;
        t.Inert = b.Inert;
        t.InertAttribute = b.InertAttribute;
        t.Ext.InteractivityInert = b.Ext.InteractivityInert;
        if (ValueEquals(in t, in b))
        {
            return dirt;
        }

        if (!a.Display.Equals(b.Display) || a.Position != b.Position || a.Floating != b.Floating || a.OverflowX != b.OverflowX || a.OverflowY != b.OverflowY
            || a.WritingMode != b.WritingMode || a.WhiteSpaceCollapse != b.WhiteSpaceCollapse || a.ListStylePosition != b.ListStylePosition
            || !string.Equals(a.ListStyleType, b.ListStyleType, System.StringComparison.Ordinal) || a.Content != b.Content)
        {
            return dirt | Dirt.Boxes | Dirt.Layout | Dirt.Paint;
        }

        // Values that move nothing, over what DiffersOnlyInPaint already allows. visibility: collapse takes a row or a flex item out
        // of its line; visible and hidden lay out alike. z-index orders painting; to or from auto makes or unmakes a stacking context.
        if (a.Visibility != VisibilityKind.Collapse && b.Visibility != VisibilityKind.Collapse)
        {
            t.Visibility = b.Visibility;
        }

        if (!a.ZIndexAuto && !b.ZIndexAuto)
        {
            t.ZIndex = b.ZIndex;
        }

        t.EmptyCells = b.EmptyCells;
        t.Ext.ForcedColorAdjust = b.Ext.ForcedColorAdjust;
        t.Ext.FontPalette = b.Ext.FontPalette;
        t.Ext.SkipInk = b.Ext.SkipInk;
        return dirt | (DiffersOnlyInPaint(in t, in b) ? Dirt.Paint : Dirt.Layout | Dirt.Paint);
    }

    /// <summary>
    /// True when two styles differ at most in values that only paint reads (colors, backgrounds, shadows, outlines, text decoration,
    /// and opacity that stays on one side of 1; transforms, filters and masks can make containing blocks or ink overflow, so they take the layout path), so a change from one to the other needs a repaint and no layout. Layout reads none of these; anything
    /// not listed here is assumed to matter to layout.
    /// </summary>
    /// <summary>True when two styles differ only in insets, transforms and what <see cref="DiffersOnlyInPaint"/> allows.</summary>
    internal static bool DiffersOnlyInPlacement(in ComputedValues a, in ComputedValues b)
    {
        ComputedValues t = a;
        t.Left = b.Left;
        t.Right = b.Right;
        t.Top = b.Top;
        t.Bottom = b.Bottom;
        t.Transform = b.Transform;
        t.Translate = b.Translate;
        t.Rotate = b.Rotate;
        t.Scale = b.Scale;
        t.TransformOrigin = b.TransformOrigin;
        t.TransformOriginZ = b.TransformOriginZ;
        return EqualPastPaint(ref t, in b);
    }

    internal static bool DiffersOnlyInPaint(in ComputedValues a, in ComputedValues b)
    {
        ComputedValues t = a;
        return EqualPastPaint(ref t, in b);
    }

    // DiffersOnlyInPaint on a copy the caller gives up: a style is large, and this writes over it.
    private static bool EqualPastPaint(ref ComputedValues t, in ComputedValues b)
    {
        // An inline box with opacity below 1 makes a stacking context, and the absolutely positioned boxes inside it are placed under its
        // fragment (CSS Will Change 1 section 3), so crossing 1 changes the fragment tree and takes the layout path.
        if ((t.Opacity < 1.0) != (b.Opacity < 1.0))
        {
            return false;
        }

        // Collapsed borders take their colors from the cells, rows, columns and table when the table is laid out (CSS 2 section 17.6.2),
        // so a color that changes on a part of such a table lays it out again.
        if (b.BorderCollapse == BorderCollapseKind.Collapse && b.Display.Inside is InnerDisplay.Table or (>= InnerDisplay.TableRowGroup and <= InnerDisplay.TableColumn)
            && (!t.Color.Equals(b.Color) || !t.BorderTopColor.Equals(b.BorderTopColor) || !t.BorderRightColor.Equals(b.BorderRightColor)
                || !t.BorderBottomColor.Equals(b.BorderBottomColor) || !t.BorderLeftColor.Equals(b.BorderLeftColor)))
        {
            return false;
        }

        // The size of the container around the box is kept for the styles computed below it; what its own cq lengths come to is in their values.
        t.ContainerW = b.ContainerW;
        t.ContainerH = b.ContainerH;
        t.OwnContainerW = b.OwnContainerW;
        t.OwnContainerH = b.OwnContainerH;
        t.ReadsFontMetrics = b.ReadsFontMetrics;
        // What a later change will move over time, or how input and scrolling treat the box: none of it places anything.
        t.TransitionProperty = b.TransitionProperty;
        t.TransitionDuration = b.TransitionDuration;
        t.TransitionTimingFunction = b.TransitionTimingFunction;
        t.TransitionDelay = b.TransitionDelay;
        t.TransitionBehavior = b.TransitionBehavior;
        t.PointerEvents = b.PointerEvents;
        t.TouchAction = b.TouchAction;
        t.ScrollBehavior = b.ScrollBehavior;
        t.OverscrollX = b.OverscrollX;
        t.OverscrollY = b.OverscrollY;
        t.OverflowAnchor = b.OverflowAnchor;
        t.ScrollInitialTarget = b.ScrollInitialTarget;
        t.Ext.UserSelect = b.Ext.UserSelect;
        t.Color = b.Color;
        t.BackgroundColor = b.BackgroundColor;
        t.BorderTopColor = b.BorderTopColor;
        t.BorderRightColor = b.BorderRightColor;
        t.BorderBottomColor = b.BorderBottomColor;
        t.BorderLeftColor = b.BorderLeftColor;
        t.Background = b.Background;
        t.BoxShadow = b.BoxShadow;
        t.TextShadow = b.TextShadow;
        t.OutlineWidth = b.OutlineWidth;
        t.OutlineStyle = b.OutlineStyle;
        t.OutlineAuto = b.OutlineAuto;
        t.OutlineColor = b.OutlineColor;
        t.OutlineOffset = b.OutlineOffset;
        t.OutlineOffsetInset = b.OutlineOffsetInset;
        t.TextDecorationLine = b.TextDecorationLine;
        t.TextDecorationStyle = b.TextDecorationStyle;
        t.TextDecorationColor = b.TextDecorationColor;
        t.TextDecorationThickness = b.TextDecorationThickness;
        t.TextUnderlineOffset = b.TextUnderlineOffset;
        t.TextUnderlinePosition = b.TextUnderlinePosition;
        t.ObjectFit = b.ObjectFit;
        t.ObjectPosition = b.ObjectPosition;
        t.ImageRendering = b.ImageRendering;
        t.Opacity = b.Opacity;
        t.Ext.EmphasisColor = b.Ext.EmphasisColor;
        t.Ext.FillColor = b.Ext.FillColor;
        t.AccentColor = b.AccentColor;
        t.AccentColorAuto = b.AccentColorAuto;
        t.CaretColor = b.CaretColor;
        t.CaretColorAuto = b.CaretColorAuto;
        t.ColorScheme = b.ColorScheme;
        t.DarkScheme = b.DarkScheme;
        t.Cursor = b.Cursor;
        t.CursorUrl = b.CursorUrl;
        t.CursorHasHotspot = b.CursorHasHotspot;
        t.CursorHotspotX = b.CursorHotspotX;
        t.CursorHotspotY = b.CursorHotspotY;
        t.ScrollbarColorAuto = b.ScrollbarColorAuto;
        t.ScrollbarThumbColor = b.ScrollbarThumbColor;
        t.ScrollbarTrackColor = b.ScrollbarTrackColor;
        t.HostScope = b.HostScope;
        t.HasHostScope = b.HasHostScope;
        t.ControlState = b.ControlState;
        t.NativeFrame = b.NativeFrame;
        t.ControlFraction = b.ControlFraction;
        return ValueEquals(in t, in b);
    }
}

using System;
using System.Collections.Generic;
using System.Threading;
namespace OneRender.Style;

/// <summary>A computed <c>display</c> value in the two-value form of CSS Display 3 §2 (<c>block flow</c>, <c>inline flow-root</c>, <c>block flow list-item</c>, ...).</summary>
public readonly struct DisplayType : IEquatable<DisplayType>
{
    /// <summary>Creates a display value.</summary>
    /// <param name="outside">The outer type.</param>
    /// <param name="inside">The inner type.</param>
    /// <param name="isListItem">True for <c>list-item</c>.</param>
    public DisplayType(OuterDisplay outside, InnerDisplay inside, bool isListItem = false)
        : this(outside, inside, isListItem, false)
    {
    }

    /// <summary>Creates a display type that may be a run-in.</summary>
    /// <param name="outside">The outer type.</param>
    /// <param name="inside">The inner type.</param>
    /// <param name="isListItem">True for <c>list-item</c>.</param>
    /// <param name="isRunIn">True for <c>run-in</c>: an inline-level box that merges into the block that follows it (CSS Display 3 §7).</param>
    public DisplayType(OuterDisplay outside, InnerDisplay inside, bool isListItem, bool isRunIn)
    {
        Outside = outside;
        Inside = inside;
        IsListItem = isListItem;
        IsRunIn = isRunIn;
    }

    /// <summary>The outer display type.</summary>
    public OuterDisplay Outside { get; }

    /// <summary>The inner display type, or the table role for <see cref="OuterDisplay.TableInternal"/>.</summary>
    public InnerDisplay Inside { get; }

    /// <summary>True when the box also generates a marker.</summary>
    public bool IsListItem { get; }

    /// <summary>True for <c>run-in</c> (<c>run-in flow</c>): an inline-level box that, with the sequence of run-ins around it, is moved into the block that follows (CSS Display 3 §7). Blockifying drops it.</summary>
    public bool IsRunIn { get; }

    /// <summary>The inner display type is <c>math</c> (MathML Core section 4.1); the box is laid out as flow unless a MathML element has it.</summary>
    public bool IsMath { get; init; }

    /// <summary><c>inline flow</c>, the initial value.</summary>
    public static DisplayType Inline => new(OuterDisplay.Inline, InnerDisplay.Flow);

    /// <summary><c>block flow</c>.</summary>
    public static DisplayType Block => new(OuterDisplay.Block, InnerDisplay.Flow);

    /// <summary><c>none</c>.</summary>
    public static DisplayType None => new(OuterDisplay.None, InnerDisplay.Flow);

    /// <summary>True for the ruby-base, ruby-text and ruby container types, which take part in a ruby container's structure (CSS Ruby 1 §2.1).</summary>
    public bool IsRubyInternal => Inside is InnerDisplay.RubyBase or InnerDisplay.RubyText or InnerDisplay.RubyBaseContainer or InnerDisplay.RubyTextContainer;

    /// <summary>True for <c>display: none</c>.</summary>
    public bool IsNone => Outside == OuterDisplay.None;

    /// <summary>True for <c>display: contents</c>.</summary>
    public bool IsContents => Outside == OuterDisplay.Contents;

    /// <summary>True for block-level display types.</summary>
    public bool IsBlockLevel => Outside == OuterDisplay.Block;

    /// <summary>True for inline-level display types.</summary>
    public bool IsInlineLevel => Outside == OuterDisplay.Inline;

    /// <summary>
    /// The blockified value (CSS Display 3 §2.7): inline-level types become block-level with the same inner type;
    /// plain <c>inline</c> becomes <c>block flow</c>; table-internal types become <c>block flow</c>; <c>none</c> and <c>contents</c> stay.
    /// </summary>
    public DisplayType Blockified() => Outside switch
    {
        OuterDisplay.Inline => new DisplayType(OuterDisplay.Block, IsRubyInternal ? InnerDisplay.Flow : Inside, IsListItem) { IsMath = IsMath },
        OuterDisplay.TableInternal => Block,
        _ => this,
    };

    /// <summary>The value as CSS text, in the shortest form CSSOM serializes (<c>block</c>, <c>inline-block</c>, <c>list-item</c>, <c>flex</c>, ...).</summary>
    public string ToCss()
    {
        switch (Outside)
        {
            case OuterDisplay.None:
                return "none";
            case OuterDisplay.Contents:
                return "contents";
            case OuterDisplay.TableInternal:
                return Inside switch
                {
                    InnerDisplay.TableRowGroup => "table-row-group",
                    InnerDisplay.TableHeaderGroup => "table-header-group",
                    InnerDisplay.TableFooterGroup => "table-footer-group",
                    InnerDisplay.TableRow => "table-row",
                    InnerDisplay.TableCell => "table-cell",
                    InnerDisplay.TableColumnGroup => "table-column-group",
                    InnerDisplay.TableColumn => "table-column",
                    _ => "table-caption",
                };
        }

        bool block = Outside == OuterDisplay.Block;
        if (IsMath)
        {
            return block ? "block math" : "math";
        }

        if (IsRunIn)
        {
            return "run-in";
        }

        if (IsListItem)
        {
            return Inside == InnerDisplay.Flow ? (block ? "list-item" : "inline list-item") : (block ? string.Empty : "inline ") + InsideName(Inside) + " list-item";
        }

        return Inside switch
        {
            InnerDisplay.Flow => block ? "block" : "inline",
            InnerDisplay.FlowRoot => block ? "flow-root" : "inline-block",
            InnerDisplay.Table => block ? "table" : "inline-table",
            InnerDisplay.Flex => block ? "flex" : "inline-flex",
            InnerDisplay.Grid => block ? "grid" : "inline-grid",
            InnerDisplay.GridLanes => block ? "grid-lanes" : "inline-grid-lanes",
            InnerDisplay.RubyBase => "ruby-base",
            InnerDisplay.RubyText => "ruby-text",
            InnerDisplay.RubyBaseContainer => "ruby-base-container",
            InnerDisplay.RubyTextContainer => "ruby-text-container",
            _ => block ? "block ruby" : "ruby",
        };
    }

    private static string InsideName(InnerDisplay inside) => inside switch
    {
        InnerDisplay.FlowRoot => "flow-root",
        InnerDisplay.Table => "table",
        InnerDisplay.Flex => "flex",
        InnerDisplay.Grid => "grid",
        InnerDisplay.GridLanes => "grid-lanes",
        _ => "flow",
    };

    /// <inheritdoc />
    public bool Equals(DisplayType other) => Outside == other.Outside && Inside == other.Inside && IsListItem == other.IsListItem && IsRunIn == other.IsRunIn && IsMath == other.IsMath;

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is DisplayType d && Equals(d);

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(Outside, Inside, IsListItem, IsRunIn, IsMath);

    /// <summary>Equality.</summary>
    public static bool operator ==(DisplayType left, DisplayType right) => left.Equals(right);

    /// <summary>Inequality.</summary>
    public static bool operator !=(DisplayType left, DisplayType right) => !left.Equals(right);

    /// <inheritdoc />
    public override string ToString() => ToCss();
}

/// <summary>A computed border radius for one corner: horizontal and vertical radii, each a non-negative length-percentage (CSS Backgrounds 3 §5.1).</summary>
public readonly struct CornerRadius
{
    internal CornerRadius(Length horizontal, Length vertical)
    {
        Horizontal = horizontal;
        Vertical = vertical;
    }

    internal CornerRadius Scaled(double factor) => new(Horizontal.Scaled(factor), Vertical.Scaled(factor));

    /// <summary>The horizontal radius.</summary>
    public Length Horizontal { get; }

    /// <summary>The vertical radius.</summary>
    public Length Vertical { get; }
}

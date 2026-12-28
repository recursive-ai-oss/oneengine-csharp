namespace RecursiveAI.OneEngine;

// The computed style, typed, in five immutable groups. Each property is an init-only member of exactly one record, added
// in further partial declarations; values are computed values. The record's value equality is what interning uses, so a
// member that is a collection needs a type that compares by content.

/// <summary>Inherited properties that are not about text.</summary>
public sealed partial record InheritedStyle;

/// <summary>Fonts, color and the other inherited text properties.</summary>
public sealed partial record TextStyle;

/// <summary>Display, position, sizes, spacing, borders' widths, flex, grid and table placement.</summary>
public sealed partial record BoxStyle;

/// <summary>Backgrounds, border colors and styles, shadows, outlines, transforms, opacity and effects.</summary>
public sealed partial record PaintStyle;

/// <summary>Whatever few elements set, custom properties included.</summary>
public sealed partial record RareStyle;

/// <summary>One computed style: five references. Groups that did not change are the same object.</summary>
public readonly record struct ComputedStyle(
    InheritedStyle Inherited, TextStyle Text, BoxStyle Box, PaintStyle Paint, RareStyle Rare);

/// <summary>An interned computed style in a <see cref="StyleTable"/>. The default value is no style.</summary>
public readonly record struct StyleId(int Value)
{
    /// <summary>True for no style.</summary>
    public bool IsNone => Value == 0;
}

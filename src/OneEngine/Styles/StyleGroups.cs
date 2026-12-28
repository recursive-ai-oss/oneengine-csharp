using System.Runtime.CompilerServices;

namespace RecursiveAI.OneEngine;

// The computed style, typed, in five immutable groups. Each property is a member of exactly one record, added in further
// partial declarations; values are computed values. Members have internal setters that only StyleBuilder's caller uses,
// on a copy it owns: a record is never changed once it is part of a built style. The record's value equality is what
// interning uses, so a member that is a collection needs a type that compares by content.

/// <summary>Inherited properties that are not about text.</summary>
public sealed partial record InheritedStyle
{
    /// <summary>The initial values.</summary>
    public static InheritedStyle Initial { get; } = new();
}

/// <summary>Fonts, color and the other inherited text properties.</summary>
public sealed partial record TextStyle
{
    /// <summary>The initial values.</summary>
    public static TextStyle Initial { get; } = new();
}

/// <summary>Display, position, sizes, spacing, borders' widths, flex, grid and table placement.</summary>
public sealed partial record BoxStyle
{
    /// <summary>The initial values.</summary>
    public static BoxStyle Initial { get; } = new();
}

/// <summary>Backgrounds, border colors and styles, shadows, outlines, transforms, opacity and effects.</summary>
public sealed partial record PaintStyle
{
    /// <summary>The initial values.</summary>
    public static PaintStyle Initial { get; } = new();
}

/// <summary>Whatever few elements set, custom properties included.</summary>
public sealed partial record RareStyle
{
    /// <summary>The initial values.</summary>
    public static RareStyle Initial { get; } = new();
}

/// <summary>One computed style: five references. Groups that did not change are the same object.</summary>
public readonly record struct ComputedStyle(
    InheritedStyle Inherited, TextStyle Text, BoxStyle Box, PaintStyle Paint, RareStyle Rare)
{
    /// <summary>The style in which every property has its initial value.</summary>
    public static ComputedStyle Initial =>
        new(InheritedStyle.Initial, TextStyle.Initial, BoxStyle.Initial, PaintStyle.Initial, RareStyle.Initial);

    /// <summary>
    /// What changing an element's style from <paramref name="old"/> to <paramref name="now"/> leaves to do. A group that
    /// is the same object costs one test.
    /// </summary>
    public static Dirt Difference(in ComputedStyle old, in ComputedStyle now)
    {
        Dirt dirt = Dirt.None;
        if (!ReferenceEquals(old.Inherited, now.Inherited) && !old.Inherited.Equals(now.Inherited))
        {
            dirt |= StyleProperties.Difference(StyleGroup.Inherited, in old, in now);
        }

        if (!ReferenceEquals(old.Text, now.Text) && !old.Text.Equals(now.Text))
        {
            dirt |= StyleProperties.Difference(StyleGroup.Text, in old, in now);
        }

        if (!ReferenceEquals(old.Box, now.Box) && !old.Box.Equals(now.Box))
        {
            dirt |= StyleProperties.Difference(StyleGroup.Box, in old, in now);
        }

        if (!ReferenceEquals(old.Paint, now.Paint) && !old.Paint.Equals(now.Paint))
        {
            dirt |= StyleProperties.Difference(StyleGroup.Paint, in old, in now);
        }

        if (!ReferenceEquals(old.Rare, now.Rare) && !old.Rare.Equals(now.Rare))
        {
            dirt |= StyleProperties.Difference(StyleGroup.Rare, in old, in now);
        }

        return dirt;
    }

    /// <summary>
    /// The computed value of a longhand as <c>getComputedStyle</c> writes it, or null for a property that has no typed
    /// value.
    /// </summary>
    public string? GetPropertyValue(string name) => StyleProperties.Find(name)?.Serialize(in this);
}

/// <summary>An interned computed style in a <see cref="StyleTable"/>. The default value is no style.</summary>
public readonly record struct StyleId(int Value)
{
    /// <summary>True for no style.</summary>
    public bool IsNone => Value == 0;
}

// Groups in a table are one object per value, so styles compare and hash by reference.
internal sealed class StyleIdentity : System.Collections.Generic.IEqualityComparer<ComputedStyle>
{
    public static readonly StyleIdentity Instance = new();

    public bool Equals(ComputedStyle x, ComputedStyle y) =>
        ReferenceEquals(x.Inherited, y.Inherited) && ReferenceEquals(x.Text, y.Text) && ReferenceEquals(x.Box, y.Box)
        && ReferenceEquals(x.Paint, y.Paint) && ReferenceEquals(x.Rare, y.Rare);

    public int GetHashCode(ComputedStyle obj) => System.HashCode.Combine(
        RuntimeHelpers.GetHashCode(obj.Inherited), RuntimeHelpers.GetHashCode(obj.Text), RuntimeHelpers.GetHashCode(obj.Box),
        RuntimeHelpers.GetHashCode(obj.Paint), RuntimeHelpers.GetHashCode(obj.Rare));
}

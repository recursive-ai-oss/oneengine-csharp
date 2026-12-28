using System;
using System.Collections.Generic;
using System.Text;

namespace OneRender.Style;

/// <summary>One <c>box-shadow</c> or <c>text-shadow</c> entry; lengths are px.</summary>
public readonly record struct ShadowSpec(ColorValue Color, double OffsetX, double OffsetY, double Blur, double Spread, bool Inset);

/// <summary>An immutable list of shadows, first on top.</summary>
public sealed class ShadowList : IEquatable<ShadowList>
{
    internal ShadowList(ShadowSpec[] items) => Items = items;

    /// <summary>The empty list (<c>none</c>).</summary>
    public static ShadowList None { get; } = new([]);

    /// <summary>The shadows, first on top.</summary>
    public ShadowSpec[] Items { get; }

    /// <summary>The list with every offset, blur and spread multiplied by <paramref name="factor"/> (an inherited text shadow under a different zoom).</summary>
    internal ShadowList Scaled(double factor)
    {
        if (Items.Length == 0)
        {
            return this;
        }

        var scaled = new ShadowSpec[Items.Length];
        for (int i = 0; i < scaled.Length; i++)
        {
            ShadowSpec s = Items[i];
            scaled[i] = s with { OffsetX = s.OffsetX * factor, OffsetY = s.OffsetY * factor, Blur = s.Blur * factor, Spread = s.Spread * factor };
        }

        return new ShadowList(scaled);
    }

    /// <summary>The number of shadows.</summary>
    public int Count => Items.Length;

    /// <inheritdoc/>
    public bool Equals(ShadowList? other) => other is not null && System.MemoryExtensions.SequenceEqual<ShadowSpec>(Items, other.Items);

    /// <inheritdoc/>
    public override bool Equals(object? obj) => Equals(obj as ShadowList);

    /// <inheritdoc/>
    public override int GetHashCode() => Items.Length;
}

using System.Collections.Immutable;
using System.Numerics;

namespace RecursiveAI.OneEngine.Layout;

/// <summary>A rectangle in CSS pixels.</summary>
public readonly record struct RectF(float X, float Y, float Width, float Height)
{
    /// <summary>True if it covers nothing.</summary>
    public bool IsEmpty => !(Width > 0 && Height > 0);
}

/// <summary>A child fragment at its offset in the parent. The offset is here so a moved child is the same object.</summary>
public readonly record struct FragmentChild(Vector2 Offset, Fragment Fragment);

/// <summary>
/// The result of laying out a box, or one piece of it. Immutable and relative to itself, so an unchanged subtree is
/// referenced again and never copied, and any thread may read it. Text and other content come as subclasses.
/// </summary>
public class Fragment
{
    /// <summary>Creates a fragment.</summary>
    public Fragment(BoxId box, NodeId node, Vector2 size, ImmutableArray<FragmentChild> children)
    {
        Box = box;
        Node = node;
        Size = size;
        Children = children.IsDefault ? [] : children;
    }

    /// <summary>The box laid out.</summary>
    public BoxId Box { get; }

    /// <summary>The node the box came from; for an anonymous box the nearest element.</summary>
    public NodeId Node { get; }

    /// <summary>The border-box size.</summary>
    public Vector2 Size { get; }

    /// <summary>The children in order.</summary>
    public ImmutableArray<FragmentChild> Children { get; }
}

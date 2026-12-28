using System.Collections.Immutable;
using System.Numerics;
using OneRender.Painting;

namespace RecursiveAI.OneEngine.Layout;

// What the page thread hands the compositor. Everything reachable from a FrameCommit is immutable.

/// <summary>
/// A run of drawing: the unit of caching and damage. The same id and version mean the same pixels.
/// </summary>
public sealed class DisplayChunk
{
    internal DisplayChunk(ulong id, ulong version, RectF bounds, DisplayList content, ImmutableArray<ulong> transforms, bool readsBackdrop, PaintColor? solid)
    {
        Id = id;
        Version = version;
        Bounds = bounds;
        Content = content;
        Transforms = transforms;
        ReadsBackdrop = readsBackdrop;
        Solid = solid;
    }

    /// <summary>The same chunk from commit to commit.</summary>
    public ulong Id { get; }

    /// <summary>Goes up when the chunk's pixels may differ.</summary>
    public ulong Version { get; }

    /// <summary>What the chunk can draw on, in its space: root coordinates with every scroll transform around it at zero.</summary>
    public RectF Bounds { get; }

    /// <summary>The drawing, with the clips and transforms around it. It is never changed.</summary>
    public DisplayList Content { get; }

    /// <summary>The ids of the scroll driven transforms in <see cref="Content"/>, outermost first.</summary>
    public ImmutableArray<ulong> Transforms { get; }

    /// <summary>True when drawing it reads the pixels under it.</summary>
    public bool ReadsBackdrop { get; }

    // Set for a chunk that is one plain rectangle of an opaque color: moving pixels of it over itself changes nothing.
    internal PaintColor? Solid { get; }
}

/// <summary>A scroll driven transform and what surrounds it. Space 0 is the root, which nothing moves.</summary>
/// <param name="Parent">Index of the space around this one, -1 for the root.</param>
/// <param name="Transform">The id of the transform item, 0 for the root.</param>
/// <param name="Above">The linear part of the static transforms around the transform: a change of its translation moves the screen by this much of it.</param>
public readonly record struct SpaceNode(int Parent, ulong Transform, Matrix3x2 Above);

/// <summary>Chunks that move together. An unchanged layer is the same object as in the commit before.</summary>
/// <param name="Space">Index into <see cref="FrameCommit.Spaces"/>.</param>
/// <param name="Chunks">In paint order.</param>
public sealed record Layer(int Space, ImmutableArray<DisplayChunk> Chunks);

/// <summary>A part of a space whose pixels changed.</summary>
/// <param name="Space">The <see cref="SpaceNode.Transform"/> of the space.</param>
/// <param name="Rect">In the space's coordinates, as <see cref="DisplayChunk.Bounds"/>.</param>
public readonly record struct Damage(ulong Space, RectF Rect);

/// <summary>
/// A scroll range and the page's offset in it. The compositor keeps its own offset while <paramref name="Version"/> is the same, and
/// takes <paramref name="Offset"/> when the page (script, navigation, anchoring) has moved it.
/// </summary>
/// <param name="Key">The same scroller from commit to commit; 0 for the viewport.</param>
/// <param name="Space">The space that the scroller sits in, not the one its content moves in.</param>
/// <param name="Port">Where it takes input, in the coordinates of <paramref name="Space"/>.</param>
/// <param name="Offset">The page's offset.</param>
/// <param name="Min">The smallest offset.</param>
/// <param name="Max">The largest offset.</param>
/// <param name="Version">Goes up when the page moved the offset itself.</param>
/// <param name="TakesX">Whether the user's input scrolls it sideways; false for <c>overflow: hidden</c>, which only script scrolls.</param>
/// <param name="TakesY">The same up and down.</param>
public readonly record struct ScrollFrame(long Key, int Space, RectF Port, Vector2 Offset, Vector2 Min, Vector2 Max, uint Version, bool TakesX, bool TakesY)
{
    /// <summary>
    /// Whether a sideways scroll that it cannot use stops at it (<c>overscroll-behavior-x</c> of <c>contain</c> or <c>none</c>).
    /// </summary>
    public bool ContainsX { get; init; }

    /// <summary>The same up and down.</summary>
    public bool ContainsY { get; init; }

    /// <summary>Whether a scroll by input ends at a snap position, which only the page knows, so it has to go through the page.</summary>
    public bool Snaps { get; init; }

    /// <summary>
    /// The <see cref="Key"/> of the scroller around this one, 0 for the viewport. It takes input only where those around it do.
    /// </summary>
    public long Parent { get; init; }
}

/// <summary>What scrolling does to a commit's transforms: scroll containers, the viewport, fixed and sticky boxes and scroll bar thumbs.</summary>
public abstract class ScrollMotion
{
    /// <summary>The ids of the transforms it moves.</summary>
    public abstract ReadOnlySpan<ulong> Transforms { get; }

    /// <summary>True when a scroll also moves something only the page thread can place, so scrolling has to go through the page.</summary>
    public abstract bool NeedsPage { get; }

    /// <summary>The translation of each of <see cref="Transforms"/> with the scrollers at these offsets.</summary>
    /// <param name="scrollers">The commit's scroll frames.</param>
    /// <param name="offsets">An offset for each of them.</param>
    /// <param name="translations">Receives one translation for each transform.</param>
    public abstract void Resolve(ReadOnlySpan<ScrollFrame> scrollers, ReadOnlySpan<Vector2> offsets, Span<Vector2> translations);
}

/// <summary>
/// One frame's picture: the spaces (parents before children), the layers in paint order, the scrollers, and what differs from the
/// commit before.
/// </summary>
public sealed record FrameCommit(
    long Number,
    Vector2 Viewport,
    ImmutableArray<SpaceNode> Spaces,
    ImmutableArray<Layer> Layers,
    ImmutableArray<ScrollFrame> Scrollers,
    ScrollMotion Motion,
    ImmutableArray<Damage> Damage);

/// <summary>The compositor as the page thread sees it. Both members are safe from any thread and do not wait for drawing.</summary>
public interface ICompositor
{
    /// <summary>Takes a commit; a later one replaces an earlier one not yet drawn, their damage combined.</summary>
    void Submit(FrameCommit commit);

    /// <summary>Where the compositor has scrolled a scroll frame to. Reading it never flushes anything.</summary>
    bool TryGetScroll(long scroller, out Vector2 offset);
}

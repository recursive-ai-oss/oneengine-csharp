using System.Collections.Immutable;
using System.Numerics;

namespace RecursiveAI.OneEngine.Layout;

// What the page thread hands the compositor. Everything reachable from a FrameCommit is immutable.

/// <summary>Why a node has a layer or a space of its own.</summary>
public enum LayerReason : byte
{
    /// <summary>The document.</summary>
    Root,

    /// <summary>A scroll container.</summary>
    Scroller,

    /// <summary>position: fixed.</summary>
    Fixed,

    /// <summary>position: sticky.</summary>
    Sticky,

    /// <summary>A transform.</summary>
    Transform,

    /// <summary>Opacity, filter or another effect over the content as a group.</summary>
    Effect,

    /// <summary>A clip.</summary>
    Clip,

    /// <summary>Content that only split off to keep paint order around another layer.</summary>
    Content,
}

/// <summary>The same layer or space from commit to commit. <paramref name="Part"/> tells several of one node and reason apart.</summary>
public readonly record struct LayerId(NodeId Node, LayerReason Reason, ushort Part = 0);

/// <summary>The same chunk from commit to commit.</summary>
public readonly record struct ChunkId(BoxId Box, ushort Part);

/// <summary>Recorded drawing. The paint team's display list derives from it; it must not change once in a chunk.</summary>
public abstract class DisplayContent
{
}

/// <summary>
/// A run of drawing: the unit of caching and damage. The same id and version mean the same pixels. A chunk that changed
/// where nothing can see it has a new version and no content: stale, to be painted before it can show.
/// </summary>
public sealed record DisplayChunk(ChunkId Id, ulong Version, RectF Bounds, DisplayContent? Content);

/// <summary>A chunk at its offset in the layer's space.</summary>
public readonly record struct PlacedChunk(Vector2 Offset, DisplayChunk Chunk);

/// <summary>
/// A scroll range and the page's offset in it. The compositor keeps its own offset while <paramref name="Version"/> is
/// the same, and takes <paramref name="Offset"/> when the page (script, navigation, anchoring) has moved it.
/// </summary>
public sealed record ScrollFrame(Vector2 Offset, Vector2 Min, Vector2 Max, uint Version);

/// <summary>position: sticky, resolved against the nearest scroll frame above.</summary>
public sealed record StickyFrame(RectF Box, RectF Container, float? Top, float? Right, float? Bottom, float? Left);

/// <summary>A transform or opacity animation the compositor can run alone; layout and paint supply subclasses.</summary>
public abstract record LayerAnimation(double StartTime, double Duration);

/// <summary>
/// A coordinate space with its clip and effect, inheriting from its parent. Layers name a space, so content that escapes
/// an ancestor's scroll or clip (fixed, absolute) simply names another one, whatever the paint order.
/// </summary>
public sealed record SpaceNode(LayerId Id, int Parent)
{
    /// <summary>Position in the parent space.</summary>
    public Vector2 Offset { get; init; }

    /// <summary>The transform about the origin of this space.</summary>
    public Matrix4x4 Transform { get; init; } = Matrix4x4.Identity;

    /// <summary>The clip, in this space before scrolling.</summary>
    public RectF? Clip { get; init; }

    /// <summary>Corner radii of the clip: top left, top right, bottom right, bottom left.</summary>
    public Vector4 ClipRadii { get; init; }

    /// <summary>Group opacity over everything in this space and below.</summary>
    public float Opacity { get; init; } = 1;

    /// <summary>Set for a scroll container.</summary>
    public ScrollFrame? Scroll { get; init; }

    /// <summary>Set for a sticky box.</summary>
    public StickyFrame? Sticky { get; init; }

    /// <summary>Animations of this space.</summary>
    public ImmutableArray<LayerAnimation> Animations { get; init; } = [];
}

/// <summary>Chunks that move together. An unchanged layer is the same object as in the commit before.</summary>
public sealed record Layer(LayerId Id, int Space, RectF Bounds, ImmutableArray<PlacedChunk> Chunks);

/// <summary>A part of a layer, in its space, whose pixels changed.</summary>
public readonly record struct Damage(LayerId Layer, RectF Rect);

/// <summary>
/// One frame's picture: the spaces (parents before children; index 0 the root, parent -1), the layers in paint order, and
/// what differs from the commit before.
/// </summary>
public sealed record FrameCommit(
    long Number,
    Vector2 Viewport,
    float Scale,
    ImmutableArray<SpaceNode> Spaces,
    ImmutableArray<Layer> Layers,
    ImmutableArray<Damage> Damage);

/// <summary>The compositor as the page thread sees it. Both members are safe from any thread and do not block.</summary>
public interface ICompositor
{
    /// <summary>Takes a commit; a later one replaces an earlier one not yet drawn, their damage combined.</summary>
    void Submit(FrameCommit commit);

    /// <summary>Where the compositor has scrolled a scroll frame to. Reading it never flushes anything.</summary>
    bool TryGetScroll(LayerId scroller, out Vector2 offset);
}

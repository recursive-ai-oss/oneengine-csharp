using System.Collections.Immutable;
using System.Numerics;
using OneRender.Layout;
using OneRender.Tree;
using RecursiveAI.OneEngine.Layout;

namespace OneRender.Painting;

/// <summary>
/// Turns a page's painted list into <see cref="FrameCommit"/>s. The list is cut into chunks at the scroll driven transforms and every
/// few dozen items; a chunk whose drawing did not change is the same object as before, so a commit copies only what changed. One
/// committer serves one page, on the page's thread.
/// </summary>
public sealed class FrameCommitter
{
    // A chunk ends at an item whose id falls on this mask once it has a few, so an insertion moves no other boundary.
    private const int FewItems = 8;
    private const int ManyItems = 128;
    private const ulong CutMask = 31;

    // A clip or transform with no more items than this stays whole inside one chunk.
    private const int SmallScope = 64;

    private Dictionary<ulong, (ulong Signature, DisplayChunk Chunk, int Order, ulong Space)> _chunks = [];
    private Dictionary<ulong, (ulong Signature, DisplayChunk Chunk, int Order, ulong Space)> _next = [];
    private List<Layer> _layers = [];
    private readonly List<Painter.PaintedScroller> _scrollers = [];
    private readonly Dictionary<ulong, long> _contentOf = [];
    private readonly Dictionary<long, (Vector2 Painted, Vector2? Taken, uint Version, Box Box)> _scrolled = [];
    private readonly HashSet<int> _images = [];
    private ulong _version;
    private long _number;

    /// <summary>Says that an image's pixels changed, so chunks that show it are drawn again at the next commit.</summary>
    /// <param name="image">The image.</param>
    public void InvalidateImage(ImageHandle image) => _images.Add(image.Value);

    /// <summary>A commit of the list as it is. Call it after painting or patching, before changing the scroll positions again.</summary>
    /// <param name="painter">The painter that painted the list, with a scroll state if anything is to scroll.</param>
    /// <param name="retained">The list of its last paint.</param>
    /// <param name="viewport">The viewport's size in CSS pixels.</param>
    /// <returns>The commit. Chunks and layers that did not change are those of the commit before.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public FrameCommit Commit(Painter painter, RetainedDisplayList retained, Vector2 viewport)
    {
        ArgumentNullException.ThrowIfNull(painter);
        ArgumentNullException.ThrowIfNull(retained);
        DisplayList list = retained.Current;
        list.Validate();
        ScrollMotion motion = painter.TakeScrollMotion(_scrollers, _contentOf);
        var build = new Build(this, list, motion, viewport);
        build.Walk(0, list.Count, 0, default);
        build.Finish();

        foreach (var old in _chunks)
        {
            if (!_next.ContainsKey(old.Key))
            {
                build.Damage.Add(new Damage(old.Value.Space, old.Value.Chunk.Bounds));
            }
        }

        (_chunks, _next) = (_next, _chunks);
        _next.Clear();
        _images.Clear();
        _layers = build.Layers;
        return new FrameCommit(
            ++_number, viewport, [.. build.Spaces], [.. build.Layers], Frames(build), motion, [.. build.Damage]);
    }

    /// <summary>
    /// Brings the page up to where the compositor has scrolled: <paramref name="apply"/> is called for each scroller the compositor
    /// moved and the page has not. The box is the null handle for the viewport.
    /// </summary>
    /// <param name="compositor">The compositor that has the commits.</param>
    /// <param name="apply">Sets the page's scroll position, as a scroll by the user.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public void SyncScroll(ICompositor compositor, Action<Box, Vector2> apply)
    {
        ArgumentNullException.ThrowIfNull(compositor);
        ArgumentNullException.ThrowIfNull(apply);
        foreach (Painter.PaintedScroller s in _scrollers)
        {
            if (compositor.TryGetScroll(s.Key, out Vector2 at) && _scrolled.TryGetValue(s.Key, out var seen) && at != seen.Painted)
            {
                _scrolled[s.Key] = seen with { Taken = at };
                apply(seen.Box, at);
            }
        }
    }

    private ImmutableArray<ScrollFrame> Frames(Build build)
    {
        var frames = ImmutableArray.CreateBuilder<ScrollFrame>(_scrollers.Count);
        foreach (Painter.PaintedScroller s in _scrollers)
        {
            uint version = 1;
            if (_scrolled.TryGetValue(s.Key, out var seen))
            {
                // The page catching up with the compositor is not the page scrolling.
                version = s.Offset == seen.Painted || s.Offset == seen.Taken ? seen.Version : seen.Version + 1;
            }

            _scrolled[s.Key] = (s.Offset, null, version, s.Box);
            (int space, RectF port, long parent) = build.PortOf(s.Key);
            frames.Add(new ScrollFrame(s.Key, space, port, s.Offset, s.Min, s.Max, version, s.TakesX, s.TakesY)
            {
                ContainsX = s.ContainsX,
                ContainsY = s.ContainsY,
                Snaps = s.Snaps,
                Parent = parent,
            });
        }

        return frames.ToImmutable();
    }

    private sealed class Build
    {
        private readonly FrameCommitter _owner;
        private readonly DisplayList _list;
        private readonly HashSet<ulong> _moved = [];
        private readonly List<int> _movedAt = [];
        private readonly Dictionary<long, (int Space, RectF Port, long Parent)> _ports = [];
        private readonly List<int> _ancestors = [];
        private readonly List<ulong> _transforms = [];
        private readonly List<DisplayChunk> _layer = [];
        private readonly RectF _viewport;
        private readonly float _reach;
        private int _space;
        private Vector2 _shift;
        private int _from = -1;
        private int _to;
        private int _order;
        private int _lastOrder = -1;

        public Build(FrameCommitter owner, DisplayList list, ScrollMotion motion, Vector2 viewport)
        {
            (_owner, _list) = (owner, list);
            _viewport = new RectF(0, 0, viewport.X, viewport.Y);
            foreach (ulong id in motion.Transforms)
            {
                _moved.Add(id);
            }

            foreach (Painter.PaintedScroller s in owner._scrollers)
            {
                _reach = MathF.Max(_reach, MathF.Max(s.Max.X - s.Min.X, s.Max.Y - s.Min.Y));
                _ports[s.Key] = (0, _viewport, 0);
            }

            for (int i = 0; i < list.Count; i++)
            {
                if (IsMoved(i))
                {
                    _movedAt.Add(i);
                }
            }

            Spaces.Add(new SpaceNode(-1, 0, Matrix3x2.Identity));
        }

        public List<SpaceNode> Spaces { get; } = [];

        public List<Layer> Layers { get; } = [];

        public List<Damage> Damage { get; } = [];

        public (int Space, RectF Port, long Parent) PortOf(long key) => _ports.GetValueOrDefault(key, (0, _viewport, 0));

        private bool IsMoved(int i) => _list[i].Kind == ItemKind.PushTransform && _moved.Contains(_list[i].Id.Value);

        private bool HoldsMoved(int from, int to)
        {
            int k = _movedAt.BinarySearch(from);
            k = k < 0 ? ~k : k;
            return k < _movedAt.Count && _movedAt[k] < to;
        }

        public void Walk(int from, int to, ulong owner, Vector2 shift)
        {
            for (int i = from; i < to; i++)
            {
                DisplayItem item = _list[i];
                int end = item.MatchIndex;
                if (item.Kind is ItemKind.BeginTag or ItemKind.EndTag)
                {
                    continue;
                }

                if (IsMoved(i))
                {
                    Flush();
                    int outer = _space;
                    Matrix3x2 above = _list.RootMatrixOf(_list.ParentPushOf(i));
                    above.Translation = default;
                    Matrix3x2 own = item.Matrix;
                    NotePort(i, outer, shift);
                    Spaces.Add(new SpaceNode(outer, item.Id.Value, above));
                    EndLayer();
                    _space = Spaces.Count - 1;
                    Enter(i, end, shift + Vector2.TransformNormal(own.Translation, above));
                    EndLayer();
                    _space = outer;
                    i = end;
                }
                else if (item.Kind is ItemKind.PushClipRect or ItemKind.PushClipRoundedRect or ItemKind.PushClipPath or ItemKind.PushTransform
                    && (end - i > SmallScope || HoldsMoved(i + 1, end)))
                {
                    Flush();
                    Enter(i, end, shift);
                    i = end;
                }
                else
                {
                    // A leaf, or a scope that draws as one: a group, a filter, a mask.
                    int last = end > i ? end : i;
                    if (_from < 0)
                    {
                        _from = i;
                        _shift = shift;
                    }

                    _to = last + 1;
                    ulong id = item.Id.Value;
                    i = last;
                    if (_to - _from >= ManyItems || (_to - _from >= FewItems && ((((id ^ (id >> 32)) * 0x9E3779B97F4A7C15UL) >> 40) & CutMask) == 0))
                    {
                        Flush();
                    }
                }
            }
        }

        private void Enter(int push, int end, Vector2 shift)
        {
            _ancestors.Add(push);
            Walk(push + 1, end, _list[push].Id.Value, shift);
            Flush();
            _ancestors.RemoveAt(_ancestors.Count - 1);
        }

        // Where a scroller takes input: inside the clips around the transform that moves its content.
        private void NotePort(int push, int space, Vector2 shift)
        {
            if (!_owner._contentOf.TryGetValue(_list[push].Id.Value, out long key) || key == 0 || _ports[key].Port != _viewport)
            {
                return;
            }

            // The clips out to the next thing that scrolls: what of the scroller they cut off takes no input.
            RectF? found = null;
            for (int p = _list.ParentPushOf(push); p >= 0 && !IsMoved(p); p = _list.ParentPushOf(p))
            {
                DisplayItem clip = _list[p];
                if (clip.Kind is ItemKind.PushClipRect or ItemKind.PushClipRoundedRect)
                {
                    // A push has its shape in its own coordinates and no root bounds.
                    RectF own = OnRoot(clip.LocalBounds, _list.RootMatrixOf(_list.ParentPushOf(p)));
                    if (found is null && clip.Kind == ItemKind.PushClipRoundedRect)
                    {
                        // Pixels in a rounded corner are not the content's alone, so the rows the corners reach are left out.
                        CornerRadii r = clip.Radii;
                        float top = MathF.Max(r.TopLeftY, r.TopRightY), bottom = MathF.Max(r.BottomLeftY, r.BottomRightY);
                        own = own with { Y = own.Y + top, Height = MathF.Max(0, own.Height - top - bottom) };
                    }

                    found = found is { } inner ? Common(inner, own) : own;
                }
            }

            if (found is { } port)
            {
                long around = 0;
                for (int p = _list.ParentPushOf(push); p >= 0 && around == 0; p = _list.ParentPushOf(p))
                {
                    if (IsMoved(p) && _owner._contentOf.TryGetValue(_list[p].Id.Value, out long of) && of != key)
                    {
                        around = of;
                    }
                }

                _ports[key] = (space, port with { X = port.X - shift.X, Y = port.Y - shift.Y }, around);
            }
        }

        private static RectF Common(RectF a, RectF b)
        {
            float x = MathF.Max(a.X, b.X), y = MathF.Max(a.Y, b.Y);
            return new RectF(x, y, MathF.Max(0, MathF.Min(a.Right, b.Right) - x), MathF.Max(0, MathF.Min(a.Bottom, b.Bottom) - y));
        }

        private static RectF OnRoot(RectF r, Matrix3x2 m)
        {
            Vector2 a = Vector2.Transform(new Vector2(r.X, r.Y), m), b = Vector2.Transform(new Vector2(r.Right, r.Y), m);
            Vector2 c = Vector2.Transform(new Vector2(r.X, r.Bottom), m), d = Vector2.Transform(new Vector2(r.Right, r.Bottom), m);
            Vector2 least = Vector2.Min(Vector2.Min(a, b), Vector2.Min(c, d)), most = Vector2.Max(Vector2.Max(a, b), Vector2.Max(c, d));
            return new RectF(least.X, least.Y, most.X - least.X, most.Y - least.Y);
        }

        public void Flush()
        {
            if (_from < 0)
            {
                return;
            }

            int from = _from, to = _to;
            _from = -1;
            _transforms.Clear();
            ulong signature = 0;
            foreach (int a in _ancestors)
            {
                signature = Sign(signature, a);
            }

            RectF bounds = default;
            bool inner = false, backdrop = false;
            var images = false;
            for (int i = from; i < to; i++)
            {
                DisplayItem item = _list[i];
                if (item.Kind is ItemKind.BeginTag or ItemKind.EndTag)
                {
                    continue;
                }

                if (IsMoved(i))
                {
                    // A scroller inside a group has no space of its own, but it takes input all the same.
                    inner = true;
                    NotePort(i, _space, _shift);
                }

                signature = Sign(signature, i);
                backdrop |= item.Kind is ItemKind.BackdropFilter or ItemKind.PushTransform3D;
                // An inline SVG or a filter names its pictures in more places: any picture that changed counts for it.
                images |= _owner._images.Count > 0 && _list.NamesImage(i) && (item.Kind != ItemKind.Image || _owner._images.Contains(item.Image.Value));
                if (item.MatchIndex < 0)
                {
                    RectF b = _list.ReachOf(i);
                    bounds = b.IsEmpty ? bounds : bounds.IsEmpty ? b : RectF.Union(bounds, b);
                }
            }

            ulong space = Spaces[_space].Transform;
            if (!bounds.IsEmpty)
            {
                bounds = bounds with { X = bounds.X - _shift.X, Y = bounds.Y - _shift.Y };
                // What scrolls inside a group can show anywhere its scroll takes it.
                bounds = inner ? bounds.Inflate(_reach) : bounds;
            }

            ulong id = Mix(Mix(space, _list[from].Id.Value), _ancestors.Count == 0 ? 0 : _list[_ancestors[^1]].Id.Value);
            while (_owner._next.ContainsKey(id))
            {
                id += 1UL << 32;
            }

            DisplayChunk chunk;
            int order = -1;
            bool known = _owner._chunks.TryGetValue(id, out var old);
            if (known && old.Signature == signature && old.Space == space && old.Chunk.Bounds == bounds && !images)
            {
                chunk = old.Chunk;
                order = old.Order;
                // Chunks that changed places paint over one another differently.
                if (order < _lastOrder)
                {
                    Damage.Add(new Damage(space, bounds));
                }

                _lastOrder = Math.Max(_lastOrder, order);
            }
            else
            {
                for (int i = 0; i < _ancestors.Count; i++)
                {
                    if (IsMoved(_ancestors[i]))
                    {
                        _transforms.Add(_list[_ancestors[i]].Id.Value);
                    }
                }

                for (int i = from; i < to && inner; i++)
                {
                    if (IsMoved(i))
                    {
                        _transforms.Add(_list[i].Id.Value);
                    }
                }

                PaintColor? solid = null;
                if (_ancestors.Count == 0 && to - from == 1 && _list[from].Kind == ItemKind.FillRect && _list[from].Paint is { Kind: PaintKind.Solid } paint && paint.Color.A >= 1)
                {
                    solid = paint.Color;
                }

                chunk = new DisplayChunk(
                    id, ++_owner._version, bounds, DisplayList.Slice(_list, System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_ancestors), from, to),
                    [.. _transforms], backdrop, solid);
                Damage.Add(new Damage(space, bounds));
                if (known)
                {
                    Damage.Add(new Damage(old.Space, old.Chunk.Bounds));
                }
            }

            _owner._next[id] = (signature, chunk, _order++, space);
            _layer.Add(chunk);
        }

        private void EndLayer()
        {
            if (_layer.Count == 0)
            {
                return;
            }

            int at = Layers.Count;
            Layer? old = at < _owner._layers.Count ? _owner._layers[at] : null;
            bool same = old is not null && old.Space == _space && old.Chunks.AsSpan().SequenceEqual(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_layer));
            Layers.Add(same ? old! : new Layer(_space, [.. _layer]));
            _layer.Clear();
        }

        public void Finish()
        {
            Flush();
            EndLayer();
        }

        // What an item draws, not where scrolling has it: a scroll transform counts by its id alone.
        private ulong Sign(ulong h, int i)
        {
            DisplayItem item = _list[i];
            h = Mix(h, (ulong)item.Kind);
            h = Mix(h, item.Id.Value);
            return IsMoved(i) ? h : Mix(h, item.ContentHash);
        }

        private static ulong Mix(ulong h, ulong v)
        {
            h = (h ^ v) * 0x9E3779B97F4A7C15UL;
            return h ^ (h >> 29);
        }
    }
}

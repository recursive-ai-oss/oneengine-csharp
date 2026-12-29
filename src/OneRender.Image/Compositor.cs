using System.Linq;
using System.Numerics;
using OneRender.Painting;
using RecursiveAI.OneEngine.Layout;

namespace OneRender.Image;

/// <summary>
/// Draws a page's <see cref="FrameCommit"/>s and scrolls them on its own, without the page's thread: scroll containers, fixed and
/// sticky boxes and scroll bar thumbs move from the last commit. A scroll moves the pixels already drawn and draws only what came
/// into view and what does not move with it. A page paints only about a page beyond what is in view: scrolled further than that before
/// the page's next commit, the rest is blank until it comes. With a <c>present</c> callback it draws on a thread of its own; without one, call
/// <see cref="Draw"/>. <see cref="Submit"/>, <see cref="ScrollBy"/> and <see cref="TryGetScroll"/> may be called from any thread.
/// </summary>
public sealed class Compositor : ICompositor, IDisposable
{
    private const int MaxPendingDamage = 4096;
    private const int MaxRects = 16;

    private readonly RasterOptions _options;
    private readonly Action<RgbaImage, IReadOnlyList<RectI>>? _present;
    private readonly Thread? _thread;
    private readonly AutoResetEvent _wake = new(false);
    private volatile bool _stop;

    // Shared with the callers, under _gate.
    private readonly Lock _gate = new();
    private readonly Dictionary<long, (Vector2 Offset, uint Version)> _scroll = [];
    private List<Damage> _damage = [];
    private FrameCommit? _commit;
    private bool _changed;
    private bool _all;

    // The drawing side's alone, under _drawGate: the picture and what it was drawn from.
    private readonly Lock _drawGate = new();
    private RgbaImage? _surface;
    private Drawn? _drawn;

    /// <summary>A compositor.</summary>
    /// <param name="options">Device-pixel ratio, background and image resolver; the resolver must allow calls from another thread.</param>
    /// <param name="present">
    /// Called on the compositor's thread after each frame with the picture, which it may read only during the call, and the parts that
    /// changed. Null for a compositor that draws when <see cref="Draw"/> is called.
    /// </param>
    public Compositor(RasterOptions? options = null, Action<RgbaImage, IReadOnlyList<RectI>>? present = null)
    {
        _options = options ?? new RasterOptions();
        _present = present;
        if (present is not null)
        {
            _thread = new Thread(Loop) { IsBackground = true, Name = "compositor" };
            _thread.Start();
        }
    }

    /// <summary>The picture of the last <see cref="Draw"/>, or null before the first.</summary>
    public RgbaImage? Surface => _surface;

    /// <inheritdoc />
    public void Submit(FrameCommit commit)
    {
        ArgumentNullException.ThrowIfNull(commit);
        lock (_gate)
        {
            var seen = new HashSet<long>();
            foreach (ScrollFrame f in commit.Scrollers)
            {
                seen.Add(f.Key);
                Vector2 offset = _scroll.TryGetValue(f.Key, out var mine) && mine.Version == f.Version
                    ? Vector2.Clamp(mine.Offset, f.Min, f.Max)
                    : f.Offset;
                _scroll[f.Key] = (offset, f.Version);
            }

            foreach (long key in _scroll.Keys.Where(k => !seen.Contains(k)).ToArray())
            {
                _scroll.Remove(key);
            }

            _commit = commit;
            _damage.AddRange(commit.Damage);
            if (_damage.Count > MaxPendingDamage)
            {
                _damage.Clear();
                _all = true;
            }

            _changed = true;
        }

        _wake.Set();
    }

    /// <inheritdoc />
    public bool TryGetScroll(long scroller, out Vector2 offset)
    {
        lock (_gate)
        {
            bool found = _scroll.TryGetValue(scroller, out var s);
            offset = s.Offset;
            return found;
        }
    }

    /// <summary>
    /// Scrolls what is under a point, as a wheel does: the innermost scroller there that can move that way, else the viewport. A
    /// scroll does not go on past a scroller whose <c>overscroll-behavior</c> keeps it.
    /// </summary>
    /// <param name="at">The point, in CSS pixels of the viewport.</param>
    /// <param name="delta">How far to scroll, in CSS pixels.</param>
    /// <returns>
    /// False when nothing moved and the scroll is the page's to handle: there is no commit, nothing there can scroll that way, the
    /// scroller it would move snaps (<see cref="ScrollFrame.Snaps"/>), or the commit says that a scroll has to go through the page
    /// (<see cref="ScrollMotion.NeedsPage"/>). Listeners that may cancel the scroll are not known here: the caller asks only where
    /// there are none.
    /// </returns>
    public bool ScrollBy(Vector2 at, Vector2 delta)
    {
        lock (_gate)
        {
            if (_commit is not { } commit || commit.Motion.NeedsPage)
            {
                return false;
            }

            Vector2[] shifts = Shifts(commit, Translations(commit));
            bool moved = false;

            // What is under the point, innermost first: one is deeper than the scrollers around it, and the viewport takes what is left.
            var frames = commit.Scrollers.ToDictionary(f => f.Key);
            var under = new List<(int Depth, ScrollFrame Frame)>();
            foreach (ScrollFrame f in commit.Scrollers)
            {
                int depth = 0;
                bool inside = true;
                for (ScrollFrame g = f; g.Key != 0 && inside && depth <= frames.Count; depth++)
                {
                    Vector2 p = at - shifts[g.Space];
                    inside = p.X >= g.Port.X && p.Y >= g.Port.Y && p.X < g.Port.X + g.Port.Width && p.Y < g.Port.Y + g.Port.Height;
                    if (!frames.TryGetValue(g.Parent, out g))
                    {
                        depth++;
                        break;
                    }
                }

                if (inside)
                {
                    under.Add((f.Key == 0 ? -1 : depth, f));
                }
            }

            foreach ((int _, ScrollFrame f) in under.OrderByDescending(u => u.Depth))
            {
                Vector2 now = _scroll[f.Key].Offset;
                Vector2 next = Vector2.Clamp(now + new Vector2(f.TakesX ? delta.X : 0, f.TakesY ? delta.Y : 0), f.Min, f.Max);
                if (next != now)
                {
                    if (f.Snaps)
                    {
                        return false;
                    }

                    _scroll[f.Key] = (next, f.Version);
                    _changed = moved = true;
                    break;
                }

                // One with nothing to scroll that way keeps nothing from going on.
                delta = new Vector2(f.ContainsX && f.TakesX && f.Max.X > f.Min.X ? 0 : delta.X, f.ContainsY && f.TakesY && f.Max.Y > f.Min.Y ? 0 : delta.Y);
                if (delta == Vector2.Zero)
                {
                    return false;
                }
            }

            if (!moved)
            {
                return false;
            }
        }

        _wake.Set();
        return true;
    }

    /// <summary>
    /// Puts a scroller at an offset, as dragging its scroll bar does; the offset is kept within its range. A scroll that snaps, or
    /// that has to go through the page, is not made.
    /// </summary>
    /// <param name="scroller">The <see cref="ScrollFrame.Key"/>.</param>
    /// <param name="offset">The offset wanted, in CSS pixels.</param>
    /// <returns>True when the scroller moved.</returns>
    public bool ScrollTo(long scroller, Vector2 offset)
    {
        lock (_gate)
        {
            if (_commit is not { } commit || commit.Motion.NeedsPage)
            {
                return false;
            }

            foreach (ScrollFrame f in commit.Scrollers)
            {
                if (f.Key != scroller)
                {
                    continue;
                }

                Vector2 next = Vector2.Clamp(offset, f.Min, f.Max);
                if (f.Snaps || next == _scroll[f.Key].Offset)
                {
                    return false;
                }

                _scroll[f.Key] = (next, f.Version);
                _changed = true;
                _wake.Set();
                return true;
            }

            return false;
        }
    }

    /// <summary>Brings the picture up to date with the last commit and scroll positions.</summary>
    /// <returns>The parts of <see cref="Surface"/> that changed, in device pixels; empty when nothing did.</returns>
    /// <exception cref="RasterizationException">The drawing failed.</exception>
    public IReadOnlyList<RectI> Draw()
    {
        lock (_drawGate)
        {
            FrameCommit commit;
            Vector2[] offsets;
            Vector2[] translations;
            List<Damage> damage;
            bool all;
            lock (_gate)
            {
                if (!_changed || _commit is null)
                {
                    return [];
                }

                commit = _commit;
                offsets = [.. commit.Scrollers.Select(f => _scroll[f.Key].Offset)];
                translations = Translations(commit);
                (damage, _damage) = (_damage, []);
                (all, _all, _changed) = (_all, false, false);
            }

            try
            {
                return Paint(commit, offsets, translations, damage, all);
            }
            catch
            {
                // The picture is half drawn: the next one starts over.
                _drawn = null;
                throw;
            }
        }
    }

    /// <summary>Stops the compositor's thread.</summary>
    public void Dispose()
    {
        if (_stop)
        {
            return;
        }

        _stop = true;
        _wake.Set();
        if (_thread is not null && _thread != Thread.CurrentThread)
        {
            _thread.Join();
            _wake.Dispose();
        }
    }

    private void Loop()
    {
        while (!_stop)
        {
            _wake.WaitOne();
            if (_stop)
            {
                return;
            }

            try
            {
                IReadOnlyList<RectI> changed = Draw();
                if (changed.Count > 0)
                {
                    _present!(_surface!, changed);
                }
            }
            catch (RasterizationException e)
            {
                _options.Diagnostics?.Add(DiagnosticKind.LimitExceeded, "a frame could not be drawn: " + e.Message);
            }
        }
    }

    // Called under _gate.
    private Vector2[] Translations(FrameCommit commit)
    {
        Vector2[] offsets = [.. commit.Scrollers.Select(f => _scroll[f.Key].Offset)];
        var translations = new Vector2[commit.Motion.Transforms.Length];
        commit.Motion.Resolve(commit.Scrollers.AsSpan(), offsets, translations);
        return translations;
    }

    // How far each space stands from its coordinates, in root space.
    private static Vector2[] Shifts(FrameCommit commit, Vector2[] translations)
    {
        var of = new Dictionary<ulong, Vector2>(translations.Length);
        ReadOnlySpan<ulong> ids = commit.Motion.Transforms;
        for (int i = 0; i < ids.Length; i++)
        {
            of[ids[i]] = translations[i];
        }

        var shifts = new Vector2[commit.Spaces.Length];
        for (int i = 1; i < shifts.Length; i++)
        {
            SpaceNode space = commit.Spaces[i];
            shifts[i] = shifts[space.Parent] + Vector2.TransformNormal(of.GetValueOrDefault(space.Transform), space.Above);
        }

        return shifts;
    }

    private List<RectI> Paint(FrameCommit commit, Vector2[] offsets, Vector2[] translations, List<Damage> damage, bool all)
    {
        float ratio = _options.DevicePixelRatio;
        int width = Math.Max(1, (int)MathF.Round(commit.Viewport.X * ratio)), height = Math.Max(1, (int)MathF.Round(commit.Viewport.Y * ratio));
        var now = new Drawn(commit, offsets, translations, Shifts(commit, translations));
        Drawn? before = _drawn;
        if (_surface is null || _surface.Width != width || _surface.Height != height)
        {
            _surface = new RgbaImage(width, height, new byte[checked(width * height * 4)]);
            before = null;
        }

        bool backdrop = commit.Layers.Any(l => l.Chunks.Any(c => c.ReadsBackdrop));
        var full = new RectI(0, 0, width, height);
        var rects = new List<RectI>();
        RectI moved = default;
        if (all || before is null || backdrop)
        {
            rects.Add(full);
        }
        else
        {
            (moved, Vector2 by) = Move(before, now, full);
            Collect(before, now, damage, moved, by, full, rects);
            Simplify(rects, full);
        }

        foreach (RectI rect in rects)
        {
            DisplayListRasterizer.RenderChunks(_surface, rect, now.Visible(rect, ratio), _options, backdrop);
        }

        _drawn = now;
        if (!moved.IsEmpty)
        {
            rects.Add(moved);
        }

        return rects;
    }

    // When one scroller moved by whole device pixels, its pixels are moved in place; what that leaves wrong is found by Collect.
    private (RectI Region, Vector2 By) Move(Drawn before, Drawn now, RectI full)
    {
        float ratio = _options.DevicePixelRatio;
        ScrollFrame? one = null;
        Vector2 delta = default;
        for (int i = 0; i < now.Commit.Scrollers.Length; i++)
        {
            ScrollFrame f = now.Commit.Scrollers[i];
            if (before.OffsetOf(f.Key) is not { } was || was == now.Offsets[i])
            {
                continue;
            }

            if (one is not null)
            {
                return default;
            }

            one = f;
            delta = (was - now.Offsets[i]) * ratio;
        }

        if (one is not { } s || delta != new Vector2(MathF.Round(delta.X), MathF.Round(delta.Y)))
        {
            return default;
        }

        // Whole pixels inside the port.
        Vector2 shift = now.Shifts[s.Space];
        int x0 = Math.Max(0, (int)MathF.Ceiling((s.Port.X + shift.X) * ratio)), y0 = Math.Max(0, (int)MathF.Ceiling((s.Port.Y + shift.Y) * ratio));
        int x1 = Math.Min(full.Width, (int)MathF.Floor((s.Port.X + s.Port.Width + shift.X) * ratio)), y1 = Math.Min(full.Height, (int)MathF.Floor((s.Port.Y + s.Port.Height + shift.Y) * ratio));
        int dx = (int)delta.X, dy = (int)delta.Y;
        if (x1 - x0 <= Math.Abs(dx) || y1 - y0 <= Math.Abs(dy))
        {
            return default;
        }

        DisplayListRasterizer.MovePixels(
            _surface!, new RectI(x0 + Math.Max(0, dx), y0 + Math.Max(0, dy), x1 - x0 - Math.Abs(dx), y1 - y0 - Math.Abs(dy)), dx, dy);
        return (new RectI(x0, y0, x1 - x0, y1 - y0), delta);
    }

    private void Collect(Drawn before, Drawn now, List<Damage> damage, RectI moved, Vector2 by, RectI full, List<RectI> rects)
    {
        float ratio = _options.DevicePixelRatio;

        // A rectangle of a space, where it was, where the move took that, and where it is.
        void Both(RectF r, Vector2 was, Vector2 shift)
        {
            Add(rects, Device(r, shift, ratio), full);
            RectI old = Device(r, was, ratio);
            Add(rects, old, full);
            if (!moved.IsEmpty)
            {
                Add(rects, Intersect(old with { X = old.X + (int)by.X, Y = old.Y + (int)by.Y }, moved), full);
            }
        }

        if (!moved.IsEmpty)
        {
            // What came into view along the edges.
            int dx = (int)by.X, dy = (int)by.Y;
            Add(rects, new RectI(moved.X, dy > 0 ? moved.Y : moved.Bottom + dy, moved.Width, Math.Abs(dy)), full);
            Add(rects, new RectI(dx > 0 ? moved.X : moved.Right + dx, moved.Y, Math.Abs(dx), moved.Height), full);
        }

        foreach (Damage d in damage)
        {
            Both(d.Rect, before.ShiftOf(d.Space), now.ShiftOf(d.Space));
        }

        foreach (Layer layer in now.Commit.Layers)
        {
            SpaceNode space = now.Commit.Spaces[layer.Space];
            Vector2 shift = now.Shifts[layer.Space], was = before.ShiftOf(space.Transform);
            Vector2 went = (shift - was) * ratio;
            foreach (DisplayChunk chunk in layer.Chunks)
            {
                // A transform inside the chunk, or around it, that moved by itself.
                bool inner = false;
                foreach (ulong id in chunk.Transforms)
                {
                    inner |= now.TranslationOf(id) != before.TranslationOf(id) && !now.Surrounds(layer.Space, id);
                }

                RectI at = Device(chunk.Bounds, shift, ratio);
                bool inMoved = !moved.IsEmpty && !Intersect(at, moved).IsEmpty;
                bool withMove = inMoved && went == by;
                bool still = went == default && !inMoved;
                if (!inner && (withMove || still))
                {
                    continue;
                }

                // One plain color under the whole moved region looks the same moved.
                if (!inner && went == default && chunk.Solid is not null && Contains(at, moved))
                {
                    continue;
                }

                Both(chunk.Bounds, was, shift);
            }
        }
    }

    private static RectI Device(in RectF r, Vector2 shift, float ratio)
    {
        if (r.IsEmpty)
        {
            return default;
        }

        int x0 = (int)Math.Clamp(MathF.Floor((r.X + shift.X) * ratio) - 1, -1e8f, 1e8f), y0 = (int)Math.Clamp(MathF.Floor((r.Y + shift.Y) * ratio) - 1, -1e8f, 1e8f);
        int x1 = (int)Math.Clamp(MathF.Ceiling((r.X + r.Width + shift.X) * ratio) + 1, -1e8f, 1e8f), y1 = (int)Math.Clamp(MathF.Ceiling((r.Y + r.Height + shift.Y) * ratio) + 1, -1e8f, 1e8f);
        return new RectI(x0, y0, x1 - x0, y1 - y0);
    }

    private static RectI Intersect(in RectI a, in RectI b)
    {
        int x = Math.Max(a.X, b.X), y = Math.Max(a.Y, b.Y), r = Math.Min(a.Right, b.Right), t = Math.Min(a.Bottom, b.Bottom);
        return r > x && t > y ? new RectI(x, y, r - x, t - y) : default;
    }

    private static bool Contains(in RectI outer, in RectI inner) =>
        inner.X >= outer.X && inner.Y >= outer.Y && inner.Right <= outer.Right && inner.Bottom <= outer.Bottom;

    private static void Add(List<RectI> rects, RectI rect, RectI full)
    {
        rect = Intersect(rect, full);
        if (!rect.IsEmpty)
        {
            rects.Add(rect);
        }
    }

    // Rectangles that meet become one where that draws little more (a header and a scroll bar track would make the whole surface);
    // too many become the box around them all.
    private static void Simplify(List<RectI> rects, RectI full)
    {
        static RectI Around(in RectI a, in RectI b)
        {
            int x = Math.Min(a.X, b.X), y = Math.Min(a.Y, b.Y);
            return new RectI(x, y, Math.Max(a.Right, b.Right) - x, Math.Max(a.Bottom, b.Bottom) - y);
        }

        static long Area(in RectI a) => (long)a.Width * a.Height;

        var kept = new List<RectI>();
        foreach (RectI next in rects)
        {
            RectI r = next;
            for (int i = 0; i < kept.Count; i++)
            {
                RectI both = Around(kept[i], r);
                if (!Intersect(kept[i], r).IsEmpty && (long)both.Width * both.Height * 4 <= (Area(kept[i]) + Area(r)) * 5)
                {
                    r = both;
                    kept.RemoveAt(i);
                    i = -1;
                }
            }

            kept.Add(r);
            if (kept.Count > MaxRects)
            {
                RectI all = kept.Aggregate((a, b) => Around(a, b));
                kept.Clear();
                kept.Add(all);
            }
        }

        rects.Clear();
        rects.AddRange(kept);
    }

    // What a picture was drawn from.
    private sealed class Drawn
    {
        private readonly Dictionary<ulong, Vector2> _translations = [];
        private readonly Dictionary<ulong, Vector2> _shifts = [];

        public Drawn(FrameCommit commit, Vector2[] offsets, Vector2[] translations, Vector2[] shifts)
        {
            (Commit, Offsets, Shifts) = (commit, offsets, shifts);
            ReadOnlySpan<ulong> ids = commit.Motion.Transforms;
            for (int i = 0; i < ids.Length; i++)
            {
                _translations[ids[i]] = translations[i];
            }

            for (int i = 0; i < shifts.Length; i++)
            {
                _shifts[commit.Spaces[i].Transform] = shifts[i];
            }
        }

        public FrameCommit Commit { get; }

        public Vector2[] Offsets { get; }

        public Vector2[] Shifts { get; }

        public Vector2 ShiftOf(ulong space) => _shifts.GetValueOrDefault(space);

        public Vector2 TranslationOf(ulong id) => _translations.GetValueOrDefault(id);

        public Vector2? OffsetOf(long key)
        {
            for (int i = 0; i < Commit.Scrollers.Length; i++)
            {
                if (Commit.Scrollers[i].Key == key)
                {
                    return Offsets[i];
                }
            }

            return null;
        }

        public bool Surrounds(int space, ulong id)
        {
            for (int i = space; i > 0; i = Commit.Spaces[i].Parent)
            {
                if (Commit.Spaces[i].Transform == id)
                {
                    return true;
                }
            }

            return false;
        }

        // The chunks that reach a region, in paint order, each with its transforms where scrolling has them.
        public IEnumerable<(DisplayList List, TransformOverride[] Transforms)> Visible(RectI region, float ratio)
        {
            foreach (Layer layer in Commit.Layers)
            {
                foreach (DisplayChunk chunk in layer.Chunks)
                {
                    if (!Intersect(Device(chunk.Bounds, Shifts[layer.Space], ratio), region).IsEmpty)
                    {
                        yield return (chunk.Content, [.. chunk.Transforms.Select(id => new TransformOverride(new ItemId(id), Matrix3x2.CreateTranslation(TranslationOf(id))))]);
                    }
                }
            }
        }
    }
}

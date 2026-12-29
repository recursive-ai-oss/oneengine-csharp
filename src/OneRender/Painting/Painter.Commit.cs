using System.Numerics;
using OneRender.Layout;
using OneRender.Style;
using OneRender.Tree;
using RecursiveAI.OneEngine.Layout;

namespace OneRender.Painting;

public sealed partial class Painter
{
    // A scroller of the last paint, as a commit needs it.
    internal readonly record struct PaintedScroller(long Key, int Node, int Generation, Box Box, Vector2 Offset, Vector2 Min, Vector2 Max, bool TakesX, bool TakesY, bool ContainsX, bool ContainsY, bool Snaps);

    // What scrolling does to the last painted list: a copy of the entries that only the scroll positions move, and the scrollers they read.
    internal ScrollMotion TakeScrollMotion(List<PaintedScroller> scrollers, Dictionary<ulong, long> contentOf)
    {
        scrollers.Clear();
        contentOf.Clear();
        var moved = new List<int>();
        bool needsPage = _scrollingPerspective || (_trimmed && _patchCount > 0);
        for (int k = 0; k < _patchCount; k++)
        {
            ref PatchEntry e = ref _patch[k];
            if (e.Kind == PatchAnchorShiftKind || e.Shifts)
            {
                needsPage = true;
            }

            if (e.Kind is not (PatchScrollKind or PatchViewportKind or PatchFixedKind or PatchStickyKind or PatchThumbKind))
            {
                continue;
            }

            moved.Add(k);
            if (e.Kind is not (PatchScrollKind or PatchViewportKind) || _scroll is null)
            {
                continue;
            }

            long key = ScrollerKey(e.Kind == PatchViewportKind, e.Node, e.Generation);
            contentOf[e.Id] = key;
            if (scrollers.Exists(s => s.Key == key))
            {
                continue;
            }

            OffsetOf(_patch, k, _scroll, out double x, out double y);
            Box box = e.Kind == PatchViewportKind || e.Box < 0 || _lastTree is null ? default : _lastTree.Boxes.Make(e.Box);
            OverflowKind across = OverflowKind.Auto, down = OverflowKind.Auto;
            if (e.Kind == PatchViewportKind && _lastTree is not null)
            {
                ViewportOverflow.Resolve(_lastTree.Boxes, out across, out down, out _);
            }
            else if (!box.IsNull)
            {
                (across, down) = (box.Values.OverflowX, box.Values.OverflowY);
            }

            // The viewport has nothing around it to keep a scroll from; its snapping is the root's.
            bool containsX = false, containsY = false, snaps = false;
            if (!box.IsNull)
            {
                containsX = box.Values.OverscrollX is OverscrollKind.Contain or OverscrollKind.None;
                containsY = box.Values.OverscrollY is OverscrollKind.Contain or OverscrollKind.None;
                snaps = box.Values.ScrollSnapType != ScrollSnapAxis.None;
            }
            else if (e.Kind == PatchViewportKind && _lastTree is not null)
            {
                snaps = _lastTree.Boxes.Root.Values.ScrollSnapType != ScrollSnapAxis.None;
            }

            scrollers.Add(new PaintedScroller(
                key, e.Node, e.Generation, box, new Vector2((float)x, (float)y),
                new Vector2((float)e.Range.MinX, (float)e.Range.MinY), new Vector2((float)e.Range.MaxX, (float)e.Range.MaxY),
                across != OverflowKind.Hidden, down != OverflowKind.Hidden, containsX, containsY, snaps));
        }

        var state = new ScrollState();
        if (_scroll is not null)
        {
            state.CopyFrom(_scroll);
        }

        return new CopiedScrollMotion(_patch.AsSpan(0, _patchCount).ToArray(), [.. moved], state, _dpr, needsPage);
    }

    internal static long ScrollerKey(bool viewport, int node, int generation) =>
        viewport ? 0 : ((long)(node + 1) << 32) | (uint)generation;

    private sealed class CopiedScrollMotion : ScrollMotion
    {
        private readonly PatchEntry[] _entries;
        private readonly int[] _moved;
        private readonly ulong[] _ids;
        private readonly ScrollState _state;
        private readonly double _ratio;
        private readonly bool _needsPage;
        private readonly Lock _gate = new();

        public CopiedScrollMotion(PatchEntry[] entries, int[] moved, ScrollState state, double ratio, bool needsPage)
        {
            (_entries, _moved, _state, _ratio, _needsPage) = (entries, moved, state, ratio, needsPage);
            _ids = Array.ConvertAll(moved, k => entries[k].Id);
        }

        public override ReadOnlySpan<ulong> Transforms => _ids;

        public override bool NeedsPage => _needsPage;

        public override void Resolve(ReadOnlySpan<ScrollFrame> scrollers, ReadOnlySpan<Vector2> offsets, Span<Vector2> translations)
        {
            // The state and a sticky entry's totals are scratch.
            lock (_gate)
            {
                for (int i = 0; i < scrollers.Length; i++)
                {
                    long key = scrollers[i].Key;
                    if (key == 0)
                    {
                        _state.SetViewportOffset(offsets[i].X, offsets[i].Y);
                    }
                    else
                    {
                        _state.SetOffsetOfNode((int)(key >> 32) - 1, (int)key, offsets[i].X, offsets[i].Y);
                    }
                }

                // In entry order: a sticky box builds on the ones around it, which come first.
                for (int i = 0; i < _moved.Length; i++)
                {
                    ScrollShiftOf(_entries, _moved[i], _state, _ratio, out double x, out double y);
                    translations[i] = new Vector2((float)Math.Clamp(x, -5e8, 5e8), (float)Math.Clamp(y, -5e8, 5e8));
                }
            }
        }
    }
}

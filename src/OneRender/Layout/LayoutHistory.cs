using System.Collections.Generic;

namespace OneRender.Layout;

// What the layouts since a paint changed, taken together. A script that reads geometry between two edits lays the page out more than
// once before the next paint, and each layout tells only what it changed itself. Deltas that keep every fragment at its index add up:
// a fragment that differs from what was painted differs in one of them. One layout among them may also have reshaped a subtree, or
// several may have paired the tree with the one before it; the sum then says so too, in the fragment indices of the latest tree.
// Anything else ends the record, and the paint starts afresh.
internal sealed class LayoutHistory
{
    private int _from = -1, _to = -1, _count;
    private int[] _index = new int[16];
    private byte[] _flags = [];
    private LayoutDelta? _sum;

    // The layout that changed which fragments there are, if one did: a copy, since the engine's delta is written again by the next one.
    private LayoutDelta? _structure;
    private bool _structured;

    // Composing two pairings: the delta the result is written to, and the indices in the painted tree that are gone.
    private LayoutDelta? _composed;
    private int[] _gone = new int[16];

    // The moved runs of the structure kept, each a list of its siblings closed by -1, in the indices of its own tree: they are walked
    // while that tree is at hand, so that the run can be told in a later tree's indices.
    private readonly List<int> _runs = [];
    private int[] _latest = [];

    // The list was painted from the tree at this version.
    internal void Painted(int version)
    {
        Clear();
        _from = _to = version;
    }

    internal void Broken() => _from = -1;

    // A flush took the tree from one version to another.
    internal void Add(int before, int after, LayoutDelta delta, FragmentTree tree)
    {
        if (_from < 0 || after == before)
        {
            return;
        }

        if (before != _to || (after != before + 1 && !delta.SpansPasses))
        {
            Broken();
            return;
        }

        bool structural = delta.ReshapeRoot >= 0 || delta.Mapped;
        if (structural)
        {
            if (!_structured)
            {
                Keep(delta);
                CollectRuns(delta, tree);
            }
            else if (CanCompose(_structure!, delta))
            {
                Compose(delta, tree);
            }
            else
            {
                Broken();
                return;
            }
        }
        else if (!delta.Aligned || delta.ShiftCount != 0)
        {
            Broken();
            return;
        }

        for (int k = 0; k < delta.Count; k++)
        {
            Note(delta.IndexAt(k), delta.FlagsAt(k));
        }

        _to = after;
    }

    // The sum of the layouts that took a list painted at <paramref name="painted"/> to <paramref name="version"/>, or null when the record does
    // not cover them.
    internal LayoutDelta? Since(int painted, int version)
    {
        if (_from != painted || _to != version)
        {
            return null;
        }

        _sum ??= new LayoutDelta();
        _sum.Reset(!_structured);
        if (_structured)
        {
            CopyStructure(_structure!, _sum);
        }

        for (int k = 0; k < _count; k++)
        {
            _sum.Add(_index[k], _flags[_index[k]]);
        }

        return _sum;
    }

    private void Note(int i, byte flags)
    {
        if (i >= _flags.Length)
        {
            Array.Resize(ref _flags, Math.Max(i + 1, _flags.Length * 2));
        }

        if (_flags[i] == 0)
        {
            if (_count == _index.Length)
            {
                Array.Resize(ref _index, _count * 2);
            }

            _index[_count++] = i;
        }

        _flags[i] |= flags;
    }

    // Two pairings follow one another. A reshaping is not a pairing.
    private static bool CanCompose(LayoutDelta first, LayoutDelta second) =>
        first.Mapped && second.Mapped && first.ReshapeRoot < 0 && second.ReshapeRoot < 0 && first.NewCount == second.OldCount;

    private void CollectRuns(LayoutDelta delta, FragmentTree tree)
    {
        _runs.Clear();
        if (!delta.Mapped)
        {
            return;
        }

        for (int r = 0; r < delta.ShiftCount; r++)
        {
            for (int f = delta.ShiftFirstAt(r); f >= 0; f = tree.NextSiblingOf(f))
            {
                _runs.Add(f);
            }

            _runs.Add(-1);
        }
    }

    // The pairing of the painted tree with the latest one: paired through the tree between them, and added or removed otherwise.
    // The runs of both layouts stand, one after the other: a sibling both moved is moved twice, by what each said.
    private void Compose(LayoutDelta second, FragmentTree tree)
    {
        LayoutDelta first = _structure!;
        LayoutDelta to = _composed ??= new LayoutDelta();
        to.Reset(false);
        int n = second.NewCount, m = first.OldCount;
        int[] map = to.BeginMap(n, m);
        for (int i = 0; i < n; i++)
        {
            int between = second.OldIndexOf(i);
            int old = between < 0 ? -1 : first.OldIndexOf(between);
            map[i] = old;
            if (old < 0)
            {
                to.AddMapAdded(i);
            }
        }

        // Removed by the first layout, or paired by it and removed by the second; what came and went in between is neither.
        int gone = 0;
        if (_gone.Length < first.MapRemovedCount + second.MapRemovedCount)
        {
            _gone = new int[Math.Max(first.MapRemovedCount + second.MapRemovedCount, _gone.Length * 2)];
        }

        for (int k = 0; k < first.MapRemovedCount; k++)
        {
            _gone[gone++] = first.MapRemovedAt(k);
        }

        for (int k = 0; k < second.MapRemovedCount; k++)
        {
            if (first.OldIndexOf(second.MapRemovedAt(k)) is >= 0 and int old)
            {
                _gone[gone++] = old;
            }
        }

        Array.Sort(_gone, 0, gone);
        for (int k = 0; k < gone; k++)
        {
            to.AddMapRemoved(_gone[k]);
        }

        ComposeRuns(first, second, to);
        to.EndMap();
        (_structure, _composed) = (to, first);
        CollectRuns(to, tree);
        if (_count != 0)
        {
            Renumber(second);
        }
    }

    // A run of the first layout starts at the first of its siblings the second one kept.
    private void ComposeRuns(LayoutDelta first, LayoutDelta second, LayoutDelta to)
    {
        if (first.ShiftCount != 0)
        {
            if (_latest.Length < second.OldCount)
            {
                _latest = new int[Math.Max(second.OldCount, _latest.Length * 2)];
            }

            Array.Fill(_latest, -1, 0, second.OldCount);
            for (int i = 0; i < second.NewCount; i++)
            {
                if (second.OldIndexOf(i) is >= 0 and int between)
                {
                    _latest[between] = i;
                }
            }

            int k = 0;
            for (int r = 0; r < first.ShiftCount; r++)
            {
                int start = -1;
                for (; _runs[k] >= 0; k++)
                {
                    if (start < 0)
                    {
                        start = _latest[_runs[k]];
                    }
                }

                k++;
                if (start >= 0 && _latest[first.ShiftParentAt(r)] is >= 0 and int parent)
                {
                    to.AddShift(parent, start, first.ShiftDyAt(r));
                }
            }
        }

        for (int r = 0; r < second.ShiftCount; r++)
        {
            to.AddShift(second.ShiftParentAt(r), second.ShiftFirstAt(r), second.ShiftDyAt(r));
        }
    }

    private void Keep(LayoutDelta delta)
    {
        _structure ??= new LayoutDelta();
        _structure.Reset(false);
        CopyStructure(delta, _structure);
        _structured = true;

        // A pairing renumbers the fragments: what earlier layouts recorded moves to the new indices.
        if (delta.Mapped && _count != 0)
        {
            Renumber(delta);
        }

        // What earlier layouts changed in the slots the reshaping gave up or filled again is told by its lists.
        if (delta.ReshapeRoot >= 0 && _count != 0)
        {
            for (int k = 0; k < delta.RemovedCount; k++)
            {
                Forget(delta.RemovedAt(k));
            }

            for (int k = 0; k < delta.AddedCount; k++)
            {
                Forget(delta.AddedAt(k));
            }

            int kept = 0;
            for (int k = 0; k < _count; k++)
            {
                if (_flags[_index[k]] != 0)
                {
                    _index[kept++] = _index[k];
                }
            }

            _count = kept;
        }
    }

    private void Renumber(LayoutDelta delta)
    {
        var earlier = new Dictionary<int, byte>(_count);
        for (int k = 0; k < _count; k++)
        {
            earlier[_index[k]] = _flags[_index[k]];
            _flags[_index[k]] = 0;
        }

        _count = 0;
        for (int i = 0; i < delta.NewCount; i++)
        {
            if (delta.OldIndexOf(i) is >= 0 and int old && earlier.TryGetValue(old, out byte flags))
            {
                Note(i, flags);
            }
        }
    }

    private void Forget(int i)
    {
        if (i < _flags.Length)
        {
            _flags[i] = 0;
        }
    }

    // Everything but the list of changed fragments.
    private static void CopyStructure(LayoutDelta from, LayoutDelta to)
    {
        if (from.ReshapeRoot >= 0)
        {
            to.BeginReshape(from.ReshapeRoot);
            for (int k = 0; k < from.AddedCount; k++)
            {
                to.AddAdded(from.AddedAt(k));
            }

            for (int k = 0; k < from.RemovedCount; k++)
            {
                to.AddRemoved(from.RemovedAt(k));
            }
        }

        for (int k = 0; k < from.ShiftCount; k++)
        {
            to.AddShift(from.ShiftParentAt(k), from.ShiftFirstAt(k), from.ShiftDyAt(k));
        }

        if (from.Mapped)
        {
            int[] map = to.BeginMap(from.NewCount, from.OldCount);
            for (int i = 0; i < from.NewCount; i++)
            {
                map[i] = from.OldIndexOf(i);
            }

            for (int k = 0; k < from.MapAddedCount; k++)
            {
                to.AddMapAdded(from.MapAddedAt(k));
            }

            for (int k = 0; k < from.MapRemovedCount; k++)
            {
                to.AddMapRemoved(from.MapRemovedAt(k));
            }

            to.EndMap();
        }
    }

    private void Clear()
    {
        for (int k = 0; k < _count; k++)
        {
            _flags[_index[k]] = 0;
        }

        _count = 0;
        _structured = false;
    }
}

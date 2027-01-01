namespace OneRender.Layout;

// The pairing of a layout with the one before it when fragments were added, removed or stand at other indices (a row inserted in a long list: every fragment
// after it is one slot further on). Everything here describes the two trees and nothing about how layout got to the new one, so any layout that writes
// a tree and a copy map (`_srcOf`) gets it. A consumer that holds per-fragment records for the old tree can move them to the new indices with it.
internal sealed partial class LayoutDelta
{
    private int[] _newToOld = new int[64];
    private int[] _mapAdded = new int[16];
    private int[] _mapRemoved = new int[16];
    private int[] _mapStamp = new int[64];
    private int _stamp;

    /// <summary>True when <see cref="OldIndexOf"/>, the added and removed lists, the changed list and the shift runs describe the change by pairing the two trees; <see cref="Aligned"/> is then false.</summary>
    internal bool Mapped { get; private set; }

    /// <summary>How many fragments the earlier tree had (when <see cref="Mapped"/>).</summary>
    internal int OldCount { get; private set; }

    /// <summary>How many fragments the new tree has (when <see cref="Mapped"/>).</summary>
    internal int NewCount { get; private set; }

    /// <summary>The index in the earlier tree of the fragment <paramref name="newIndex"/> stands for, or -1 for a fragment that is new.</summary>
    internal int OldIndexOf(int newIndex) => _newToOld[newIndex];

    /// <summary>How many new fragments have no counterpart.</summary>
    internal int MapAddedCount { get; private set; }

    internal int MapAddedAt(int i) => _mapAdded[i];

    /// <summary>How many fragments of the earlier tree have no counterpart (indices in the earlier tree).</summary>
    internal int MapRemovedCount { get; private set; }

    internal int MapRemovedAt(int i) => _mapRemoved[i];

    internal int[] BeginMap(int newCount, int oldCount)
    {
        if (_newToOld.Length < newCount)
        {
            _newToOld = new int[Math.Max(newCount, _newToOld.Length * 2)];
        }

        if (_mapStamp.Length < newCount)
        {
            _mapStamp = new int[_newToOld.Length];
            _stamp = 0;
        }

        if (++_stamp == int.MaxValue)
        {
            Array.Clear(_mapStamp);
            _stamp = 1;
        }

        NewCount = newCount;
        OldCount = oldCount;
        MapAddedCount = 0;
        MapRemovedCount = 0;
        return _newToOld;
    }

    internal void EndMap() => Mapped = true;

    /// <summary>The line of the check that made the last pairing give up (a diagnostic for tests).</summary>
    internal int MapWhy { get; private set; }

    internal bool MapFail([System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
    {
        MapWhy = line;
        return false;
    }

    internal void MarkInRun(int newIndex) => _mapStamp[newIndex] = _stamp;

    internal bool IsInRun(int newIndex) => _mapStamp[newIndex] == _stamp;

    internal void AddMapAdded(int f)
    {
        if (MapAddedCount == _mapAdded.Length)
        {
            Array.Resize(ref _mapAdded, MapAddedCount * 2);
        }

        _mapAdded[MapAddedCount++] = f;
    }

    internal void AddMapRemoved(int f)
    {
        if (MapRemovedCount == _mapRemoved.Length)
        {
            Array.Resize(ref _mapRemoved, MapRemovedCount * 2);
        }

        _mapRemoved[MapRemovedCount++] = f;
    }
}

public sealed partial class FragmentTree
{
    /// <summary>Whether layouts that cannot align with the one before them pair the two trees (costs a pass over both); a consumer of the pairing turns it on.</summary>
    internal static bool MapEnabled = true;

    private int[] _pairStack = new int[64];
    private int[] _pairSeen = new int[64];
    private int _pairSeenStamp;

    /// <summary>
    /// Pairs this tree (just laid out) with <paramref name="old"/> (the published one) when their fragments are not at the same indices, and fills <paramref name="delta"/>:
    /// the old index of every fragment, the fragments that are new and the old ones that are gone, the paired fragments whose values differ, and runs of later siblings
    /// that only moved along the block axis with everything below them unchanged. Returns false (the delta is left unaligned and not mapped) when the trees do not
    /// pair up: a box in another place or in another number of fragments, siblings in another order, table borders or gap rules. Slots of <paramref name="old"/> that
    /// wait for reuse stand for nothing. Grid track sizes are not compared: a consumer of the pairing reads none.
    /// </summary>
    internal bool TryMapAgainst(FragmentTree old, LayoutDelta delta)
    {
        if (!MapEnabled)
        {
            return false;
        }

        int n = _count, m = old._count;
        if (n == 0 || m == 0 || !ReferenceEquals(Boxes, old.Boxes) || _grTotal != 0 || old._grTotal != 0
            || _freeCount != 0 || _f[0].Kind != old._f[0].Kind || _f[0].Parent >= 0 || old._f[0].Parent >= 0)
        {
            return delta.MapFail();
        }

        delta.Reset(false);
        int[] map = delta.BeginMap(n, m);
        for (int i = 0; i < n; i++)
        {
            int s = _src[i];
            map[i] = s >= 0 && s < m ? s : -1;
        }

        map[0] = 0;
        int sp = 0;
        PushMap(ref sp, 0);
        int pairedWritten = 1;
        while (sp > 0)
        {
            int p = _pairStack[--sp];
            int o = map[p];
            int oc = old._f[o].First;
            for (int c = _f[p].First; c >= 0; c = _f[c].Next)
            {
                int mo = map[c];
                if (mo >= 0)
                {
                    // Copied from the earlier tree: its place there is where it was copied from.
                    if (old._f[mo].Kind != _f[c].Kind || (old._f[mo].Parent != o && !ContentFlows(p)))
                    {
                        return delta.MapFail();
                    }

                    if (old._f[mo].Parent != o)
                    {
                        // Gone from where it was and new here.
                        Unpair(c, map);
                        continue;
                    }

                    oc = old._f[mo].Next;
                    // Not all below a copy need be one: what is positioned against a box in it is laid out again.
                    if (_f[c].First >= 0)
                    {
                        PushMap(ref sp, c);
                    }

                    continue;
                }

                FragmentKind kind = (FragmentKind)_f[c].Kind;
                int ob = -1;
                int box = _f[c].Box;
                if (kind == FragmentKind.Box && box >= 0)
                {
                    int cand = box < old._boxFirst.Length ? old._boxFirst[box] : -1;
                    if (cand >= 0)
                    {
                        // The same box in the earlier tree. A box in one fragment there and here has to stand under the paired parent; a split box (an inline
                        // box over several lines) is paired only when it is in as many fragments as before, each with the next of its own under the paired
                        // parent, so that a fragment keeps its number among the box's fragments. Neither may lie behind where we are.
                        bool single = old._nextOfBox[cand] < 0 && _nextOfBox[c] < 0;
                        if (single ? old._f[cand].Parent != o || old._f[cand].Kind != _f[c].Kind : FragmentsOfBox(box) != old.FragmentsOfBox(box))
                        {
                            if (!ContentFlows(p))
                            {
                                return delta.MapFail();
                            }

                            Unpair(c, map);
                            continue;
                        }

                        int hops = 0;
                        int q = oc;
                        while (q >= 0 && (single ? q != cand : old._f[q].Box != box || old._f[q].Kind != _f[c].Kind) && hops++ < 64)
                        {
                            q = old._f[q].Next;
                        }

                        if (q < 0 || (single ? q != cand : old._f[q].Box != box || old._f[q].Kind != _f[c].Kind))
                        {
                            if (!ContentFlows(p))
                            {
                                return delta.MapFail();
                            }

                            Unpair(c, map);
                            continue;
                        }

                        ob = q;
                    }
                    else if (oc >= 0 && old._f[oc].Kind == _f[c].Kind && (old._f[oc].Box >= _boxFirst.Length || _boxFirst[old._f[oc].Box] < 0) && _nextOfBox[c] < 0
                        && old._nextOfBox[oc] < 0)
                    {
                        // A box with no counterpart standing where a box that has no counterpart stood: the node was replaced.
                        ob = oc;
                    }
                }
                else if (oc >= 0 && old._f[oc].Kind == _f[c].Kind && kind is FragmentKind.Line or FragmentKind.Text or FragmentKind.Column && map[c] < 0 && old._f[oc].Box == box)
                {
                    ob = oc;
                }

                if (ob < 0)
                {
                    Unpair(c, map);
                    continue;
                }

                map[c] = ob;
                oc = old._f[ob].Next;
                pairedWritten++;
                if (_f[c].First >= 0)
                {
                    PushMap(ref sp, c);
                }
            }
        }

        // Every old fragment is paired at most once, with a fragment of the same kind under the paired parent.
        if (_pairSeen.Length < m)
        {
            _pairSeen = new int[Math.Max(m, _pairSeen.Length * 2)];
            _pairSeenStamp = 0;
        }

        if (++_pairSeenStamp == int.MaxValue)
        {
            Array.Clear(_pairSeen);
            _pairSeenStamp = 1;
        }

        for (int i = 0; i < n; i++)
        {
            int o = map[i];
            if (o < 0)
            {
                delta.AddMapAdded(i);
                continue;
            }

            if (_pairSeen[o] == _pairSeenStamp || old._f[o].Kind != _f[i].Kind || (i != 0 && map[_f[i].Parent] != old._f[o].Parent))
            {
                return delta.MapFail();
            }

            _pairSeen[o] = _pairSeenStamp;
        }

        if (!SameMappedTableBorders(old, map, n))
        {
            return delta.MapFail();
        }

        for (int o = 0; o < m; o++)
        {
            if (_pairSeen[o] != _pairSeenStamp && !old.IsDead(o))
            {
                delta.AddMapRemoved(o);
            }
        }

        // Runs of later siblings that moved by one distance with their subtrees unchanged, and the paired fragments laid out again that differ.
        for (int p = 0; p < n; p++)
        {
            if (_src[p] >= 0 || map[p] < 0 || _f[p].First < 0)
            {
                continue;
            }

            FindMovedRun(old, delta, map, p);
        }

        for (int i = 0; i < n; i++)
        {
            int o = map[i];
            if (o < 0 || _src[i] >= 0 || delta.IsInRun(i))
            {
                continue;
            }

            byte flags = 0;
            if (_f[i].Box != old._f[o].Box)
            {
                flags = LayoutDelta.Changed | LayoutDelta.BoxChanged;
                if (_f[i].X != old._f[o].X || _f[i].Y != old._f[o].Y || BitsDiffer(_f[i].Baseline, old._f[o].Baseline))
                {
                    flags |= LayoutDelta.Moved;
                }
            }
            else if (_f[i].X != old._f[o].X || _f[i].Y != old._f[o].Y || BitsDiffer(_f[i].Baseline, old._f[o].Baseline))
            {
                flags = LayoutDelta.Changed | LayoutDelta.Moved;
            }
            else if (!SameValues(old, i, o, out bool overflowOnly))
            {
                flags = overflowOnly ? LayoutDelta.OverflowOnly : LayoutDelta.Changed;
            }

            if (flags != 0)
            {
                delta.Add(i, flags);
            }
        }

        delta.EndMap();
        return true;
    }

    internal int FragmentsOfBox(int box)
    {
        int count = 0;
        for (int f = box < _boxFirst.Length ? _boxFirst[box] : -1; f >= 0; f = _nextOfBox[f])
        {
            count++;
        }

        return count;
    }

    // Content goes from one line or column to the next as what is before it changes; a box that moves so is gone from one and new in the other.
    private bool ContentFlows(int parent) => (FragmentKind)_f[parent].Kind is FragmentKind.Line or FragmentKind.Column;

    // A new fragment has nothing but new ones under it: what was copied into it counts as new, and the old as gone.
    private void Unpair(int top, int[] map)
    {
        map[top] = -1;
        for (int f = _f[top].First; f >= 0;)
        {
            map[f] = -1;
            if (_f[f].First >= 0)
            {
                f = _f[f].First;
                continue;
            }

            while (f != top && _f[f].Next < 0)
            {
                f = _f[f].Parent;
            }

            f = f == top ? -1 : _f[f].Next;
        }
    }

    private void PushMap(ref int sp, int v)
    {
        if (sp == _pairStack.Length)
        {
            Array.Resize(ref _pairStack, sp * 2);
        }

        _pairStack[sp++] = v;
    }

    // The last children of p that all moved down or up by the same distance with nothing below them changed, from the end of the list backwards.
    private void FindMovedRun(FragmentTree old, LayoutDelta delta, int[] map, int p)
    {
        int first = -1;
        double dy = 0;
        for (int c = _f[p].Last; c >= 0; c = _f[c].Prev)
        {
            int o = map[c];
            if (o < 0 || _src[c] >= 0 || _f[c].Box != old._f[o].Box || _f[c].X != old._f[o].X || BitsDiffer(_f[c].Baseline, old._f[o].Baseline) || _f[c].Y == old._f[o].Y)
            {
                break;
            }

            double d = _f[c].Y - old._f[o].Y;
            if (first >= 0 && d != dy)
            {
                break;
            }

            if (!SameValues(old, c, o, out _) || !SubtreeCopied(old, c, o))
            {
                break;
            }

            dy = d;
            first = c;
        }

        if (first < 0)
        {
            return;
        }

        for (int c = first; c >= 0; c = _f[c].Next)
        {
            delta.MarkInRun(c);
        }

        delta.AddShift(p, first, dy);
    }

    // Everything below c is a copy of everything below o: the same number of fragments, each copied from where it stood.
    private bool SubtreeCopied(FragmentTree old, int c, int o)
    {
        int count = 0;
        int sp = 0;
        for (int k = _f[c].First; k >= 0; k = _f[k].Next)
        {
            PushMap(ref sp, k);
        }

        while (sp > 0)
        {
            int f = _pairStack[--sp];
            if (_src[f] < 0)
            {
                return false;
            }

            count++;
            for (int k = _f[f].First; k >= 0; k = _f[k].Next)
            {
                PushMap(ref sp, k);
            }
        }

        int oldCount = 0;
        sp = 0;
        for (int k = old._f[o].First; k >= 0; k = old._f[k].Next)
        {
            PushMap(ref sp, k);
        }

        while (sp > 0)
        {
            int f = _pairStack[--sp];
            oldCount++;
            for (int k = old._f[f].First; k >= 0; k = old._f[k].Next)
            {
                PushMap(ref sp, k);
            }
        }

        return count == oldCount;
    }
}

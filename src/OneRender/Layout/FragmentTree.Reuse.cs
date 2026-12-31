namespace OneRender.Layout;

public sealed partial class FragmentTree
{
    private int[] _copyStackDst = new int[64];
    private int[] _runMap = [];
    private int[] _runMapStamp = [];
    private int _runMapCall;

    /// <summary>
    /// Exchanges the contents of two trees of the same box tree. Layout writes into a scratch tree while it reads the previous result
    /// from the published one, then swaps, so the published object stays the same for everyone holding it.
    /// </summary>
    internal void SwapContents(FragmentTree other)
    {
        _version++;
        other._version++;
        (_f, other._f) = (other._f, _f);
        (_nextOfBox, other._nextOfBox) = (other._nextOfBox, _nextOfBox);
        (_src, other._src) = (other._src, _src);
        (_copyShifted, other._copyShifted) = (other._copyShifted, _copyShifted);
        (AnyScrollShift, other.AnyScrollShift) = (other.AnyScrollShift, AnyScrollShift);
        (AnyHidden, other.AnyHidden) = (other.AnyHidden, AnyHidden);
        (_ed, other._ed) = (other._ed, _ed);
        (_edCount, other._edCount) = (other._edCount, _edCount);
        (_ov, other._ov) = (other._ov, _ov);
        (_ovCount, other._ovCount) = (other._ovCount, _ovCount);
        (_boxFirst, other._boxFirst) = (other._boxFirst, _boxFirst);
        (_boxLast, other._boxLast) = (other._boxLast, _boxLast);
        (_runs, other._runs) = (other._runs, _runs);
        (_runCount, other._runCount) = (other._runCount, _runCount);
        (_glyphId, other._glyphId) = (other._glyphId, _glyphId);
        (_glyphX, other._glyphX) = (other._glyphX, _glyphX);
        (_glyphY, other._glyphY) = (other._glyphY, _glyphY);
        (_glyphCluster, other._glyphCluster) = (other._glyphCluster, _glyphCluster);
        (_glyphCount, other._glyphCount) = (other._glyphCount, _glyphCount);
        (_garbageGlyphs, other._garbageGlyphs) = (other._garbageGlyphs, _garbageGlyphs);
        (_garbageRuns, other._garbageRuns) = (other._garbageRuns, _garbageRuns);
        (_count, other._count) = (other._count, _count);
        ReshapeVersion = -1;
        other.ReshapeVersion = -1;
        (SlotsOutOfTreeOrder, other.SlotsOutOfTreeOrder) = (other.SlotsOutOfTreeOrder, SlotsOutOfTreeOrder);
        (_free, other._free) = (other._free, _free);
        (_freeCount, other._freeCount) = (other._freeCount, _freeCount);
        (_tbIndex, other._tbIndex) = (other._tbIndex, _tbIndex);
        (_tbPieces, other._tbPieces) = (other._tbPieces, _tbPieces);
        (_tbPieceCount, other._tbPieceCount) = (other._tbPieceCount, _tbPieceCount);
        (_tb, other._tb) = (other._tb, _tb);
        (_tbCount, other._tbCount) = (other._tbCount, _tbCount);
        (_grFirst, other._grFirst) = (other._grFirst, _grFirst);
        (_grCount, other._grCount) = (other._grCount, _grCount);
        (_gr, other._gr) = (other._gr, _gr);
        (_grTotal, other._grTotal) = (other._grTotal, _grTotal);
        (_gtFirst, other._gtFirst) = (other._gtFirst, _gtFirst);
        (_gtCount, other._gtCount) = (other._gtCount, _gtCount);
        (_gt, other._gt) = (other._gt, _gt);
        (_gtTotal, other._gtTotal) = (other._gtTotal, _gtTotal);
    }

    internal int BoxColumnOf(int fragment) => _f[fragment].Box;

    internal int FirstFragmentOfBox(int box) => box < _boxFirst.Length ? _boxFirst[box] : -1;

    internal int NextFragmentOfBox(int fragment) => _nextOfBox[fragment];

    internal int CountInternal => _count;

    /// <summary>
    /// Appends copies of everything below <paramref name="sourceParent"/> in <paramref name="source"/> as children of
    /// <paramref name="parent"/> in this tree, in the same order and with the same rectangles, so a subtree laid out earlier is
    /// reused without laying it out again. Glyph runs are copied along; a run shared by several fragments stays shared.
    /// </summary>
    /// <remarks>
    /// Layout appends a subtree's fragments one after the other, so a subtree is normally one run of the columns and is copied
    /// column by column with the links moved by a constant. Within the run the slots keep their order, which need not be tree order
    /// (an atomic inline is laid out before the line it moves into): the copy then stands at the same indices as a fresh layout puts
    /// the subtree at, which a patch of the painted list relies on. Only a subtree spread over other slots is copied fragment by fragment.
    /// </remarks>
    internal void CopyDescendants(FragmentTree source, int sourceParent, int parent)
    {
        if (source._f[sourceParent].First < 0)
        {
            return;
        }

        int n = _f[parent].First < 0 ? ContiguousSubtree(source, sourceParent) : -1;
        if (n > 0)
        {
            CopyRange(source, sourceParent, n, parent);
        }
        else
        {
            CopyOneByOne(source, sourceParent, parent);
        }
    }

    // As CopyDescendants, but a box marked in leaveOut with the stamp comes as an empty fragment with nothing below it, as layout makes the placeholder
    // of a positioned box.
    internal void CopyDescendantsLeavingOut(FragmentTree source, int sourceParent, int parent, int[] leaveOut, int stamp)
    {
        if (source._f[sourceParent].First < 0)
        {
            return;
        }

        _leaveOut = leaveOut;
        _leaveOutStamp = stamp;
        try
        {
            CopyOneByOne(source, sourceParent, parent);
        }
        finally
        {
            _leaveOut = null;
        }
    }

    private int[]? _leaveOut;
    private int _leaveOutStamp;

    // As above, from a tree that is not the layout before: what is appended is new, so nothing of it is paired with old fragments.
    internal void CopyDescendantsAnew(FragmentTree source, int sourceParent, int parent)
    {
        int from = _count;
        bool shifted = _copyShifted;
        CopyDescendants(source, sourceParent, parent);
        for (int i = from; i < _count; i++)
        {
            _src[i] = -1;
        }

        _copyShifted = shifted;
    }

    // The number of fragments below sourceParent when they are exactly the indices after it, in any order, otherwise -1.
    private static int ContiguousSubtree(FragmentTree source, int sourceParent)
    {
        int n = 0;
        int max = sourceParent;
        int cur = source._f[sourceParent].First;
        while (true)
        {
            // That many different indices, all after the parent and none further than their number, are exactly the slots after it.
            if (cur <= sourceParent)
            {
                return -1;
            }

            max = Math.Max(max, cur);
            n++;
            int child = source._f[cur].First;
            if (child >= 0)
            {
                cur = child;
                continue;
            }

            int c = cur;
            while (true)
            {
                int next = source._f[c].Next;
                if (next >= 0)
                {
                    cur = next;
                    break;
                }

                c = source._f[c].Parent;
                if (c == sourceParent)
                {
                    return max == sourceParent + n ? n : -1;
                }

                if (c < 0)
                {
                    return -1;
                }
            }
        }
    }

    // What laying out a container's content writes on the container's own fragment: its used track sizes and its gap decorations.
    internal void CopyOwnRecords(FragmentTree source, int s, int d)
    {
        CopyGapRules(source, s, d, 1);
        CopyGridTracks(source, s, d, 1);
    }

    private void CopyRange(FragmentTree source, int sourceParent, int n, int parent)
    {
        int s0 = sourceParent + 1;
        int d0 = _count;
        int need = d0 + n;
        while (_f.Length < need)
        {
            Grow();
        }

        int delta = d0 - s0;
        Array.Copy(source._f, s0, _f, d0, n);
        AnyScrollShift |= source.AnyScrollShift;
        AnyHidden |= source.AnyHidden;
        _count = need;
        _copyShifted |= delta != 0;

        _nextOfBox.AsSpan(d0, n).Fill(-1);
        for (int k = 0; k < n; k++)
        {
            _src[d0 + k] = s0 + k;
        }

        // One pass over the copied slots: each pass of its own would bring a long list's slots through the cache again. It writes only what the copy
        // got wrong, so a subtree that stays at its indices is not written a second time.
        bool drop = _tbCount > 0 || _grTotal > 0 || _gtTotal > 0;
        int i = d0;
        var runs = new RunRange();
        foreach (ref Slot f in _f.AsSpan(d0, n))
        {
            if (delta != 0)
            {
                f.Parent = Moved(f.Parent, delta);
                f.First = Moved(f.First, delta);
                f.Last = Moved(f.Last, delta);
                f.Next = Moved(f.Next, delta);
                f.Prev = Moved(f.Prev, delta);
            }

            if ((f.Ex | f.Ox) != 0)
            {
                CopyEdges(source, i - delta, i);
            }

            if (drop)
            {
                DropTableBorders(i);
                DropGapRules(i);
                DropGridTracks(i);
            }

            if (f.Kind == (byte)FragmentKind.Box)
            {
                LinkBox(f.Box, i);
            }

            runs.Add(f.Run);
            i++;
        }

        // The top-level fragments hang off the new parent.
        int first = source._f[sourceParent].First + delta;
        for (int c = first; c >= 0; c = _f[c].Next)
        {
            _f[c].Parent = parent;
        }

        _f[parent].First = first;
        _f[parent].Last = source._f[sourceParent].Last + delta;

        if (source._tbCount > 0)
        {
            for (int t = 0; t < n; t++)
            {
                CopyTableBorders(source, s0 + t, d0 + t);
            }
        }

        CopyRuns(source, s0, d0, n, in runs);
        CopyGapRules(source, s0, d0, n);
        CopyGridTracks(source, s0, d0, n);
    }

    private void LinkBox(int box, int i)
    {
        if (_boxFirst.Length <= box)
        {
            int old = _boxFirst.Length;
            int size = Math.Max(Math.Max(Boxes.Count, box + 1), old * 2);
            Array.Resize(ref _boxFirst, size);
            Array.Resize(ref _boxLast, size);
            Array.Fill(_boxFirst, -1, old, size - old);
            Array.Fill(_boxLast, -1, old, size - old);
        }

        if (_boxLast[box] >= 0)
        {
            _nextOfBox[_boxLast[box]] = i;
        }
        else
        {
            _boxFirst[box] = i;
        }

        _boxLast[box] = i;
    }

    // Moves the links of copied slots, which still name the source's indices, by delta.
    private void MoveLinks(int d0, int n, int delta)
    {
        foreach (ref Slot f in _f.AsSpan(d0, n))
        {
            f.Parent = Moved(f.Parent, delta);
            f.First = Moved(f.First, delta);
            f.Last = Moved(f.Last, delta);
            f.Next = Moved(f.Next, delta);
            f.Prev = Moved(f.Prev, delta);
        }
    }

    private static int Moved(int index, int delta) => index >= 0 ? index + delta : index;

    // Gives the copied fragments glyph runs of their own. Runs that layout wrote one after the other (the usual case) move as a block.
    // The glyph runs a range of fragments names: first to last, and whether they rise by one from each fragment with a run to the next.
    private struct RunRange
    {
        public int First;
        public int Last;
        public bool Gap;

        public RunRange() => First = Last = -1;

        public void Add(int run)
        {
            if (run < 0)
            {
                return;
            }

            if (First < 0)
            {
                First = Last = run;
            }
            else if (run == Last + 1)
            {
                Last = run;
            }
            else if (run != Last)
            {
                Gap = true;
            }
        }
    }

    private void CopyRuns(FragmentTree source, int s0, int d0, int n)
    {
        var range = new RunRange();
        for (int k = 0; k < n; k++)
        {
            range.Add(source._f[s0 + k].Run);
        }

        CopyRuns(source, s0, d0, n, in range);
    }

    // The fragments at d0 still name the source's runs: copied value by value, with -1 where there is none.
    private void CopyRuns(FragmentTree source, int s0, int d0, int n, in RunRange range)
    {
        int first = range.First, last = range.Last;
        bool block = !range.Gap;
        if (first < 0)
        {
            return;
        }

        if (block)
        {
            // The runs first..last must use back-to-back glyph ranges for their glyphs to move together.
            int glyphStart = source._runs[first].GlyphStart;
            int glyphEnd = glyphStart;
            for (int r = first; r <= last && block; r++)
            {
                block = source._runs[r].GlyphStart == glyphEnd;
                glyphEnd += source._runs[r].GlyphCount;
            }

            if (block)
            {
                int runBase = _runCount;
                int runs = last - first + 1;
                int glyphs = glyphEnd - glyphStart;
                while (_runs.Length < _runCount + runs)
                {
                    Array.Resize(ref _runs, _runs.Length * 2);
                }

                if (_glyphCount + glyphs > _glyphId.Length)
                {
                    int size = (int)Math.Min(Array.MaxLength, Math.Max((long)_glyphId.Length * 2, (long)_glyphCount + glyphs));
                    Array.Resize(ref _glyphId, size);
                    Array.Resize(ref _glyphX, size);
                    Array.Resize(ref _glyphY, size);
                    Array.Resize(ref _glyphCluster, size);
                }

                Array.Copy(source._glyphId, glyphStart, _glyphId, _glyphCount, glyphs);
                Array.Copy(source._glyphX, glyphStart, _glyphX, _glyphCount, glyphs);
                Array.Copy(source._glyphY, glyphStart, _glyphY, _glyphCount, glyphs);
                Array.Copy(source._glyphCluster, glyphStart, _glyphCluster, _glyphCount, glyphs);
                int shift = _glyphCount - glyphStart;
                // Runs whose glyphs stay where they were are the same values, and fragments whose runs keep their indices already name them.
                if (shift == 0)
                {
                    Array.Copy(source._runs, first, _runs, runBase, runs);
                }

                for (int r = 0; shift != 0 && r < runs; r++)
                {
                    GlyphRun g = source._runs[first + r];
                    _runs[_runCount + r] = new GlyphRun(g.Face, g.FontSize, g.GlyphStart + shift, g.GlyphCount, g.TextStart, g.TextLength, g.RightToLeft) { SyntheticBold = g.SyntheticBold, SyntheticSlant = g.SyntheticSlant, Upright = g.Upright, UprightOrigin = g.UprightOrigin, Wait = g.Wait };
                }

                _runCount += runs;
                _glyphCount += glyphs;
                int delta = runBase - first;
                for (int k = 0; delta != 0 && k < n; k++)
                {
                    int r = source._f[s0 + k].Run;
                    _f[d0 + k].Run = r < 0 ? -1 : r + delta;
                }

                return;
            }
        }

        CopyRunsOneByOne(source, s0, d0, n);
    }

    private void CopyRunsOneByOne(FragmentTree source, int s0, int d0, int n)
    {
        _runMapCall++;
        if (_runMap.Length < source._runCount)
        {
            int size = Math.Max(source._runCount, _runMap.Length * 2);
            _runMap = new int[size];
            _runMapStamp = new int[size];
        }

        for (int k = 0; k < n; k++)
        {
            int run = source._f[s0 + k].Run;
            if (run < 0)
            {
                _f[d0 + k].Run = -1;
                continue;
            }

            if (_runMapStamp[run] != _runMapCall)
            {
                GlyphRun r = source._runs[run];
                GlyphRunId id = AddGlyphRun(
                    r.Face, r.FontSize, r.TextStart, r.TextLength, r.RightToLeft,
                    new ReadOnlySpan<int>(source._glyphId, r.GlyphStart, r.GlyphCount),
                    new ReadOnlySpan<double>(source._glyphX, r.GlyphStart, r.GlyphCount),
                    new ReadOnlySpan<double>(source._glyphY, r.GlyphStart, r.GlyphCount),
                    new ReadOnlySpan<int>(source._glyphCluster, r.GlyphStart, r.GlyphCount), r.SyntheticBold, r.SyntheticSlant, r.Upright, r.Wait, r.UprightOrigin);
                _runMap[run] = id.Index;
                _runMapStamp[run] = _runMapCall;
            }

            _f[d0 + k].Run = _runMap[run];
        }
    }

    private int[] _copyOrder = [];
    private int[] _copyMap = [];

    // Where the subtree's slots are not in tree order, they are copied in the order of their slots, as a fresh layout would have appended them, and the
    // links are set afterwards. False, having copied nothing, when the slots are in tree order.
    private bool CopyInSlotOrder(FragmentTree source, int sourceParent, int parent)
    {
        int n = 0;
        bool ordered = true;
        for (int cur = source._f[sourceParent].First; cur >= 0;)
        {
            if (n == _copyOrder.Length)
            {
                Array.Resize(ref _copyOrder, Math.Max(64, n * 2));
            }

            ordered &= n == 0 || _copyOrder[n - 1] < cur;
            _copyOrder[n++] = cur;
            if (source._f[cur].First >= 0 && !IsLeftOut(source, cur))
            {
                cur = source._f[cur].First;
                continue;
            }

            while (source._f[cur].Next < 0 && source._f[cur].Parent != sourceParent)
            {
                cur = source._f[cur].Parent;
            }

            cur = source._f[cur].Next;
        }

        if (ordered)
        {
            return false;
        }

        Array.Sort(_copyOrder, 0, n);
        if (_copyMap.Length < source._count)
        {
            _copyMap = new int[Math.Max(source._count, _copyMap.Length * 2)];
        }

        int tail = _f[parent].Last;
        for (int k = 0; k < n; k++)
        {
            int s = _copyOrder[k];
            _copyMap[s] = IsLeftOut(source, s)
                ? AddBox(new Fragment(this, parent), Boxes.Make(source._f[s].Box), default).Index
                : CopyOne(source, s, parent);
        }

        int Copied(int s) => s >= 0 ? _copyMap[s] : -1;
        for (int k = 0; k < n; k++)
        {
            int s = _copyOrder[k], d = _copyMap[s];
            bool empty = IsLeftOut(source, s);
            _f[d].Parent = source._f[s].Parent == sourceParent ? parent : _copyMap[source._f[s].Parent];
            _f[d].First = empty ? -1 : Copied(source._f[s].First);
            _f[d].Last = empty ? -1 : Copied(source._f[s].Last);
            _f[d].Next = Copied(source._f[s].Next);
            _f[d].Prev = Copied(source._f[s].Prev);
        }

        // The copies follow the children the new parent already had.
        int first = _copyMap[source._f[sourceParent].First];
        _f[first].Prev = tail;
        if (tail >= 0)
        {
            _f[tail].Next = first;
        }
        else
        {
            _f[parent].First = first;
        }

        _f[parent].Last = _copyMap[source._f[sourceParent].Last];
        return true;
    }

    private bool IsLeftOut(FragmentTree source, int s) =>
        _leaveOut is { } marked && (FragmentKind)source._f[s].Kind == FragmentKind.Box && source._f[s].Box >= 0 && marked[source._f[s].Box] == _leaveOutStamp;

    private void CopyOneByOne(FragmentTree source, int sourceParent, int parent)
    {
        _runMapCall++;
        if (_runMap.Length < source._runCount)
        {
            int size = Math.Max(source._runCount, _runMap.Length * 2);
            _runMap = new int[size];
            _runMapStamp = new int[size];
        }

        if (CopyInSlotOrder(source, sourceParent, parent))
        {
            return;
        }

        // Pre-order, which here is the order of the slots: a box's fragments keep their order along the box chain.
        int depth = 0;
        _copyStackDst[0] = parent;
        int s = sourceParent;
        int cur = source._f[s].First;
        while (true)
        {
            if (cur >= 0)
            {
                if (IsLeftOut(source, cur))
                {
                    AddBox(new Fragment(this, _copyStackDst[depth]), Boxes.Make(source._f[cur].Box), default);
                    cur = source._f[cur].Next;
                    continue;
                }

                int n = CopyOne(source, cur, _copyStackDst[depth]);
                if (source._f[cur].First >= 0)
                {
                    depth++;
                    if (depth == _copyStackDst.Length)
                    {
                        Array.Resize(ref _copyStackDst, depth * 2);
                    }

                    _copyStackDst[depth] = n;
                    s = cur;
                    cur = source._f[cur].First;
                }
                else
                {
                    cur = source._f[cur].Next;
                }
            }
            else
            {
                if (depth == 0)
                {
                    break;
                }

                cur = source._f[s].Next;
                s = source._f[s].Parent;
                depth--;
            }
        }
    }

    private int CopyOne(FragmentTree source, int c, int parent)
    {
        var kind = (FragmentKind)source._f[c].Kind;
        var rect = new Rect(source._f[c].X, source._f[c].Y, source._f[c].W, source._f[c].H);
        int i = Append(kind, new Fragment(this, parent), source._f[c].Box, rect);
        _src[i] = c;
        _copyShifted |= i != c;
        _f[i].Traits = source._f[c].Traits;
        _f[i].AnchorBox = source._f[c].AnchorBox;
        _f[i].AnchorAxes = source._f[c].AnchorAxes;
        _f[i].AnchorDx = source._f[c].AnchorDx;
        _f[i].AnchorDy = source._f[c].AnchorDy;
        AnyScrollShift |= source.AnyScrollShift;
        AnyHidden |= source.AnyHidden;
        _f[i].TextStart = source._f[c].TextStart;
        _f[i].TextLength = source._f[c].TextLength;
        _f[i].Fragmentainer = source._f[c].Fragmentainer;
        _f[i].Baseline = source._f[c].Baseline;
        _f[i].LineEdge = source._f[c].LineEdge;
        CopyEdges(source, c, i);
        CopyTableBorders(source, c, i);
        int run = source._f[c].Run;
        if (run >= 0)
        {
            if (_runMapStamp[run] != _runMapCall)
            {
                GlyphRun r = source._runs[run];
                GlyphRunId id = AddGlyphRun(
                    r.Face, r.FontSize, r.TextStart, r.TextLength, r.RightToLeft,
                    new ReadOnlySpan<int>(source._glyphId, r.GlyphStart, r.GlyphCount),
                    new ReadOnlySpan<double>(source._glyphX, r.GlyphStart, r.GlyphCount),
                    new ReadOnlySpan<double>(source._glyphY, r.GlyphStart, r.GlyphCount),
                    new ReadOnlySpan<int>(source._glyphCluster, r.GlyphStart, r.GlyphCount), r.SyntheticBold, r.SyntheticSlant, r.Upright, r.Wait, r.UprightOrigin);
                _runMap[run] = id.Index;
                _runMapStamp[run] = _runMapCall;
            }

            _f[i].Run = _runMap[run];
        }

        if (kind == FragmentKind.Box)
        {
            int box = source._f[c].Box;
            if (_boxFirst.Length <= box)
            {
                int old = _boxFirst.Length;
                int size = Math.Max(Math.Max(Boxes.Count, box + 1), old * 2);
                Array.Resize(ref _boxFirst, size);
                Array.Resize(ref _boxLast, size);
                Array.Fill(_boxFirst, -1, old, size - old);
                Array.Fill(_boxLast, -1, old, size - old);
            }

            if (_boxLast[box] >= 0)
            {
                _nextOfBox[_boxLast[box]] = i;
            }
            else
            {
                _boxFirst[box] = i;
            }

            _boxLast[box] = i;
        }

        return i;
    }
}

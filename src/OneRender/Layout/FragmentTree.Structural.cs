namespace OneRender.Layout;

public sealed partial class FragmentTree
{
    // ---------------------------------------------------------------------------------------------------------------------
    // Children added to and dropped from one fragment in place, for a long list that gained or lost a few rows. Every other fragment keeps its index; the slots of
    // dropped fragments wait for reuse (as after SpliceReshaped), and new fragments take them.
    // ---------------------------------------------------------------------------------------------------------------------

    private LayoutDelta? _structScratch;
    private int[] _structAddedList = new int[64];
    private int _structAddedTotal;
    private int[] _structRemovedList = new int[64];
    private int _structRemovedTotal;
    private int _structOldCount;

    /// <summary>The <see cref="Version"/> of the last layout that added or dropped children of a fragment in place; meaningful while it equals <see cref="Version"/>.</summary>
    internal int StructVersion { get; private set; } = -1;

    /// <summary>True when the subtree rooted at <paramref name="f"/> holds only boxes, lines and text and no table, gap or grid record, so it can be dropped or written in place.</summary>
    internal bool IsPlainSubtree(int f) => (uint)f < (uint)_count && SubtreeIsPlain(this, f);

    /// <summary>True when the whole tree <paramref name="src"/> (rooted at its fragment 0) holds only boxes, lines and text and no side record.</summary>
    internal static bool IsPlainTree(FragmentTree src) => src._count > 0 && SubtreeIsPlain(src, 0);

    /// <summary>Starts a layout that adds and drops children in place: the version moves on and the lists of what was added and dropped start empty.</summary>
    internal void BeginStructural()
    {
        _version++;
        _structAddedTotal = 0;
        _structRemovedTotal = 0;
        _structOldCount = _count;
        StructVersion = _version;
    }

    /// <summary>Takes fragment <paramref name="f"/> and everything below it out of its parent's children. Their slots are free for the next fragment that is added.</summary>
    internal void RemoveChildSubtree(int f)
    {
        int p = _f[f].Parent, prev = _f[f].Prev, next = _f[f].Next;
        if (prev >= 0)
        {
            _f[prev].Next = next;
        }
        else if (p >= 0)
        {
            _f[p].First = next;
        }

        if (next >= 0)
        {
            _f[next].Prev = prev;
        }
        else if (p >= 0)
        {
            _f[p].Last = prev;
        }

        int sp = 0;
        PushOne(ref sp, f);
        while (sp > 0)
        {
            int g = _spliceStack[--sp];
            for (int c = _f[g].First; c >= 0; c = _f[c].Next)
            {
                PushOne(ref sp, c);
            }

            if (_f[g].Kind == (byte)FragmentKind.Box && (uint)_f[g].Box < (uint)_boxFirst.Length)
            {
                _boxFirst[_f[g].Box] = -1;
                _boxLast[_f[g].Box] = -1;
            }

            int r = _f[g].Run;
            if (r >= 0)
            {
                _garbageRuns++;
                _garbageGlyphs += _runs[r].GlyphCount;
            }

            _f[g].Run = -1;
            _f[g].Kind = DeadKind;
            _f[g].Box = -1;
            _f[g].Parent = -1;
            _f[g].First = -1;
            _f[g].Last = -1;
            _f[g].Next = -1;
            _f[g].Prev = -1;
            _f[g].NextOfBox = -1;
            _f[g].Src = -1;
            _f[g].Ex = 0;
            _f[g].Ox = 0;
            if (_freeCount == _free.Length)
            {
                Array.Resize(ref _free, _freeCount * 2);
            }

            _free[_freeCount++] = g;
            if (_structRemovedTotal == _structRemovedList.Length)
            {
                Array.Resize(ref _structRemovedList, _structRemovedTotal * 2);
            }

            _structRemovedList[_structRemovedTotal++] = g;
        }
    }

    /// <summary>
    /// Adds a copy of the tree <paramref name="src"/> (rooted at its fragment 0, laid out alone) as a child of <paramref name="parent"/>, before child <paramref name="before"/> (the
    /// last child for -1), at offset (<paramref name="x"/>, <paramref name="y"/>) in the parent. Returns the new root fragment.
    /// </summary>
    internal int InsertChildSubtree(FragmentTree src, int parent, int before, double x, double y)
    {
        AnyScrollShift |= src.AnyScrollShift;
        AnyHidden |= src.AnyHidden;
        _structScratch ??= new LayoutDelta();
        int root = -1;
        int sp = 0;
        PushPair(ref sp, parent, 0);
        while (sp > 0)
        {
            int s = _spliceStack[--sp];
            int dp = _spliceStack[--sp];
            int d = TakeSlot();
            InitFragment(d, src._f[s].Kind, dp, src._f[s].Box, 0, 0, 0, 0);
            _structScratch.Reset(false);
            Overwrite(src, s, d, _structScratch);
            if (root < 0)
            {
                root = d;
                _f[d].X = x;
                _f[d].Y = y;
            }

            if (_structAddedTotal == _structAddedList.Length)
            {
                Array.Resize(ref _structAddedList, _structAddedTotal * 2);
            }

            _structAddedList[_structAddedTotal++] = d;
            if (src._f[s].Kind == (byte)FragmentKind.Box)
            {
                int b = _f[d].Box;
                if ((uint)b < (uint)_boxFirst.Length)
                {
                    _boxFirst[b] = -1;
                    _boxLast[b] = -1;
                }

                LinkBox(b, d);
            }

            for (int c = src._f[s].Last; c >= 0; c = src._f[c].Prev)
            {
                PushPair(ref sp, d, c);
            }
        }

        if (before >= 0)
        {
            MoveLastBefore(parent, before);
        }

        return root;
    }

    /// <summary>
    /// Finishes a layout that added and dropped children in place: fills the pairing of <paramref name="delta"/> (every fragment stands where it stood; the added ones have no counterpart and
    /// the dropped slots are listed as gone), and compacts the glyph runs when dropped text outweighs the live one.
    /// </summary>
    internal void EndStructural(LayoutDelta delta)
    {
        int n = _count;
        int[] map = delta.BeginMap(n, _structOldCount);
        int old = Math.Min(n, _structOldCount);
        for (int i = 0; i < old; i++)
        {
            map[i] = i;
        }

        for (int i = old; i < n; i++)
        {
            map[i] = -1;
        }

        for (int k = 0; k < _structAddedTotal; k++)
        {
            int a = _structAddedList[k];
            map[a] = -1;
            delta.AddMapAdded(a);
        }

        for (int k = 0; k < _structRemovedTotal; k++)
        {
            // A dropped slot stands for nothing in the new tree, whether or not a fragment that was added took it.
            int r = _structRemovedList[k];
            if (r < n)
            {
                map[r] = -1;
            }

            delta.AddMapRemoved(r);
        }

        // Every slot that waits for reuse stands for nothing, whether it was dropped now or earlier.
        for (int k = 0; k < _freeCount; k++)
        {
            int dead = _free[k];
            if (dead < n)
            {
                map[dead] = -1;
            }
        }

        delta.EndMap();
        if (_garbageGlyphs > 4096 + (_glyphCount - _garbageGlyphs) || _garbageRuns > 1024 + (_runCount - _garbageRuns))
        {
            CompactRuns();
        }
    }
}

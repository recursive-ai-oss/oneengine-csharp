using OneRender.Layout;
using OneRender.Style;
using OneRender.Tree;

namespace OneRender.Painting;

// A stacking context whose items stand in one stretch of the list, everything inside it between the items that open and close it, is painted again
// as a whole: one that changed in a way its old slots cannot take (an opacity that starts or ends, a scope that comes or goes), and one the layout
// added. One the layout removed is cut out with the rest of the removed fragments (Painter.Structural.cs). The walk is the one a full paint makes
// from that fragment, so what stands in the list afterwards is what a full paint writes there.
//
// A stacking context is left to a full paint when anything of it is painted outside that stretch, or anything around it reaches in: a clip, scroll,
// sticky or anchored box above or a sticky, anchored or fixed one inside, collapsed table borders inside, blending or a backdrop filter, a 3D context, the top layer,
// editing, or a box above that paints from what is below it.
public sealed partial class Painter
{
    /// <summary>Tests and timings turn the painting of whole stacking contexts off to measure the full paint.</summary>
    internal static bool SplicePatchEnabled = true;

    /// <summary>How many stacking contexts patches have painted again or added (a diagnostic for tests).</summary>
    internal int SplicedUnits { get; private set; }

    // Where clips were put around a fragment's items because its containing blocks lie above its stacking context.
    private byte[] _preClipped = new byte[64];

    // The stacking contexts the patch under way paints as a whole, and the fragments inside them.
    private int[] _units = new int[4];
    private bool[] _unitAdded = new bool[4];
    private int _unitCount;
    private int[] _unitMark = new int[64];
    private int _unitStamp;

    // The fragments of the context being painted.
    private int[] _inside = new int[64];
    private int _insideStamp;

    // The stretches of the contexts the layout removed, in the list as it stood.
    private int[] _goneStart = new int[4], _goneEnd = new int[4];
    private int _goneCount;

    private void BeginUnits()
    {
        _unitCount = 0;
        int n = Math.Max(_n, _tree.Count);
        if (_unitMark.Length < n)
        {
            _unitMark = new int[Math.Max(n, _unitMark.Length * 2)];
            _inside = new int[_unitMark.Length];
            _unitStamp = 0;
            _insideStamp = 0;
        }

        if (++_unitStamp == int.MaxValue)
        {
            Array.Clear(_unitMark);
            _unitStamp = 1;
        }
    }

    private bool InUnit(int f) => _unitCount > 0 && f < _unitMark.Length && _unitMark[f] == _unitStamp;

    // Whether anything about the paint as a whole rules out painting one context on its own.
    private bool UnitsAllowed() =>
        SplicePatchEnabled && !_has3D && !_noPatch && _escapes.Count == 0 && _journalEditView is null && _hostEdit is null && !_jsRange && !_selRange
        && _journalSpell is null && _highlights is null && _scopedViewTransitions is null && _captureRoot < 0
        && Array.IndexOf(_blendInside, true, 0, Math.Min(_n, _blendInside.Length)) < 0;

    // The box above may not clip, scroll or stick what is below it, or paint anything from it.
    private bool UnitAncestorsAllow(int r)
    {
        int parent = _tree.ParentOf(r);
        if (parent < 0 || _tree.BoxOf(parent) is int pb && pb >= 0 && _boxes.Make(pb).Context is FormattingContext.Flex or FormattingContext.Grid)
        {
            // Out-of-flow children of flex and grid containers do not paint in tree order.
            return false;
        }

        for (int a = parent; a >= 0; a = _tree.ParentOf(a))
        {
            if ((_flags[a] & (FlagClips | FlagScroller | FlagSticky | FlagAnchor)) != 0 || (_jflags[a] & (JSpecial | JDecoration | JOutline | JWhole)) != 0
                || (a != 0 && (_jflags[a] & JUnpatchable) != 0) || _hid[a] != 0)
            {
                return false;
            }
        }

        return true;
    }

    // Classifies the context's fragments as a full paint does, linking them into lists of their own, and says whether it can be painted alone.
    private bool VisitUnit(int r)
    {
        Array.Fill(_listOf, -1, 0, _n);
        _lists = 0;
        _sortCount = 0;
        _prepassFor = null;
        _treeOrdValid = false;
        if (_boxOrdinal.Length < _boxes.Count)
        {
            Array.Resize(ref _boxOrdinal, Math.Max(_boxes.Count, _boxOrdinal.Length * 2));
        }

        if (++_insideStamp == int.MaxValue)
        {
            Array.Clear(_inside);
            _insideStamp = 1;
        }

        for (int f = r; f >= 0; f = NextInside(f, r))
        {
            _inside[f] = _insideStamp;
            _outlineHead[f] = -1;
            _outlineTail[f] = -1;
            _unitEnd[f] = 0;
            _ordinal[f] = 0;
            if (_tree.BoxOf(f) is int b && b >= 0)
            {
                _boxOrdinal[b] = 0;
            }
        }

        int said = Diagnostics.Items.Count;
        for (int f = r; f >= 0; f = NextInside(f, r))
        {
            Visit(f);
        }

        if (Diagnostics.Items.Count != said || _has3D || _scrollingPerspective || _escapes.Count != 0
            || (_flags[r] & FlagStackingContext) == 0 || (FragmentKind)_tree.KindOf(r) != FragmentKind.Box || _hid[r] != 0 || IsTopLayer(r))
        {
            return false;
        }

        ref readonly ComputedValues rv = ref _boxes.Make(_tree.BoxOf(r)).Values;
        if (rv.MixBlendMode != BlendMode.Normal || rv.Display.IsListItem || !UnitAncestorsAllow(r))
        {
            return false;
        }

        for (int f = r; f >= 0; f = NextInside(f, r))
        {
            if ((_flags[f] & (FlagSticky | FlagAnchor)) != 0)
            {
                return false;
            }

            int box = _tree.BoxOf(f);
            if ((FragmentKind)_tree.KindOf(f) != FragmentKind.Box || box < 0)
            {
                continue;
            }

            Box b = _boxes.Make(box);
            if (b.Values.Position == PositionKind.Fixed || !b.Values.BackdropFilter.IsNone || b.Values.MixBlendMode != BlendMode.Normal && f == r
                || IsTopLayer(f)
                || b.Context == FormattingContext.Table && b.Values.BorderCollapse == BorderCollapseKind.Collapse || b.Kind == BoxKind.Replaced && !b.IsAnonymous && b.Node.Replaced == ReplacedKind.Embedded)
            {
                return false;
            }

            // The ids carry a fragment's number among those of its box, which is counted here: they all have to be inside.
            for (int other = _tree.FirstFragmentOfBox(box); other >= 0; other = _tree.NextOfBoxOf(other))
            {
                if (_inside[other] != _insideStamp)
                {
                    return false;
                }
            }
        }

        return Array.IndexOf(_blendInside, true, 0, Math.Min(_n, _blendInside.Length)) < 0;
    }

    // Tree order within the subtree of r.
    private int NextInside(int f, int r)
    {
        int c = _tree.FirstChildOf(f);
        if (c >= 0)
        {
            return c;
        }

        for (; f != r; f = _tree.ParentOf(f))
        {
            int s = _tree.NextSiblingOf(f);
            if (s >= 0)
            {
                return s;
            }
        }

        return -1;
    }

    private void AddUnit(int r, bool added)
    {
        if (_unitCount == _units.Length)
        {
            Array.Resize(ref _units, _unitCount * 2);
            Array.Resize(ref _unitAdded, _unitCount * 2);
        }

        _units[_unitCount] = r;
        _unitAdded[_unitCount++] = added;
        for (int f = r; f >= 0; f = NextInside(f, r))
        {
            _unitMark[f] = _unitStamp;
        }
    }

    // x changed in a way its old slots cannot take: the stacking context around it (itself, if it is one) is painted again as a whole.
    private bool RepaintContextOf(int x)
    {
        int r = x;
        while (r >= 0 && (_flags[r] & FlagStackingContext) == 0)
        {
            r = _tree.ParentOf(r);
        }

        if (r < 0 || _tree.ParentOf(r) < 0 || !UnitsAllowed() || !UnitAncestorsAllow(r) || _preClipped[r] != 0
            || _spanStart[r] < 0 || _unitEnd[r] < _spanStart[r] + _spanCount[r])
        {
            return false;
        }

        for (int f = r; f >= 0; f = NextInside(f, r))
        {
            if ((_jflags[f] & JReported) != 0 || (_flags[f] & (FlagSticky | FlagAnchor)) != 0)
            {
                return false;
            }
        }

        AddUnit(r, false);
        LastPatchDecline = 0;
        return true;
    }

    // Paints the contexts noted: those that stand in the list over their old stretch, then the added ones, in painting order.
    private bool PaintUnits(DamageRegion damage)
    {
        for (int k = 0; k < _unitCount; k++)
        {
            int r = _units[k];
            if (!_unitAdded[k])
            {
                // One inside another of them is painted with it.
                if (InsideAnotherUnit(r))
                {
                    continue;
                }

                long phase = _phaseOf[r];
                int start = _spanStart[r], end = _unitEnd[r];
                if (!DropEntries(start, end) || !VisitUnit(r) || _phaseOf[r] != phase || !SpliceUnit(r, start, end, damage))
                {
                    return Fail();
                }
            }
        }

        while (true)
        {
            // The first of the added ones still to go in.
            int next = -1;
            for (int k = 0; k < _unitCount; k++)
            {
                if (_unitAdded[k] && (next < 0 || PaintsBefore(_units[k], _units[next])))
                {
                    next = k;
                }
            }

            if (next < 0)
            {
                return true;
            }

            int r = _units[next];
            _unitAdded[next] = false;

            // One added inside a context painted again went in with it.
            if (InsideAnotherUnit(r))
            {
                continue;
            }

            if (!VisitUnit(r) || InsertPosition(r) is not (>= 0 and int at) || !SpliceUnit(r, at, at, damage))
            {
                return Fail();
            }
        }
    }

    private bool InsideAnotherUnit(int r)
    {
        for (int a = _tree.ParentOf(r); a >= 0; a = _tree.ParentOf(a))
        {
            if (_unitMark[a] == _unitStamp)
            {
                return true;
            }
        }

        return false;
    }

    private static int ZOf(long phase) => (int)(uint)phase;

    private bool PaintsBefore(int a, int b) =>
        ZOf(_phaseOf[a]) != ZOf(_phaseOf[b]) ? ZOf(_phaseOf[a]) < ZOf(_phaseOf[b]) : TreeOrdinal(a) < TreeOrdinal(b);

    // CSS2 Appendix E: the positioned boxes and stacking contexts of a context paint by z-index and then tree order. The added one goes after the
    // one before it in that order that is in the list, or else before the one after it, or else after the rest of the context; -1 when none tells.
    private int InsertPosition(int r)
    {
        if (ZOf(_phaseOf[r]) < 0)
        {
            return -1;
        }

        int context = ContextOf(r);
        int before = -1, after = -1;
        _treeOrdValid = false;
        for (int f = 0; f < _n; f++)
        {
            if (f == r || (_phaseOf[f] >> 40) != 1 || _spanStart[f] < 0 || _tree.ParentOf(f) < 0 || ContextOf(f) != context)
            {
                continue;
            }

            if (IsTopLayer(f))
            {
                return -1;
            }

            if (ZOf(_phaseOf[f]) < 0)
            {
                continue;
            }

            // Among those on one side of it the items say which paints last or first: a flex or grid container can order its own otherwise than the tree.
            if (PaintsBefore(f, r))
            {
                if (_unitEnd[f] < _spanStart[f] + _spanCount[f])
                {
                    return -1;
                }

                before = Math.Max(before, _unitEnd[f]);
            }
            else
            {
                if (_preClipped[f] != 0)
                {
                    return -1;
                }

                after = after < 0 ? _spanStart[f] : Math.Min(after, _spanStart[f]);
            }
        }

        if (before >= 0 || after >= 0)
        {
            return before >= 0 ? before : after;
        }

        // No positioned box beside it: it goes after everything else in the context.
        if (_spanStart[context] < 0)
        {
            return -1;
        }

        int at = _spanStart[context] + _spanCount[context];
        for (int f = 0; f < _n; f++)
        {
            if (_spanStart[f] >= 0 && _tree.ParentOf(f) >= 0 && ContextOf(f) == context)
            {
                at = Math.Max(at, _spanStart[f] + _spanCount[f]);
                if ((_flags[f] & FlagAtomic) != 0)
                {
                    at = Math.Max(at, _unitEnd[f]);
                }
            }
        }

        return at;
    }

    // The records a context painted alone can make and give up: those of its scroll containers and its animations.
    private static bool MadeByAContext(byte kind) => kind is PatchScrollKind or PatchThumbKind or PatchAnimTransformKind or PatchAnimOpacityKind or PatchAnimSvgKind;

    // Forgets the records for scrolling and animation whose items lie in a stretch that goes away; false when one of another kind does.
    private bool DropEntries(int start, int end)
    {
        for (int k = _patchCount - 1; k >= 0; k--)
        {
            bool inside = false;
            for (int j = start; j < end && !inside; j++)
            {
                inside = _list[j].Id.Value == _patch[k].Id;
            }

            if (!inside)
            {
                continue;
            }

            if (!MadeByAContext(_patch[k].Kind))
            {
                return false;
            }

            Array.Copy(_patch, k + 1, _patch, k, _patchCount - k - 1);
            _patchCount--;
            for (int m = 0; m < _patchCount; m++)
            {
                ref PatchEntry e = ref _patch[m];
                e.ParentEntry -= e.ParentEntry > k ? 1 : 0;
                e.BlockEntry -= e.BlockEntry > k ? 1 : 0;
                e.ScrollerEntry -= e.ScrollerEntry > k ? 1 : 0;
                e.ScrollerEntryY -= e.ScrollerEntryY > k ? 1 : 0;
            }

            for (int f = 0; f < _n; f++)
            {
                _scrollEntryOf[f] -= _scrollEntryOf[f] > k ? 1 : 0;
                _stickyEntryOf[f] -= _stickyEntryOf[f] > k ? 1 : 0;
            }

            _vpEntry -= _vpEntry > k ? 1 : 0;
            _vbEntry -= _vbEntry > k ? 1 : 0;
        }

        return true;
    }

    // Walks the context (classified just now by VisitUnit) into a stage that replaces the items from start to end, and brings every record up to date.
    private bool SpliceUnit(int r, int start, int end, DamageRegion damage)
    {
        LinkSorted();
        _sortCount = 0;
        int said = Diagnostics.Items.Count, entries = _patchCount;
        _list.RetireRange(start, end);
        int tail = _list.Count;
        _list.BeginStage(start);
        bool cull = _cullOn, cullClipped = _cullClippedOn;
        _cullOn = _cullClippedOn = false;
        _fullPaint = true;
        try
        {
            Execute(CancellationToken.None, r);
        }
        finally
        {
            _fullPaint = false;
            _cullOn = cull;
            _cullClippedOn = cullClipped;
        }

        bool sound = _list.EndStage() && !_noPatch && Diagnostics.Items.Count == said && Diagnostics.Dropped == 0;
        for (int k = entries; k < _patchCount && sound; k++)
        {
            sound = MadeByAContext(_patch[k].Kind);
        }

        if (!sound)
        {
            _list.AbortStage(tail);
            _patchCount = entries;
            return false;
        }

        int built = _list.Count - tail;
        for (int j = tail; j < _list.Count; j++)
        {
            if (_list.NamesImage(j))
            {
                _list.ImagesRewritten = true;
                break;
            }
        }

        if (built > 0 || end > start)
        {
            _list.ReplaceRange(start, end, tail, damage);
            if (!ShiftRecords(r, start, end, built))
            {
                return false;
            }
        }

        int moved = start - tail;
        for (int f = r; f >= 0; f = NextInside(f, r))
        {
            _spanStart[f] += _spanStart[f] >= 0 ? moved : 0;
            _olStart[f] += _olStart[f] >= 0 ? moved : 0;
            _barStart[f] += _barStart[f] >= 0 ? moved : 0;
            _unitEnd[f] += _unitEnd[f] > 0 ? moved : 0;
        }

        _culledClipped.RemoveAll(f => _inside[f] == _insideStamp);
        _journalItems = _list.Count;
        SplicedUnits++;
        return true;
    }

    // Moves the indices of the records outside context r past a stretch that went from start..end to built items.
    private bool ShiftRecords(int r, int start, int end, int built)
    {
        int d = built - (end - start);
        bool insert = start == end;
        _treeOrdValid = false;
        for (int f = 0; f < _n; f++)
        {
            if (_inside[f] == _insideStamp)
            {
                continue;
            }

            int j = _spanStart[f];
            if (j >= 0)
            {
                if (j > start && j < end)
                {
                    if (_spanCount[f] > 0)
                    {
                        return false;
                    }

                    _spanStart[f] = TreeOrdinal(f) > TreeOrdinal(r) ? start + built : start;
                }
                else if (j > start || j == start && insert && (_spanCount[f] > 0 || _unitEnd[f] != start && TreeOrdinal(f) > TreeOrdinal(r)))
                {
                    _spanStart[f] = j + d;
                }
            }

            int u = _unitEnd[f];
            if (u > 0 && (u > start && u >= end || u == start && insert && IsAncestorOf(f, r)))
            {
                _unitEnd[f] = u + d;
            }

            if (_olStart[f] >= 0 && _olStart[f] >= end)
            {
                _olStart[f] += d;
            }

            if (_barStart[f] >= 0 && _barStart[f] >= end)
            {
                _barStart[f] += d;
            }
        }

        _vbStart += _vbStart >= 0 && _vbStart >= end ? d : 0;
        _canvasStart += _canvasStart >= end && _canvasStart > start ? d : 0;
        return true;
    }
}

using OneRender.Style;
using OneRender.Tree;

namespace OneRender.Layout;

internal sealed partial class Fragmenter
{
    private struct AFrame
    {
        public int Src;
        public int Next;

        /// <summary>Source top of the first line box of a list item, found before its children were detached (NaN when there is none or the box is not a list item).</summary>
        public double LineTop;
        public int KStart;
        public int KEnd;
        public int PiecesBase;
        public double SrcTop;
        public double XShift;
        public double AccBottom;

        /// <summary>The box's own left offset in its parent (source coordinates), for placing continuations of monolithic overflow.</summary>
        public double BoxX;

        /// <summary>True for an absolutely positioned box whose pieces hang from whichever ancestor has a piece in their fragmentainer (CSS Break 3 §5.1: out-of-flow boxes fragment in their containing block's fragmentation context).</summary>
        public bool Oof;

        /// <summary>
        /// True when the box overflows a fixed-height parent past a break chosen early: fragmentainers after <see cref="PvK"/> then start
        /// where that one physically ends (<see cref="PvY"/>, strip coordinates), not where the strip cut the next one.
        /// </summary>
        public bool PvOn;

        public int PvK;
        public double PvY;

        /// <summary>Strip offset of the bottom of the last in-flow box placed in this frame, when <see cref="HasLast"/>: where a following absolutely positioned box's static position is.</summary>
        public double LastFlowBottom;

        /// <summary>The fragment whose bottom is <see cref="LastFlowBottom"/>, or -1.</summary>
        public int LastFlow;
        public bool HasLast;

        /// <summary>Where the content of that box ends (see <see cref="WithoutTrailingFlexMargin"/>): the column it ends in is where the static inline position is.</summary>
        public double LastFlowContentEnd;
    }

    private AFrame[] _af = new AFrame[32];
    private double _topLineTop = double.NaN;
    private int _asp;
    private int[] _pieces = new int[64];
    private int _plTop;
    private double[] _pcTop = new double[64];
    private double[] _pcContent = new double[64];
    private double[] _accL = new double[64];
    private double[] _accT = new double[64];
    private double[] _accR = new double[64];
    private double[] _accB = new double[64];
    private int _pieceBudget;
    private bool _pieceLimitHit;
    private int _repeatBudget;

    // The row being applied.
    private int _rFk;
    private int _rCount;
    private int _rColBase;
    private double _rH;
    private double _rLastH = double.NaN;
    private double _rFirstH = double.NaN;
    private RowRecord _rRec;
    private bool _rNest;
    private PlanRecord _rPlan;

    /// <summary>True when the piece budget ran out during <see cref="Apply"/> and a box was kept whole in one column.</summary>
    internal bool PieceLimitHit => _pieceLimitHit;

    internal void ClearLimitFlag() => _pieceLimitHit = false;

    private void EnsureFragments(int n)
    {
        if (_pcTop.Length >= n)
        {
            return;
        }

        int size = Math.Max(n, _pcTop.Length * 2);
        Array.Resize(ref _pcTop, size);
        Array.Resize(ref _pcContent, size);
        Array.Resize(ref _accL, size);
        Array.Resize(ref _accT, size);
        Array.Resize(ref _accR, size);
        Array.Resize(ref _accB, size);
    }

    // Strip coordinates of fragmentainer k as seen from a frame: past the frame's pivot the fragmentainers are the physical ones that
    // follow the pivot's own physical end (constant height _rH), not the strip's.
    private double YsV(int k, in AFrame f) => f.PvOn && k > f.PvK ? f.PvY + ((k - f.PvK - 1) * _rH) : _pYs[_rFk + k];

    private double YeV(int k, in AFrame f) => f.PvOn && k >= f.PvK ? f.PvY + ((k - f.PvK) * _rH) : _pYe[_rFk + k];

    private double TV(int k, in AFrame f) => f.PvOn && k > f.PvK ? 0 : _pT[_rFk + k];

    // The first fragmentainer of the row whose content ends after y; the last one takes everything beyond.
    private int FindK(double y, int lo, int hi) => FindK(y, lo, hi, default);

    private int FindK(double y, int lo, int hi, in AFrame f)
    {
        int a = lo, b = hi;
        while (a < b)
        {
            int mid = (a + b) >> 1;
            if (y < YeV(mid, in f))
            {
                b = mid;
            }
            else
            {
                a = mid + 1;
            }
        }

        return Math.Min(a, hi);
    }

    // The fragmentainer where a box that ends at y ends.
    private int FindKEnd(double y, int lo, int hi) => FindKEnd(y, lo, hi, default);

    private int FindKEnd(double y, int lo, int hi, in AFrame f)
    {
        int a = lo, b = hi;
        while (a < b)
        {
            int mid = (a + b) >> 1;
            if (y <= YeV(mid, in f) + Eps)
            {
                b = mid;
            }
            else
            {
                a = mid + 1;
            }
        }

        return Math.Min(a, hi);
    }

    /// <summary>
    /// Rewrites the container's fragment as <see cref="Plan"/> decided: its children become columns (and the full-width
    /// <c>column-span: all</c> boxes between them), and each box that crosses a break is split into one fragment per column. The
    /// first fragment of a box keeps its identity, so fragment handles taken before stay valid. Box fragments of one box stay
    /// chained with <see cref="Fragment.NextOfBox"/> in column order.
    /// </summary>
    internal void Apply(FragmentTree tree, int planIndex, CancellationToken ct)
    {
        _t = tree;
        UseBoxes(tree.Boxes);
        PlanRecord plan = _plans[planIndex];
        if (_kind == FragmentationKind.Column)
        {
            _repeats.Clear();
            if (plan.Repeats is { } repeats)
            {
                _repeats.AddRange(repeats);
            }
        }

        int root = plan.Frag;
        EnsureFragments(tree.Count + 16);
        _pieceBudget = MaxPieces;
        _reachBudget = MaxPieces;
        _repeatBudget = _kind == FragmentationKind.Page ? RepeatAllowance(plan, ct) : RepeatedFragments;
        if (_kind == FragmentationKind.Column)
        {
            _heightDefinite = plan.DefiniteH;
            ComputeOofExtent(root, -plan.ContentTop);
            if (OpenAbsBreaks(root, in plan, ct))
            {
                ComputeOofExtent(root, -plan.ContentTop);
            }

            if ((plan.Balanced && !plan.DefiniteH && !plan.Nested || plan.SpanCount > 0) && !plan.Wrap)
            {
                NoteHint(tree.BoxOf(root));
            }
        }

        // The first line box of a list item that is itself the multi-column container, found while its children are still in source order
        // (CSS Lists 3 section 3.1: the outside marker sits beside it, across spanners and column cuts).
        _topLineTop = double.NaN;
        if (tree.BoxOf(root) >= 0 && (_boxes.Make(tree.BoxOf(root)).Flags & BoxTraits.ListItem) != 0 && FirstLineTop(tree.FirstChildOf(root), -plan.ContentTop, out double rootLine))
        {
            _topLineTop = rootLine;
        }

        _rootHoldsAbsolutes = tree.BoxOf(root) < 0 || HoldsAbsolutes(_boxes.Make(tree.BoxOf(root)));
        _rootNode = tree.BoxOf(root) < 0 ? -1 : _boxes.NodeIndexOf(tree.BoxOf(root));
        _againstParent = -1;
        int child = tree.DetachChildren(root);
        int row = 0;
        int spanNo = 0;
        StartRow(plan, row, root);
        int steps = 0;
        // The marker is placed in the row of columns that holds the item's first line, which may follow spanners (Multicol 1 section 7).
        int deferred = -1, deferRow = 0;
        while (child >= 0)
        {
            int c = child;
            child = tree.NextSiblingOf(c);
            if (spanNo < plan.SpanCount && _spans[plan.SpanStart + spanNo].Frag == c)
            {
                SpannerRecord sp = _spans[plan.SpanStart + spanNo];
                Rect r = tree.BorderBoxOf(c);
                tree.SetBorderBox(new Fragment(tree, c), new Rect(r.X, plan.ContentTop + sp.OutY, r.Width, r.Height));
                tree.AppendChild(root, c);
                spanNo++;
                row++;
                StartRow(plan, row, root);
                if (deferred >= 0 && deferRow == row)
                {
                    PlaceTop(deferred, plan);
                    deferred = -1;
                }

                continue;
            }

            if (!double.IsNaN(_topLineTop) && _rCount > 0 && deferred < 0 && (FragmentKind)tree.KindOf(c) == FragmentKind.Box && tree.BoxOf(c) >= 0
                && _boxes.Make(tree.BoxOf(c)) is { Kind: BoxKind.Marker } mk && (mk.Flags & BoxTraits.OutsideMarker) != 0)
            {
                int target = row;
                while (target - row < plan.SpanCount - spanNo && _topLineTop >= _spans[plan.SpanStart + target].Bottom - Eps)
                {
                    target++;
                }

                if (target < plan.SpanCount && _topLineTop >= _spans[plan.SpanStart + target].Top - Eps)
                {
                    // The first line is inside a spanner, which is full width: the marker hangs from the container beside that line.
                    SpannerRecord inSp = _spans[plan.SpanStart + target];
                    Rect mr = tree.BorderBoxOf(c);
                    tree.SetBorderBox(new Fragment(tree, c), new Rect(mr.X, plan.ContentTop + inSp.OutY + (_topLineTop - inSp.Top), mr.Width, mr.Height));
                    tree.AppendChild(root, c);
                    continue;
                }

                if (target > row)
                {
                    deferred = c;
                    deferRow = target;
                    continue;
                }
            }

            if (_rCount == 0)
            {
                tree.AppendChild(root, c);
                continue;
            }

            PlaceTop(c, plan);
            if ((++steps & 255) == 0)
            {
                ct.ThrowIfCancellationRequested();
            }
        }

        if (deferred >= 0)
        {
            PlaceTop(deferred, plan);
        }

        if (_kind == FragmentationKind.Column && plan.PerRow > 0 && _boxes.Make(tree.BoxOf(root)).Values.Ext.Continue == 1)
        {
            DiscardOverflowColumns(tree, root, plan.PerRow);
        }

        double aligned = _kind == FragmentationKind.Column ? AlignColumnsContent(tree, in plan, root) : 0;

        // Scrollable overflow of the container: its own area and the columns, which may stick out sideways (Multicol 1 §8).
        Rect ov = tree.OverflowOf(root);
        double l = ov.X, t = ov.Y, rr = ov.Right, bb = ov.Bottom;
        for (int c = tree.FirstChildOf(root); c >= 0; c = tree.NextSiblingOf(c))
        {
            Rect r = tree.BorderBoxOf(c);
            Rect o = (FragmentKind)tree.KindOf(c) == FragmentKind.Column ? new Rect(_accL[c], _accT[c], _accR[c] - _accL[c], _accB[c] - _accT[c]) : tree.OverflowOf(c);
            l = Math.Min(l, r.X + o.X);
            t = Math.Min(t, r.Y + o.Y);
            rr = Math.Max(rr, r.X + o.Right);
            bb = Math.Max(bb, r.Y + o.Bottom);
        }

        bool skipped = _boxes.Make(tree.BoxOf(root)).Values.SkipsContents;
        tree.SetOverflowRaw(root, skipped ? new Rect(0, 0, tree.BorderBoxOf(root).Width, tree.BorderBoxOf(root).Height) : new Rect(l, t, rr - l, bb - t));
        PlanRecord placed = plan;
        placed.ContentTop += aligned;
        RecordMulticolGaps(tree, placed, root);
        if (_repeats.Count > 0)
        {
            ApplyRepeats(tree);
        }

        FitRowGroups(tree);
    }

    // Box Alignment 3 §5.3: align-content of a multi-column container moves its rows of columns and spanners as one within its content box.
    // Returns how far down they went.
    private double AlignColumnsContent(FragmentTree tree, in PlanRecord plan, int root)
    {
        int box = tree.BoxOf(root);
        if (box < 0)
        {
            return 0;
        }

        ref readonly ComputedValues v = ref _boxes.Make(box).Values;
        if (!v.IsMulticol || v.AlignContent is not (AlignKind.Center or AlignKind.SpaceAround or AlignKind.SpaceEvenly or AlignKind.End or AlignKind.FlexEnd))
        {
            return 0;
        }

        double bottom = plan.ContentTop;
        for (int c = tree.FirstChildOf(root); c >= 0; c = tree.NextSiblingOf(c))
        {
            if (!IsOutOfFlow(tree, c))
            {
                Rect r = tree.BorderBoxOf(c);
                bottom = Math.Max(bottom, r.Y + r.Height);
            }
        }

        double padding = v.PaddingBottom.Resolve(plan.ContentW);
        double free = tree.BorderBoxOf(root).Height - v.BorderBottomWidth - padding - bottom;
        if (double.IsNaN(free) || (free < 0 && v.AlignContentOverflow != AlignOverflowKind.Unsafe))
        {
            return 0;
        }

        double dy = Math.Floor((v.AlignContent is AlignKind.End or AlignKind.FlexEnd ? free : free / 2) * 64) / 64;
        for (int c = tree.FirstChildOf(root); dy != 0 && c >= 0; c = tree.NextSiblingOf(c))
        {
            if (!IsOutOfFlow(tree, c))
            {
                Rect r = tree.BorderBoxOf(c);
                tree.SetBorderBox(new Fragment(tree, c), new Rect(r.X, r.Y + dy, r.Width, r.Height));
            }
        }

        return dy;
    }

    private bool IsOutOfFlow(FragmentTree tree, int c) =>
        (FragmentKind)tree.KindOf(c) == FragmentKind.Box && tree.BoxOf(c) >= 0 && _boxes.Make(tree.BoxOf(c)).Values.Position is PositionKind.Absolute or PositionKind.Fixed;

    // CSS Tables 3 §9 with CSS Break 3 §5.4: on each page of a broken table the box of a row group goes from its first row there to its
    // last. The cut gives it the whole height of the page's content, with the room below the last row and any kept for repeated groups.
    private void FitRowGroups(FragmentTree tree)
    {
        foreach (int table in _pageTables)
        {
            Fragment first = tree.FragmentOf(_boxes.Make(table));
            if (first.IsNull || first.NextOfBox.IsNull)
            {
                continue;
            }

            int pieces = 0;
            for (Fragment f = first; !f.IsNull && pieces < MaxFragmentainers; f = f.NextOfBox, pieces++)
            {
                for (int g = tree.FirstChildOf(f.Index); g >= 0; g = tree.NextSiblingOf(g))
                {
                    FitRowGroup(tree, g);
                }
            }
        }
    }

    private void FitRowGroup(FragmentTree tree, int group)
    {
        if ((FragmentKind)tree.KindOf(group) != FragmentKind.Box || (tree.TraitsOf(group) & (byte)FragmentTraits.Repeated) != 0
            || _boxes.Make(tree.BoxOf(group)).Context is not (FormattingContext.TableRowGroup or FormattingContext.TableHeaderGroup or FormattingContext.TableFooterGroup))
        {
            return;
        }

        double top = double.PositiveInfinity, bottom = double.NegativeInfinity;
        for (int row = tree.FirstChildOf(group); row >= 0; row = tree.NextSiblingOf(row))
        {
            Rect r = tree.BorderBoxOf(row);
            top = Math.Min(top, r.Y);
            bottom = Math.Max(bottom, r.Bottom);
        }

        Rect box = tree.BorderBoxOf(group);
        top = Math.Max(0, top);
        bottom = Math.Min(box.Height, bottom);
        if (!(bottom > top) || (top <= Eps && bottom >= box.Height - Eps))
        {
            return;
        }

        for (int row = tree.FirstChildOf(group); row >= 0; row = tree.NextSiblingOf(row))
        {
            Rect r = tree.BorderBoxOf(row);
            tree.SetBorderBox(new Fragment(tree, row), new Rect(r.X, r.Y - top, r.Width, r.Height));
        }

        tree.SetBorderBox(new Fragment(tree, group), new Rect(box.X, box.Y + top, box.Width, bottom - top));
    }

    /// <summary>
    /// CSS Overflow 4 section 5.3.3 (<c>continue: discard</c>): a multicol container keeps its first row of columns and drops the overflow
    /// columns, the column rows below and every <c>column-span: all</c> box with what follows it.
    /// </summary>
    private static void DiscardOverflowColumns(FragmentTree tree, int root, int perRow)
    {
        int columns = 0;
        bool dropping = false;
        int c = tree.FirstChildOf(root);
        while (c >= 0)
        {
            int next = tree.NextSiblingOf(c);
            if ((FragmentKind)tree.KindOf(c) == FragmentKind.Column)
            {
                if (dropping || ++columns > perRow)
                {
                    dropping = true;
                    tree.Discard(tree.Make(c));
                }
            }
            else if (columns > 0 || dropping)
            {
                dropping = true;
                tree.Discard(tree.Make(c));
            }

            c = next;
        }
    }

    /// <summary>The block size of the first row of columns of a plan (the rows below it, when there are any, are not part of it).</summary>
    internal double FirstRowHeight(in PlanRecord plan) => plan.RowCount > 0 ? _rows[plan.RowStart].H : double.NaN;

    // Copies each repeating table's header group to the top of its pieces after the first, and its footer group to the bottom of its
    // pieces before the last.
    private void ApplyRepeats(FragmentTree tree)
    {
        var pieces = new List<int>();
        foreach (RepeatRecord rec in _repeats)
        {
            pieces.Clear();
            Box tb = _boxes.Make(rec.Box);
            for (Fragment f = tree.FragmentOf(tb); !f.IsNull && pieces.Count < MaxFragmentainers; f = f.NextOfBox)
            {
                pieces.Add(f.Index);
            }

            if (pieces.Count < 2)
            {
                continue;
            }

            Rect hr = rec.Header >= 0 ? tree.BorderBoxOf(rec.Header) : default;
            Rect fr = rec.Footer >= 0 ? tree.BorderBoxOf(rec.Footer) : default;
            // Copies go only into the pieces after the one with the table's own header, and before the one with its own footer.
            int headerAt = rec.Header >= 0 ? pieces.IndexOf(tree.ParentOf(rec.Header)) : -1;
            int footerAt = rec.Footer >= 0 ? pieces.IndexOf(tree.ParentOf(rec.Footer)) : -1;
            for (int k = 0; k < pieces.Count; k++)
            {
                int piece = pieces[k];
                int firstBody = -1, lastBody = -1;
                for (int c = tree.FirstChildOf(piece); c >= 0; c = tree.NextSiblingOf(c))
                {
                    // Anonymous row groups wrap content that is not a row, so what is neither a repeated group, a caption nor a column counts.
                    if ((FragmentKind)tree.KindOf(c) == FragmentKind.Box && (tree.TraitsOf(c) & (byte)FragmentTraits.Repeated) == 0
                        && _boxes.Make(tree.BoxOf(c)).Context is not (FormattingContext.TableHeaderGroup or FormattingContext.TableFooterGroup
                            or FormattingContext.TableCaption or FormattingContext.TableColumnGroup or FormattingContext.TableColumn))
                    {
                        if (firstBody < 0)
                        {
                            firstBody = c;
                        }

                        lastBody = c;
                    }
                }

                if (k > Math.Max(0, headerAt) && rec.Header >= 0 && firstBody >= 0)
                {
                    // The header goes in the room reserved above the first row of the piece (CSS Tables 3 §9.1: it repeats at the top of
                    // every fragment). The row group's own box starts at the top of the piece and holds that room, so measure from its first row.
                    // The rows of an anonymous row group are the table's own children: then the first of them is the row itself.
                    bool bare = _boxes.Make(tree.BoxOf(firstBody)).Context == FormattingContext.TableRow;
                    int firstRow = bare ? -1 : tree.FirstChildOf(firstBody);
                    double rowTop = tree.BorderBoxOf(firstBody).Y + (firstRow >= 0 ? tree.BorderBoxOf(firstRow).Y : bare ? 0 : rec.HeaderReserve);
                    // A row that was cut goes on at the top of the piece, the room for the header inside it.
                    tree.CloneSubtree(rec.Header, piece, new Rect(hr.X, Math.Max(0, rowTop - rec.HeaderReserve), hr.Width, hr.Height), rec.Box);
                }

                if (k < (footerAt < 0 ? pieces.Count - 1 : footerAt) && rec.Footer >= 0 && lastBody >= 0)
                {
                    // The footer follows the last row of the piece, at the gap it had after the last row group in the table. The row
                    // group's box runs on to where the footer's room begins, so measure from its last row.
                    Rect lb = tree.BorderBoxOf(lastBody);
                    bool bareRow = _boxes.Make(tree.BoxOf(lastBody)).Context == FormattingContext.TableRow;
                    int lastRow = bareRow ? -1 : tree.LastChildOf(lastBody);
                    double rowBottom = lastRow >= 0 ? lb.Y + tree.BorderBoxOf(lastRow).Bottom : bareRow ? lb.Bottom : lb.Bottom - rec.FooterReserve;
                    // Over monolithic overflow that fills the page, the footer stays at the page's foot.
                    rowBottom = Math.Min(rowBottom, tree.BorderBoxOf(piece).Height - rec.FooterReserve);
                    tree.CloneSubtree(rec.Footer, piece, new Rect(fr.X, rowBottom + (rec.FooterReserve - fr.Height), fr.Width, fr.Height), rec.Box);
                }
            }
        }
    }

    // The bottom of the last in-flow child placed directly in the container (see AFrame.LastFlowBottom), kept across top-level children.
    private bool _topHas;
    private double _topLast;
    private int _topLastFrag;
    private double _topLastEnd;

    private void StartRow(in PlanRecord plan, int row, int root)
    {
        _topHas = false;
        RowRecord rec = _rows[plan.RowStart + row];
        _rFk = rec.FkStart;
        _rCount = rec.FkCount;
        _rColBase = rec.ColBase;
        _rH = rec.H;
        _rLastH = rec.LastH;
        _rFirstH = rec.FirstH;
        _rRec = rec;
        _rNest = plan.Nested;
        _rPlan = plan;
        _plTop = 0;
        if (_kind == FragmentationKind.Column && rec.Room >= 1 && _oofEnd > rec.RoomStart + Eps)
        {
            OpenRoomRow(root, plan, ref rec);
        }

        if (_rCount == 0)
        {
            return;
        }

        if (_kind == FragmentationKind.Column && (row == plan.RowCount - 1 && (!plan.Wrap || plan.Nested)))
        {
            AddOverflowColumns(root, plan, rec);
        }
        else if (_kind == FragmentationKind.Column && row < plan.RowCount - 1 && !plan.Wrap && !plan.Nested && _rCount < plan.PerRow)
        {
            AddRowColumnsForPositioned(root, plan, rec);
        }

        if (_pieces.Length < _rCount)
        {
            Array.Resize(ref _pieces, Math.Max(_rCount, _pieces.Length * 2));
        }

        for (int k = 0; k < _rCount; k++)
        {
            // Multicol 2 section 4.4: with column-wrap the columns beyond one row's worth start a new row below.
            bool wraps = plan.Wrap && (!plan.SplitRows || rec.Uneven > 0);
            int inRow = wraps ? k % plan.PerRow : k;
            double rowOffset = wraps ? WrapRowOffset(in rec, k / plan.PerRow, plan.RowGap) : 0;
            int sub = plan.Nested ? k / plan.PerRow : 0;
            if (plan.Nested && plan.Definite && sub >= plan.SubRows)
            {
                // Content past the container's own height makes overflow columns beside the last row (Multicol 1 section 8).
                sub = plan.SubRows - 1;
                inRow = k - (sub * plan.PerRow);
            }

            double x = plan.Rtl ? plan.ContentLeft + plan.ContentW - plan.ColW - (inRow * plan.Stride) : plan.ContentLeft + (inRow * plan.Stride);
            double colH = BalancedRowColumn(k / Math.Max(1, plan.PerRow)) ? rec.LastH : wraps && k < plan.PerRow && rec.FirstH > 0 ? rec.FirstH : rec.H;
            if (plan.Nested)
            {
                colH = NestedColumnHeight(in plan, sub);
                rowOffset = plan.Lead + NestedRowTop(in plan, sub);
            }

            else if (rec.Uneven > 0)
            {
                colH = _uneven[rec.Uneven - 1 + (k / plan.PerRow)].Height;
            }

            colH = Math.Max(1, colH); // Break 3 section 4: a fragmentainer is at least 1px high
            // Paged Media 3 section 7: pages can differ in width as well as height.
            double colW = _kind == FragmentationKind.Page && PageWidths is { } pageWidths && (uint)(_rColBase + k) < (uint)pageWidths.Length ? pageWidths[_rColBase + k] : plan.ColW;
            int col = _t.AddColumnFragment(root, new Rect(x, plan.ContentTop + rec.OutY + rowOffset, colW, colH), _rColBase + k);
            EnsureFragments(_t.Count + 16);
            _pieces[k] = col;
            _pcTop[col] = 0;
            _pcContent[col] = 0;
            _accL[col] = 0;
            _accT[col] = 0;
            _accR[col] = colW;
            _accB[col] = colH;
        }

        _plTop = _rCount;
    }

    // Multicol 2 section 4.4: the row below a spanner that ended inside a grid row is as tall as what is left of that row, and the rows after it are a row gap apart.
    private double WrapRowOffset(in RowRecord rec, int subRow, double gap)
    {
        if (rec.Uneven > 0)
        {
            return _uneven[rec.Uneven - 1 + subRow].Top;
        }

        if (subRow == 0)
        {
            return 0;
        }

        double s0 = rec.FirstH > 0 ? rec.FirstH : rec.H;
        return s0 + gap + ((subRow - 1) * (rec.H + gap));
    }

    private static double NestedColumnHeight(in PlanRecord plan, int subRow) =>
        subRow == plan.ContentRows - 1 || (plan.Tail > 0 && subRow >= plan.Tail - 1) ? plan.LastH : subRow == 0 ? plan.FirstH : plan.RestH;

    // Where row subRow of a nested container starts, below the start of its first.
    private static double NestedRowTop(in PlanRecord plan, int subRow)
    {
        int full = plan.Tail > 0 ? Math.Min(subRow, plan.Tail - 1) : subRow;
        double top = full == 0 ? 0 : plan.FirstH + ((full - 1) * plan.RestH);
        return top + ((subRow - full) * plan.LastH);
    }

    // The block size of fragmentainer k of the row being applied.
    private double ColumnHeightOf(int k) => Math.Max(1, ColumnHeightRaw(k));

    private double ColumnHeightRaw(int k) => _rNest ? NestedColumnHeight(in _rPlan, _rPlan.Definite ? Math.Min(k / _rPlan.PerRow, _rPlan.SubRows - 1) : k / _rPlan.PerRow) : _rRec.Uneven > 0 ? _uneven[_rRec.Uneven - 1 + (k / _rPlan.PerRow)].Height : BalancedRowColumn(k / Math.Max(1, _rPlan.PerRow)) ? _rLastH : _rPlan.Wrap && k < _rPlan.PerRow && _rFirstH > 0 ? _rFirstH : _rH;

    // How far down a box that continues past column k fills it: the column's height, but in a wrapped container that balances
    // (Multicol 2 section 4.2) each row's columns are only as tall as the content of the tallest one, which forced breaks can
    // leave far short of the column-height.
    private double FillHeight(int k, in AFrame f)
    {
        double h = ColumnHeightOf(k);
        int per = _rPlan.PerRow;
        if (_rNest || !_rPlan.Wrap || !_rPlan.Balanced || per < 1 || per > 64)
        {
            return h;
        }

        double tallest = 0;
        for (int q = k / per * per, end = Math.Min(_rCount, q + per); q < end; q++)
        {
            tallest = Math.Max(tallest, YeV(q, in f) - YsV(q, in f) + TV(q, in f));
        }

        return Math.Min(h, tallest);
    }

    // Multicol 2 section 4.2: the columns of the last row of a wrapped container are balanced inside the column height, so they are shorter than the rows above.
    private bool BalancedRowColumn(int subRow) => !double.IsNaN(_rLastH) && subRow == (_rCount - 1) / Math.Max(1, _rPlan.PerRow);

    // A row with no in-flow content whose positioned boxes reach past its start gets columns as tall as the room left in the container, the
    // first one starting at the row's own start, and then the columns that reach their end.
    private void OpenRoomRow(int root, in PlanRecord plan, ref RowRecord rec)
    {
        int need = _pN + 1;
        if (_pYs.Length < need)
        {
            int size = Math.Max(need, _pYs.Length * 2);
            Array.Resize(ref _pYs, size);
            Array.Resize(ref _pYe, size);
            Array.Resize(ref _pT, size);
            Array.Resize(ref _pB, size);
        }

        int at = _pN;
        _pYs[at] = rec.RoomStart;
        _pYe[at] = rec.RoomStart + rec.Room;
        _pT[at] = 0;
        _pB[at] = 0;
        _rFk = at;
        _rCount = 1;
        _rH = rec.Room;
        rec.H = rec.Room;
        AddOverflowColumns(root, plan, rec);
    }

    // Multicol 1 section 7.1: a positioned box that starts in a row before a spanner and reaches past its columns goes into the row's
    // further columns, up to the column count.
    private void AddRowColumnsForPositioned(int root, in PlanRecord plan, RowRecord rec)
    {
        double start = _pYs[_rFk], end = _pYe[_rFk + _rCount - 1], reach = double.NegativeInfinity;
        for (int i = 0; i < _ivCurN; i++)
        {
            // One whose static position is at the very end of the row starts in it.
            if (_ivCur[i].Start >= start - Eps && _ivCur[i].Start <= end + Eps && !_ivCur[i].Mono)
            {
                reach = Math.Max(reach, _ivCur[i].End);
            }
        }

        if (reach > end + Eps)
        {
            double all = _oofEnd;
            _oofEnd = reach;
            AddOverflowColumns(root, plan, rec, plan.PerRow);
            _oofEnd = all;
        }
    }

    // Multicol 1 section 7.1: absolutely positioned content that reaches past the last column goes into further columns, which the
    // container's width does not make room for (they overflow it). Abspos boxes are only positioned after the strip was planned, so the
    // extra columns are added here: the row's fragmentainer records are copied to the end of the pool with the new ones appended.
    private void AddOverflowColumns(int root, in PlanRecord plan, RowRecord rec, int most = int.MaxValue)
    {
        double h = rec.H;
        if (!(h >= 1) || h >= 1e29 || !(_oofEnd > double.NegativeInfinity))
        {
            return;
        }

        int last = _rFk + _rCount - 1;
        double limit = _pYs[last] + (plan.Nested ? NestedColumnHeight(in plan, (_rCount - 1) / plan.PerRow) : h) - _pT[last];
        double planned = limit;
        limit = ColumnEndPastMonoliths(_pYs[last] - _pT[last], limit);
        if (_oofEnd <= planned + Eps && limit <= planned + Eps)
        {
            return;
        }

        int extra = (int)Math.Min(1000, Math.Ceiling(Math.Max(0, _oofEnd - limit - Eps) / h));
        extra = Math.Min(extra, most - _rCount);
        if (plan.Balanced && !plan.Nested)
        {
            // Balancing made the columns tall enough for what it was told of; it opens columns up to the count, none beyond it.
            extra = Math.Max(0, Math.Min(extra, plan.PerRow - _rCount));
            if (extra <= 0 && limit <= planned + Eps)
            {
                return;
            }
        }

        int n = _rCount + extra;
        int baseIdx = Math.Max(_pN, _pYs.Length - 0);
        int need = _pN + n;
        if (_pYs.Length < need)
        {
            int size = Math.Max(need, _pYs.Length * 2);
            Array.Resize(ref _pYs, size);
            Array.Resize(ref _pYe, size);
            Array.Resize(ref _pT, size);
            Array.Resize(ref _pB, size);
        }

        baseIdx = _pN;
        for (int i = 0; i < _rCount; i++)
        {
            _pYs[baseIdx + i] = _pYs[_rFk + i];
            _pYe[baseIdx + i] = _pYe[_rFk + i];
            _pT[baseIdx + i] = _pT[_rFk + i];
            _pB[baseIdx + i] = _pB[_rFk + i];
        }

        _pYe[baseIdx + _rCount - 1] = limit;
        double ys = limit;
        int added = 0;
        for (; added < extra && (added == 0 || ys < _oofEnd - Eps); added++)
        {
            int at = baseIdx + _rCount + added;
            double ye = ColumnEndPastMonoliths(ys, ys + h);
            _pYs[at] = ys;
            _pYe[at] = ye;
            _pT[at] = 0;
            _pB[at] = 0;
            ys = ye;
        }

        _rFk = baseIdx;
        _rCount += added;
    }

    private bool _rootHoldsAbsolutes;

    private void PlaceTop(int c, in PlanRecord plan)
    {
        _asp = 0;
        PushFrame(new AFrame { Src = -1, Next = -1, LineTop = _topLineTop, KStart = 0, KEnd = _rCount - 1, PiecesBase = 0, SrcTop = -plan.ContentTop, XShift = -plan.ContentLeft, HasLast = _topHas, LastFlowBottom = _topLast, LastFlow = _topLastFrag, LastFlowContentEnd = _topLastEnd });
        PlaceChild(0, c);
        _topHas = _af[0].HasLast;
        _topLast = _af[0].LastFlowBottom;
        _topLastFrag = _af[0].LastFlow;
        _topLastEnd = _af[0].LastFlowContentEnd;
        while (_asp > 1)
        {
            int top = _asp - 1;
            int next = _af[top].Next;
            if (next < 0)
            {
                FinishFrame(top);
                _asp--;
                continue;
            }

            _af[top].Next = _t.NextSiblingOf(next);
            PlaceChild(top, next);
        }
    }

    private void PushFrame(in AFrame f)
    {
        if (_asp == _af.Length)
        {
            Array.Resize(ref _af, _af.Length * 2);
        }

        _af[_asp++] = f;
    }

    private bool IsLeaf(int c, out Box box)
    {
        box = default;
        if ((FragmentKind)_t.KindOf(c) != FragmentKind.Box)
        {
            return true;
        }

        box = _boxes.Make(_t.BoxOf(c));
        if (AnchoredToFirstPage(box, c, _asp - 1))
        {
            // Placed whole on the page its offset falls on (see PlaceChild).
            return true;
        }

        // A box with size containment is monolithic even when empty, so a positioned one is never cut (CSS Containment 2 §3.1).
        if (IsAbsolute(box) && !IsMono(c, box) && !(box.Values.HasSizeContainment && _kind == FragmentationKind.Column) && SplitsHere(c, _asp - 1))
        {
            return false;
        }

        if (_kind == FragmentationKind.Column && (box.Flags & BoxTraits.OutOfFlow) != 0 && box.Values.Floating != FloatKind.None && !IsMono(c, box) && _asp > 0)
        {
            // CSS Break 3 section 5.1: a float taller than its fragmentainer is fragmented like a block; it is a leaf only while it
            // ends in the fragmentainer it starts in.
            AFrame p = _af[_asp - 1];
            Rect r = _t.BorderBoxOf(c);
            double top = p.SrcTop + r.Y;
            int kTop = FindK(top, p.KStart, p.KEnd, in p);
            if (AvoidInside(box.Values.BreakInside) && r.Height <= ColumnHeightOf(kTop) + Eps)
            {
                // A float that must not break and fits a whole fragmentainer is moved to the next one as a whole (Break 3 section 5.1).
                return true;
            }

            return FindKEnd(top + r.Height, p.KStart, p.KEnd, in p) <= kTop;
        }

        return (box.Flags & BoxTraits.OutOfFlow) != 0 || IsMono(c, box);
    }

    // The top of the first line box among the in-flow descendants that follow a marker, in the coordinates of the marker's parent
    // (whose top is parentTop). Gives up on boxes that don't fragment and after a fixed number of fragments, so it stays linear.
    private bool FirstLineTop(int first, double parentTop, out double top)
    {
        top = 0;
        int cur = first;
        double off = parentTop;
        int depth = 0;
        for (int steps = 0; cur >= 0 && steps < 64; steps++)
        {
            FragmentKind kind = (FragmentKind)_t.KindOf(cur);
            if (kind == FragmentKind.Line)
            {
                top = off + _t.BorderBoxOf(cur).Y;
                return true;
            }

            if (kind == FragmentKind.Box)
            {
                Box b = _boxes.Make(_t.BoxOf(cur));
                if ((b.Flags & (BoxTraits.OutOfFlow | BoxTraits.OutsideMarker)) == 0)
                {
                    if (IsMono(cur, b))
                    {
                        return false;
                    }

                    int child = _t.FirstChildOf(cur);
                    if (child >= 0)
                    {
                        off += _t.BorderBoxOf(cur).Y;
                        depth++;
                        cur = child;
                        continue;
                    }
                }
            }

            while (_t.NextSiblingOf(cur) < 0)
            {
                if (depth == 0)
                {
                    return false;
                }

                cur = _t.ParentOf(cur);
                off -= _t.BorderBoxOf(cur).Y;
                depth--;
            }

            cur = _t.NextSiblingOf(cur);
        }

        return false;
    }

    // Whether a monolithic box starts where this column does and is taller than it. Fillers are sorted by their top.
    private bool MonolithicOverflowAt(double start, double height)
    {
        int lo = 0, hi = _fn;
        while (lo < hi)
        {
            int mid = (lo + hi) >> 1;
            if (_fillers[mid].Top < start - Eps)
            {
                lo = mid + 1;
            }
            else
            {
                hi = mid;
            }
        }

        for (int i = lo; i < _fn && i < lo + 16 && _fillers[i].Top <= start + Eps; i++)
        {
            if (_fillers[i].Mono && !_fillers[i].Float && _fillers[i].Bottom - _fillers[i].Top > height + Eps)
            {
                return true;
            }
        }

        return false;
    }

    // Whether a monolithic box among the descendants starts at the offset, from the top of the box that holds first and its
    // siblings, and is taller than the column there (CSS Break 4 section 4.1). Only the boxes around that offset are asked, 256 at most.
    private bool HoldsMonolithicAt(int first, double at, double height)
    {
        int left = 256;
        for (int c = first; c >= 0 && --left > 0;)
        {
            Rect r = _t.BorderBoxOf(c);
            if (r.Y > at + Eps || r.Y + r.Height <= at + Eps || (FragmentKind)_t.KindOf(c) != FragmentKind.Box || _t.BoxOf(c) < 0)
            {
                c = _t.NextSiblingOf(c);
                continue;
            }

            Box box = _boxes.Make(_t.BoxOf(c));
            if (box.Values.Floating == FloatKind.None && r.Y >= at - Eps && r.Height > height + Eps && IsMono(c, box))
            {
                return true;
            }

            at -= r.Y;
            c = _t.FirstChildOf(c);
        }

        return false;
    }

    private int _reachBudget;

    // The lowest bottom edge, from the top of fragment c, of the absolutely positioned boxes in it. The nodes walked are shared by the
    // whole cut, so that nested boxes cannot make it quadratic.
    private double PositionedReach(int c)
    {
        double reach = 0, y = 0;
        int n = _t.FirstChildOf(c);
        while (n >= 0 && _reachBudget-- > 0)
        {
            Rect r = _t.BorderBoxOf(n);
            if ((FragmentKind)_t.KindOf(n) == FragmentKind.Box && _t.BoxOf(n) >= 0 && IsAbsolute(_boxes.Make(_t.BoxOf(n))))
            {
                reach = Math.Max(reach, y + r.Y + Math.Max(r.Height, _t.OverflowOf(n).Bottom));
            }

            int child = _t.FirstChildOf(n);
            if (child >= 0)
            {
                y += r.Y;
                n = child;
                continue;
            }

            while (_t.NextSiblingOf(n) < 0 && _t.ParentOf(n) != c)
            {
                n = _t.ParentOf(n);
                y -= _t.BorderBoxOf(n).Y;
            }

            n = _t.NextSiblingOf(n);
        }

        return reach;
    }

    private void PlaceChild(int pi, int c)
    {
        AFrame p = _af[pi];
        Rect r = _t.BorderBoxOf(c);
        bool leaf = IsLeaf(c, out Box box);
        if (_repeats.Count > 0 && !box.IsNull && box.Context == FormattingContext.TableCaption && p.Src >= 0)
        {
            // A caption is outside the grid: its pieces keep no room for a repeated footer.
            RepeatRoom(_boxes.Make(_t.BoxOf(p.Src)), out _, out double room, out _, out _);
            p.AccBottom -= room;
        }
        if (_fgN > 0 && !box.IsNull && IsAbsolute(box) && box.Values.Position == PositionKind.Absolute)
        {
            r = FollowGrowth(_t.ParentOf(c), box, r);
        }

        if (_bmUsed && !box.IsNull && IsAbsolute(box) && box.Values.Position == PositionKind.Absolute && StaticInBlockAxis(box)
            && !ParentIsFlexOrGrid(c))
        {
            // CSS Position 3 section 4.1: the static position follows the in-flow box before it, which a break may have moved.
            double moved = p.HasLast ? MovedBottom(p.LastFlow) : 0;
            if (moved != 0)
            {
                r = new Rect(r.X, r.Y + moved, r.Width, r.Height);
            }
        }

        double cTop = p.SrcTop + r.Y, cBot = cTop + r.Height;
        if (_liftUsed && p.Src >= 0 && !box.IsNull && IsAbsolute(box))
        {
            // A positioned box placed after the plan is measured from the block it was laid out in; a continuation of that block that a
            // spanner split off starts lower than the original did.
            double lifted = LiftShiftOf(p.Src);
            cTop -= lifted;
            cBot -= lifted;
        }

        if (!box.IsNull && (box.Flags & BoxTraits.OutOfFlow) == 0 && box.Kind != BoxKind.Marker)
        {
            _af[pi].LastFlowBottom = cBot;
            _af[pi].LastFlow = c;
            _af[pi].LastFlowContentEnd = WithoutTrailingFlexMargin(c, cBot);
            _af[pi].HasLast = true;
        }

        if (leaf)
        {
            if (!box.IsNull && box.Kind == BoxKind.Marker && (box.Flags & BoxTraits.OutsideMarker) != 0 && !double.IsNaN(p.LineTop) && p.LineTop > cTop)
            {
                // CSS Lists 3 §3: an outside marker sits beside the item's first line box, so it follows that line into the column it lands in.
                r = new Rect(r.X, r.Y + (p.LineTop - cTop), r.Width, r.Height);
                cTop = p.LineTop;
                cBot = cTop + r.Height;
            }

            if (_kind == FragmentationKind.Page && !box.IsNull && box.Values.Position == PositionKind.Fixed && box.Kind is BoxKind.Container or BoxKind.Replaced && !UnderFixedContainingBlock(pi))
            {
                PlaceFixed(pi, c, r, cTop);
                return;
            }

            int k = AfterConsumedBreak(PulledPastBreak(StaysAtColumnEnd(FindK(cTop, p.KStart, p.KEnd, in p), box, c, cTop, in p), box, c, in p), c, in p);
            bool pushedFloat = _kind == FragmentationKind.Column && !box.IsNull && (box.Flags & BoxTraits.OutOfFlow) != 0 && box.Values.Floating != FloatKind.None
                && AvoidInside(box.Values.BreakInside) && k < p.KEnd && FindKEnd(cBot, p.KStart, p.KEnd, in p) > k && cBot - cTop <= ColumnHeightOf(k) + Eps;
            if (pushedFloat)
            {
                k++;
                cTop = YsV(k, in p) + 0;
                cBot = cTop + r.Height;
            }

            double nominalStart = double.NaN;
            if (AnchoredToFirstPage(box, c, pi))
            {
                // CSS Position 3 §3.1: a box whose containing block is the initial containing block sits at its offset from the page
                // area of the first page, not at the strip offset the break shifts give it; with pages laid end to end at their full
                // size, the page that offset falls on is the one it is drawn on.
                double at = 0;
                int nk = p.KStart;
                for (; nk < p.KEnd; nk++)
                {
                    double size = ColumnHeightOf(nk);
                    if (cTop < at + size - Eps)
                    {
                        break;
                    }

                    at += size;
                }

                k = nk;
                nominalStart = at;
            }

            if (_kind == FragmentationKind.Page && !box.IsNull && box.Values.Floating != FloatKind.None && k > p.KStart)
            {
                k = PageOfFloat(box, cTop, cBot, k, _t.BorderBoxOf(_pieces[p.PiecesBase]).Width, in p);
            }

            int parentPiece = _pieces[p.PiecesBase + (k - p.KStart)];
            double colY = double.IsNaN(nominalStart) ? cTop - YsV(k, in p) + TV(k, in p) : cTop - nominalStart;
            double nestedXShift = 0;
            if (pi > 0 && _kind == FragmentationKind.Column && (FragmentKind)_t.KindOf(c) == FragmentKind.Column
                && cTop >= YsV(p.KEnd, in p) + _rH - TV(p.KEnd, in p) - Eps && FindK(cTop, _af[0].KStart, _af[0].KEnd, in p) is int later && later > p.KEnd)
            {
                // CSS Break 3 section 5.1: rows of a nested container's columns that its positioned content adds past its end continue in
                // the outer columns that follow.
                k = later;
                parentPiece = AncestorPiece(pi, k, out double fromAncestor, out _);
                nestedXShift = fromAncestor - p.XShift;
                colY = cTop - YsV(k, in p) + TV(k, in p);
            }

            // CSS Break 3 section 5.1: a positioned box that cannot be cut and starts above its containing block's first piece lies in
            // the fragmentainer that holds its start, which may be an earlier one than any its containing block reaches.
            if (_kind == FragmentationKind.Column && !_rNest && !_rPlan.Wrap && pi > 0 && k == p.KStart && r.Y < 0 && !box.IsNull && IsAbsolute(box)
                && box.Values.Position == PositionKind.Absolute && HasTopOffset(box) && (IsMono(c, box) || box.Values.HasSizeContainment)
                && FindK(cTop, _af[0].KStart, _af[0].KEnd) is int earlier && earlier < p.KStart)
            {
                k = earlier;
                parentPiece = AncestorPiece(pi, k, out double fromAncestor, out _);
                nestedXShift = fromAncestor - p.XShift;
                colY = cTop - YsV(k, in p) + TV(k, in p);
            }

            // CSS Position 3 §4.1 / Break 3 §5.1: an absolutely positioned box whose containing block is the fragmented container
            // itself and whose offset is not given is positioned where it would sit in the flow: after the previous in-flow sibling,
            // which is in the fragmentainer where that sibling ends, even when the next content was pushed to a later one.
            bool staticAbs = p.HasLast && !box.IsNull && IsAbsolute(box) && box.Values.Position == PositionKind.Absolute
                && !ParentIsFlexOrGrid(c) && !SplitsHere(c, pi);
            if (staticAbs && StaticInBlockAxis(box))
            {
                k = FindKEnd(p.LastFlowBottom, p.KStart, p.KEnd, in p);
                parentPiece = _pieces[p.PiecesBase + (k - p.KStart)];
                colY = cTop - YsV(k, in p) + TV(k, in p);
            }

            bool physical = PhysicalAbsolute(box, c, pi) && ((_rH >= 1 && _rH < 1e29) || (_rPlan.Wrap && _rPlan.PerRow > 0 && _rH >= 0 && _rH < 1e29 && _rH + _rPlan.RowGap >= 1));
            // How far a box that hangs from an ancestor piece, not its parent's, lies from where its parent would have held it; and
            // whether its inline offset is measured from its column, which a box deeper than the column's own children must be told.
            double pastParent = 0;
            bool fromColumn = false;
            if (physical)
            {
                // Multicol 1 section 7 / Break 3 section 5.1: a box positioned against the multicol container itself with an explicit
                // offset sits where that offset says in the container, whichever way the columns were cut, so the column is the one
                // that physically lies at that distance from the top of the row (the columns are all _rH high).
                double rowStart = _pYs[_rFk];
                int pk = _rH >= 1 ? (int)Math.Clamp(Math.Floor((cTop - rowStart + Eps) / _rH), 0, _rCount - 1) : 0;
                k = Math.Clamp(pk, p.KStart, p.KEnd);
                colY = cTop - rowStart - (k * _rH);
                if (_rPlan.Wrap && _rPlan.PerRow > 0)
                {
                    // Multicol 2 section 4.4: the rows of columns are a row gap apart, so the offset is measured against the row it falls
                    // in (or the gap below it), and the box hangs from that row's first column.
                    double period = _rH + _rPlan.RowGap;
                    double off = cTop - rowStart;
                    double firstSlot = _rFirstH > 0 ? _rFirstH : _rH;
                    int row = off + Eps >= firstSlot + _rPlan.RowGap ? 1 + (int)Math.Clamp(Math.Floor((off - firstSlot - _rPlan.RowGap + Eps) / period), 0, _rCount) : 0;
                    row = Math.Min(row, (_rCount - 1) / _rPlan.PerRow);
                    k = Math.Clamp(row * _rPlan.PerRow, p.KStart, p.KEnd);
                    colY = off - WrapRowOffset(in _rRec, row, _rPlan.RowGap);
                }

                if (staticAbs && box.Values.Left.Kind == LengthKind.Auto && box.Values.Right.Kind == LengthKind.Auto)
                {
                    // The inline position is the static one: the column the box would have been in.
                    k = FindKEnd(p.LastFlowContentEnd, p.KStart, p.KEnd, in p);
                }

                if (_rPlan.Balanced && !_rPlan.Wrap && box.Values.Top.Kind == LengthKind.Auto && box.Values.Bottom.Kind != LengthKind.Auto && !HasTopOffset(box) && cTop - rowStart >= _rH - Eps)
                {
                    // Balanced columns can end above the container's bottom edge. A box measured up from that edge and lying wholly
                    // below the columns is not cut by them: it hangs below the first one.
                    k = p.KStart;
                    colY = cTop - rowStart;
                }

                // The column that lies there may be one the box's parent has no piece in: then the box hangs from the nearest ancestor
                // that has one.
                int lies = !_rPlan.Wrap && pi > 0 && _rH >= 1 ? (int)Math.Clamp(Math.Floor((cTop - rowStart + Eps) / _rH), _af[0].KStart, _af[0].KEnd) : k;
                bool againstColumns = pi > 0 && (HasTopOffset(box) || HasInlineOffset(box)) && AgainstColumns(box);
                if (againstColumns && HasTopOffset(box) && (lies < p.KStart || lies > p.KEnd))
                {
                    colY = cTop - rowStart - (lies * _rH);
                    k = lies;
                    parentPiece = AncestorPiece(pi, k, out double xOff, out _);
                    pastParent = parentPiece == _pieces[_af[0].PiecesBase + (k - _af[0].KStart)] ? xOff - _af[0].XShift : xOff;
                    fromColumn = true;
                }
                else
                {
                    parentPiece = _pieces[p.PiecesBase + (k - p.KStart)];
                    fromColumn = againstColumns;
                }
            }

            if (PositionedOutside(box, c, pi))
            {
                // CSS Break 3 section 5.1: a box whose containing block lies outside the multi-column container is not part of its
                // fragmented flow. An axis with an offset keeps the place layout gave it; a static one follows the column.
                if (HasTopOffset(box) || box.Values.Bottom.Kind != LengthKind.Auto)
                {
                    k = staticAbs && !HasInlineOffset(box) ? FindKEnd(p.LastFlowContentEnd, p.KStart, p.KEnd, in p) : p.KStart;
                    parentPiece = _pieces[p.PiecesBase + (k - p.KStart)];
                    colY = cTop - YsV(p.KStart, in p) + TV(p.KStart, in p);
                }

                physical = true;
            }

            // Multicol 1 section 6: spanners split the columns into rows that do not follow one another down the strip. A box with
            // offsets in both axes against the container is placed by the container alone, so it stays there.
            if (pi == 0 && (_rPlan.SpanCount > 0 || cBot <= Eps) && _rootHoldsAbsolutes && !box.IsNull && IsAbsolute(box) && box.Values.Position == PositionKind.Absolute
                && (HasTopOffset(box) || HasBottomOffset(box)) && HasInlineOffset(box))
            {
                _t.SetBorderBox(new Fragment(_t, c), r);
                _t.AppendChild(_t.ParentOf(parentPiece), c);
                SetIndexSubtree(c, _rColBase + k);
                return;
            }

            double newY = colY - _pcTop[parentPiece];
            double newX = r.X + p.XShift + nestedXShift;
            if (physical && HasInlineOffset(box))
            {
                // The offset is measured from the container's edge, so inside a column it is taken from that column's own left edge.
                newX = fromColumn ? r.X + pastParent - _t.BorderBoxOf(_pieces[_af[0].PiecesBase + (k - _af[0].KStart)]).X : r.X - _t.BorderBoxOf(parentPiece).X;
            }

            var nr = new Rect(newX, newY, r.Width, r.Height);
            if (_rNest && pi == 0 && IsAbsolute(box) && !SplitsHere(c, pi))
            {
                // A nested container that is itself the containing block: its columns do not cut the box, the outer columns do
                // (CSS Multicol 1 section 2 and Break 3 section 5.1), so it stays a child of the container, where the outer cut finds it.
                Rect piece = _t.BorderBoxOf(parentPiece);
                var onRoot = new Rect(piece.X + nr.X, piece.Y + nr.Y, nr.Width, nr.Height);
                _t.SetBorderBox(new Fragment(_t, c), onRoot);
                _t.AppendChild(_t.ParentOf(parentPiece), c);
                SetIndexSubtree(c, _rColBase + k);
                return;
            }

            _t.SetBorderBox(new Fragment(_t, c), nr);
            _t.AppendChild(parentPiece, c);
            bool nestedColumn = (FragmentKind)_t.KindOf(c) == FragmentKind.Column;
            if (!nestedColumn)
            {
                SetIndexSubtree(c, _rColBase + k);
            }

            // A column of a nested container keeps the container's own column numbers and reports the overflow its own pass collected.
            Rect ov = nestedColumn ? new Rect(_accL[c], _accT[c], _accR[c] - _accL[c], _accB[c] - _accT[c]) : _t.OverflowOf(c);
            if (!box.IsNull)
            {
                ref readonly ComputedValues v = ref box.Values;
                if (v.ContainsOverflow && box.Index != _viewportSource)
                {
                    ov = new Rect(0, 0, r.Width, r.Height);
                }

                if (v.OverflowX != OverflowKind.Visible && box.Index != _viewportSource)
                {
                    ov = new Rect(0, ov.Y, r.Width, ov.Height);
                }

                if (v.OverflowY != OverflowKind.Visible && box.Index != _viewportSource)
                {
                    ov = new Rect(ov.X, 0, ov.Width, r.Height);
                }
            }

            Contribute(parentPiece, nr, ov);
            bool tallLine = _kind == FragmentationKind.Page && (FragmentKind)_t.KindOf(c) == FragmentKind.Line && cBot - cTop > _rH + Eps;
            if (tallLine || (_kind == FragmentationKind.Page && !box.IsNull && box.Kind != BoxKind.Marker && ((box.Flags & BoxTraits.OutOfFlow) == 0 || box.Values.Floating != FloatKind.None || IsAbsolute(box)) && cBot > cTop + Eps
                && !(box.Values.Floating != FloatKind.None && cBot - YsV(k, in p) <= _rH + Eps)))
            {
                ContinueMonolithic(pi, c, in box, r, cBot, k);
            }

            return;
        }

        bool oof = IsAbsolute(box) && SplitsHere(c, pi);
        int rs = oof ? _af[0].KStart : p.KStart, re = oof ? _af[0].KEnd : p.KEnd;
        AFrame rangeFrame = oof ? default : p;
        int kS = AfterConsumedBreak(PulledPastBreak(StaysAtColumnEnd(FindK(cTop, rs, re, in rangeFrame), box, c, cTop, in p), box, c, in p), c, in p);
        if (oof && r.Y < 0 && kS < p.KStart && !p.Oof && _t.FirstChildOf(c) is int text and >= 0 && (FragmentKind)_t.KindOf(text) == FragmentKind.Line
            && cTop + _t.BorderBoxOf(text).Bottom > YsV(p.KStart, in rangeFrame) + Eps && Math.Abs(YsV(p.KStart, in rangeFrame) - p.SrcTop) <= Eps)
        {
            // The box reaches above a containing block which a break put at the top of a fragmentainer, and its first line does not
            // fit before that break: a line is not cut (Break 3 section 4.1), so the box starts at the top with its containing block.
            kS = p.KStart;
            double at = YsV(kS, in rangeFrame);
            cBot += at - cTop;
            cTop = at;
        }

        bool staticMoved = false;
        if (oof && p.HasLast && box.Values.Position == PositionKind.Absolute && StaticInBlockAxis(box)
            && !ParentIsFlexOrGrid(c) && cTop >= p.LastFlowBottom - Eps)
        {
            // CSS Position 3 section 4.1 with Break 3 section 5.1: a box with no block offset sits where it would in the flow, after
            // the previous in-flow sibling, so a break before the next sibling does not take it along.
            int kStatic = FindKEnd(p.LastFlowBottom, rs, re, in rangeFrame);
            if (kStatic < kS)
            {
                kS = kStatic;
                // The box lies in the fragmentainer it is placed in, as far as that one reaches; only a forced break cuts the flow there.
                staticMoved = true;
            }
        }

        double reachBot = cBot;
        if (_floatReach.Count > 0 && !oof && _floatReach.TryGetValue(c, out double floatReach))
        {
            reachBot = Math.Max(cBot, floatReach);
        }

        if (_consumedReach.TryGetValue(c, out double consumedReach) && !oof)
        {
            reachBot = Math.Max(reachBot, consumedReach);
        }

        if (_kind == FragmentationKind.Column && !oof && box.Values.OverflowX != OverflowKind.Visible && !ClipsBlockOverflow(box))
        {
            // CSS Overflow 3 section 3: a box that clips one axis keeps clipping what overflows it on the other, in the fragmentainers
            // that overflow reaches, so it has a (possibly empty) fragment in each of them for its descendants to hang from.
            reachBot = Math.Max(reachBot, cTop + _t.OverflowOf(c).Bottom);
        }

        int kE = Math.Max(kS, FindKEnd(reachBot, rs, re, in rangeFrame));
        bool staticFits = staticMoved && _rH >= 1 && _rH < 1e29 && cBot - YsV(kS, in rangeFrame) <= _rH + Eps;
        if (staticFits)
        {
            kE = kS;
        }
        else if (oof && kE > kS && _kind == FragmentationKind.Page && box.Values.Position == PositionKind.Absolute && !ParentIsFlexOrGrid(c) && !HasPositionedAncestor(pi)
            && _rH >= 1 && _rH < 1e29 && cBot - YsV(kS, in rangeFrame) <= _rH + Eps)
        {
            // CSS Position 3 section 3.1: with the initial containing block as its containing block, a box is placed against the first
            // page. A forced break before content that follows it shortens the page in the strip, but the box still lies inside the
            // page it starts on when its own height fits what is left of that page.
            kE = kS;
            staticFits = true;
        }
        else if (oof && kE > kS && _kind == FragmentationKind.Column && _repeats.Count > 0 && _rH >= 1 && _rH < 1e29 && cBot - YsV(kS, in rangeFrame) <= _rH + Eps)
        {
            // CSS Tables 3 section 6.2: a repeated header or footer takes its room from the rows. A positioned box is no row: it is cut
            // only where the column itself ends.
            kE = kS;
            staticFits = true;
        }

        if (oof)
        {
            int kOv = kE;
            if (!ClipsBlockOverflow(box) && !staticFits)
            {
                kOv = Math.Max(kE, FindKEnd(cTop + Math.Max(r.Height, _t.OverflowOf(c).Bottom), rs, re));
            }

            int seen = LastUnclipped(pi, in box);
            kS = Math.Min(kS, seen);
            kE = Math.Min(kE, seen);
            kOv = Math.Min(kOv, seen);
            PlaceOutOfFlow(pi, c, in box, r, cTop, cBot, kS, kE, kOv, default);
            return;
        }

        if (pi > 0 && box.Level == BoxLevel.Block)
        {
            // A box that overflows a fixed-height parent is cut by the pages it reaches, which the parent has no piece on: its pieces
            // hang from the nearest ancestor that has one (CSS Break 3 §5.1, overflow after a fixed-height box continues on the next page).
            int a0 = _af[0].KStart, a1 = _af[0].KEnd;
            int kS2 = FindK(cTop, a0, a1, in p);
            int kE2 = Math.Max(kS2, FindKEnd(cBot, a0, a1, in p));
            // Where the parent's last fragmentainer physically ends: a break chosen early (before a box that must not split) leaves
            // room below it that overflowing content still occupies there.
            double physicalEnd = YsV(p.KEnd, in p) + _rH - TV(p.KEnd, in p);
            if (kE2 > p.KEnd && (cBot > physicalEnd + Eps || kS2 > p.KEnd))
            {
                var pv = default(AFrame);
                // A box that must stay whole and does not fit there goes on to the next column instead.
                if (_kind == FragmentationKind.Column && _rH >= 1 && _rH < 1e29 && physicalEnd > YeV(p.KEnd, in p) + Eps && cTop < _trailingFrom - Eps
                    && !(cBot > physicalEnd + Eps && cBot - cTop <= _rH + Eps && !box.IsNull && AvoidInside(box.Values.BreakInside)))
                {
                    // Break 3 section 5.1 and Multicol 1 section 5: when a break was taken early (before a box that must not split), what
                    // overflows the parent continues in the column's own physical space, and then in the columns that follow it.
                    pv.PvOn = true;
                    pv.PvK = p.KEnd;
                    pv.PvY = physicalEnd;
                    kS2 = FindK(cTop, a0, a1, in pv);
                    kE2 = Math.Max(kS2, FindKEnd(cBot, a0, a1, in pv));
                }

                // A clipping ancestor with no piece that far hides all of it there, so it stays where that ancestor can clip it.
                int seen = LastUnclipped(pi, in box);
                kS2 = Math.Min(kS2, seen);
                kE2 = Math.Min(kE2, seen);
                if (kE2 > p.KEnd)
                {
                    PlaceOutOfFlow(pi, c, in box, r, cTop, cBot, kS2, kE2, kE2, in pv);
                    return;
                }
            }
        }

        // CSS Fragmentation 3 section 5.1: positioned content reaches columns that the box holding it does not. A box that draws its content
        // as a group (opacity, transform, filter) has an empty fragment in each of them, so that the content there is still part of it.
        // A box whose floats or clipped overflow reach further than the box itself has a fragment there to hold them, but the box ends where
        // its own height does (CSS 2 section 10.6.3: floats do not count towards a block's height).
        int kBox = reachBot > cBot && !staticFits ? Math.Min(kE, Math.Max(kS, FindKEnd(cBot, rs, re, in rangeFrame))) : kE;
        if (_kind == FragmentationKind.Column && !box.IsNull && (box.Values.Opacity < 1 || box.Values.CreatesTransformContext || box.Values.CreatesFilterContainingBlock)
            && Math.Max(PositionedReach(c), _t.OverflowOf(c).Bottom) is var reach && reach > r.Height + Eps)
        {
            kE = Math.Max(kE, FindKEnd(cTop + reach, p.KStart, p.KEnd, in p));
        }

        int count = kE - kS + 1;
        if (count > 1 && _pieceBudget < count)
        {
            // The piece budget is spent: keep the rest of this box in the fragmentainer where it starts.
            _pieceLimitHit = true;
            kE = kBox = kS;
            count = 1;
        }

        _pieceBudget -= count - 1;
        if (_plTop + count > _pieces.Length)
        {
            Array.Resize(ref _pieces, Math.Max(_plTop + count, _pieces.Length * 2));
        }

        int pbase = _plTop;
        _plTop += count;
        Insets border = _t.BorderOf(c), pad = _t.PaddingOf(c);
        bool clone = box.Values.BoxDecorationBreak == BoxDecorationBreakKind.Clone;
        double itemLineTop = double.NaN;
        if ((box.Flags & BoxTraits.ListItem) != 0 && FirstLineTop(_t.FirstChildOf(c), cTop, out double ilt))
        {
            itemLineTop = ilt;
        }

        // CSS Tables 3 §2: the captions of a table belong to its wrapper, so the table's own border and padding start where its top captions
        // end and stop where its bottom captions begin; the pieces that hold those places carry them.
        int topPiece = 0, bottomPiece = kBox - kS;
        bool bordersAtTopOfPiece = true;
        if (!clone && kBox > kS && GridSpanOfCaptions(c, r.Height, out double gridStart, out double gridEnd))
        {
            int kTop = Math.Clamp(FindK(cTop + gridStart, kS, kE, in p), kS, kE);
            int kBot = Math.Clamp(FindKEnd(cTop + gridEnd, kS, kE, in p), kS, kE);
            topPiece = kTop - kS;
            bottomPiece = Math.Max(topPiece, kBot - kS);
            bordersAtTopOfPiece = gridStart <= 0 || cTop + gridStart <= YsV(kTop, in p) + Eps;
        }

        // What a table holds starts below the room for its repeated header and ends above the room for its repeated footer on the pages
        // that repeat them (CSS Tables 3 §9.1), so a row cut by the break has no piece in that room.
        RepeatRoom(box, out double headerRoom, out double footerRoom, out double rowsTop, out double rowsBottom);

        int firstChild = _t.DetachChildren(c);
        int prev = c;
        for (int j = 0; j < count; j++)
        {
            int k = kS + j;
            int parentPiece = _pieces[p.PiecesBase + (k - p.KStart)];
            double topCol = j == 0 ? cTop - YsV(k, in p) + TV(k, in p) : _pcContent[parentPiece];
            if (j == 0 && topCol < TV(k, in p) - Eps && !box.IsNull && box.Level == BoxLevel.Block && _t.BorderBoxOf(c).Height > Eps
                && BlockMargin(box.Values.MarginTop, 0) >= 0 && (box.Values.Ext.TextBoxTrim & 3) == 0 && cBot > YsV(k, in p) + Eps)
            {
                // Break 3 section 5.2: the margin at an unforced break is truncated. When that margin belongs to a descendant (a table
                // caption's margin lies inside the table's wrapper), the boxes that hold it start where the fragmentainer does, not above it.
                topCol = TV(k, in p);
            }

            double botCol = k > kBox ? topCol : k == kBox ? cBot - YsV(k, in p) + TV(k, in p) : FillHeight(k, in p) - p.AccBottom;
            if (k < kBox && p.AccBottom > 0 && FilledByOverflow(k, p.AccBottom, in p))
            {
                // A page cut at its full height by monolithic overflow has no room kept for repeated footers: they are drawn over it.
                botCol = FillHeight(k, in p);
            }

            if (k < kBox && _kind == FragmentationKind.Column)
            {
                // CSS Break 4 section 4.1: monolithic content that runs past the column's end takes the fragments of the boxes
                // around it with it, as far as they reach.
                double cutAt = YeV(k, in p) - YsV(k, in p) + TV(k, in p);
                if (cutAt > ColumnHeightOf(k) + Eps
                    && (MonolithicOverflowAt(YsV(k, in p), ColumnHeightOf(k)) || HoldsMonolithicAt(firstChild, YsV(k, in p) - cTop, ColumnHeightOf(k))))
                {
                    botCol = Math.Max(botCol, Math.Min(cutAt, cBot - YsV(k, in p) + TV(k, in p)) - p.AccBottom);
                }
            }

            double runsTo = botCol;
            // A subgrid of its rows ends where the rows of the grid that owns them do, which its own items do not tell: it runs to the break.
            if (k != kE && !clone && box.Context == FormattingContext.Grid && !box.Values.GridTemplateRows.IsSubgrid && _kind == FragmentationKind.Column
                && GridBreakBottom(c, firstChild, cTop, YeV(k, in p), out double rowsEnd))
            {
                // CSS Grid 2 §12: a grid container broken between rows ends with the last row before the break; the space the pushed row
                // leaves below it is not part of the fragment.
                botCol = Math.Min(botCol, rowsEnd - YsV(k, in p) + TV(k, in p) - p.AccBottom);
            }

            else if (k != kE && !clone && _kind == FragmentationKind.Column && box.Context is FormattingContext.Block or FormattingContext.FlowRoot or FormattingContext.Grid
                && border.Bottom + pad.Bottom > Eps && Math.Abs(cBot - border.Bottom - pad.Bottom - YeV(k, in p)) <= Eps)
            {
                // The break fell before the bottom padding and border, at the content's end, so the piece ends there too.
                botCol = Math.Min(botCol, YeV(k, in p) - YsV(k, in p) + TV(k, in p) - p.AccBottom);
            }

            if (_gridCut.Length < count)
            {
                Array.Resize(ref _gridCut, Math.Max(count, _gridCut.Length * 2));
            }

            // The gap decorations of the piece still run to the break (CSS Gaps 1 section 3), though the box ends with its last row.
            _gridCut[j] = Math.Max(0, runsTo - botCol);

            double h = Math.Max(0, botCol - topCol);
            bool first = j == 0;
            // Monolithic overflow that fills a page leaves no room for cloned borders on either side of that page break.
            double cloned = p.AccBottom + border.Bottom + pad.Bottom;
            bool hasTop = j == topPiece || (clone && !(j > 0 && FilledByOverflow(k - 1, cloned, in p)));
            bool hasBottom = j == bottomPiece || (clone && !(k < kE && FilledByOverflow(k, cloned, in p)));
            var b2 = new Insets(hasTop ? border.Top : 0, border.Right, hasBottom ? border.Bottom : 0, border.Left);
            var p2 = new Insets(hasTop ? pad.Top : 0, pad.Right, hasBottom ? pad.Bottom : 0, pad.Left);
            var rect = new Rect(r.X + p.XShift, topCol - _pcTop[parentPiece], r.Width, h);
            int piece;
            if (first)
            {
                piece = c;
            }
            else
            {
                piece = _t.NewPiece(c, prev, rect);
                EnsureFragments(_t.Count + 16);
            }

            _t.SetRaw(piece, rect, b2, p2);
            _t.AppendChild(parentPiece, piece);
            _t.SetFragmentainer(piece, _rColBase + k);
            _pcTop[piece] = topCol;
            double contentTop = topCol + (hasTop && bordersAtTopOfPiece ? b2.Top + p2.Top : 0);
            if (j > 0 && headerRoom > 0 && YsV(k, in p) > cTop + rowsTop + Eps && YsV(k, in p) < cTop + rowsBottom - Eps)
            {
                // Never below where the content of this fragmentainer begins.
                contentTop = Math.Max(contentTop, Math.Min(contentTop + headerRoom, TV(k, in p)));
            }

            _pcContent[piece] = contentTop;
            _accL[piece] = 0;
            _accT[piece] = 0;
            _accR[piece] = r.Width;
            _accB[piece] = h;
            _pieces[pbase + j] = piece;
            prev = piece;
        }

        if (count > 1 && !clone)
        {
            MarkBlockPieces(pbase, count);
        }

        SplitGapRules(c, firstChild, pbase, count, kS, kE, cTop, cBot, in p);

        PushFrame(new AFrame
        {
            Src = c,
            Next = firstChild,
            LineTop = itemLineTop,
            KStart = kS,
            KEnd = kE,
            PiecesBase = pbase,
            SrcTop = cTop,
            XShift = 0,
            AccBottom = p.AccBottom + footerRoom + (clone ? border.Bottom + pad.Bottom : 0),
            BoxX = r.X,
            PvOn = p.PvOn,
            PvK = p.PvK,
            PvY = p.PvY,
        });
    }

    // Whether page k was cut at its full height although room at its end was to be kept, which only monolithic overflow does.
    private bool FilledByOverflow(int k, double kept, in AFrame f) =>
        _kind == FragmentationKind.Page && kept > 0 && YeV(k, in f) - YsV(k, in f) + TV(k, in f) > ColumnHeightOf(k) - kept + Eps;

    private void RepeatRoom(Box box, out double header, out double footer, out double gridTop, out double gridBottom)
    {
        header = footer = gridTop = gridBottom = 0;
        if (box.IsNull || box.Context != FormattingContext.Table)
        {
            return;
        }

        foreach (RepeatRecord rec in _repeats)
        {
            if (rec.Box == box.Index)
            {
                header = rec.HeaderReserve;
                footer = rec.FooterReserve;
                gridTop = rec.GridTop;
                gridBottom = rec.GridBottom;
                return;
            }
        }
    }

    // The block-axis span, from the top of a table box's border box, of the table's own box between its top and bottom captions
    // (the caption-side:top captions end at gridStart, the caption-side:bottom ones begin at gridEnd). False when it has no captions.
    private bool GridSpanOfCaptions(int c, double height, out double gridStart, out double gridEnd)
    {
        gridStart = 0;
        gridEnd = height;
        bool any = false;
        for (int ch = _t.FirstChildOf(c); ch >= 0; ch = _t.NextSiblingOf(ch))
        {
            if ((FragmentKind)_t.KindOf(ch) != FragmentKind.Box || _boxes.Make(_t.BoxOf(ch)).Context != FormattingContext.TableCaption)
            {
                continue;
            }

            Rect cb = _t.BorderBoxOf(ch);
            any = true;
            if (cb.Y + (cb.Height / 2) < height / 2)
            {
                gridStart = Math.Max(gridStart, cb.Y + cb.Height);
            }
            else
            {
                gridEnd = Math.Min(gridEnd, cb.Y);
            }
        }

        return any;
    }

    // An absolutely positioned box is cut by the fragmentainers only when its containing block is a box inside the container being
    // fragmented. A containing block that is the container itself or lies outside it is cut by that outer context, and the strip's
    // coordinates mean nothing there.
    private bool SplitsHere(int c, int pi)
    {
        // An unfolded flex or grid container has moved its items, so the strip does not say where a box placed by its static position
        // lies and it is not cut; in a flex container left as it was laid out it is cut like any positioned box (CSS Break 3 section
        // 5.1). In a grid it stays whole while a column can hold it.
        if (ParentIsFlexOrGrid(c) && !HasBlockOffset(c) && (ParentUnfolded(c) || !(_rH >= 1) || (_t.BorderBoxOf(c).Height <= _rH + Eps && ParentIsGrid(c))))
        {
            return false;
        }

        if (_kind == FragmentationKind.Page)
        {
            // Pages are the whole fragmentation context: the initial containing block is cut by them like any other box.
            return _boxes.Make(_t.BoxOf(c)).Values.Position != PositionKind.Fixed;
        }

        if (InFilteredSplitInline(_boxes.Make(_t.BoxOf(c))))
        {
            return true;
        }

        // CSS2 §10.1 item 4: a positioned inline box around the box is its containing block, and that box is inside the container.
        for (Box ib = _boxes.Make(_t.BoxOf(c)).Parent; !ib.IsNull && ib.Kind == BoxKind.Inline; ib = ib.Parent)
        {
            if (ib.Values.Position != PositionKind.Static || ib.Values.CreatesTransformContext || ib.Values.CreatesFilterContainingBlock)
            {
                return true;
            }
        }

        if (HeldByViewport(_boxes.Make(_t.BoxOf(c))))
        {
            return false;
        }

        for (int fi = pi; fi >= 1; fi--)
        {
            if (_af[fi].Src < 0)
            {
                continue;
            }

            Box a = _boxes.Make(_t.BoxOf(_af[fi].Src));
            if (a.Values.Position != PositionKind.Static || a.Values.WillChangePosition || a.Values.CreatesTransformContext || a.Values.CreatesFilterContainingBlock)
            {
                return true;
            }
        }

        return false;
    }

    // CSS Position 3 section 2.1: a fixed box that no ancestor contains is held by the viewport, outside the columns, so a positioned
    // box around it that the columns cut does not cut it. The nearest 256 ancestors are asked; past them it counts as contained.
    private static bool HeldByViewport(Box box)
    {
        if (box.Values.Position != PositionKind.Fixed)
        {
            return false;
        }

        int left = 256;
        for (Box a = box.Parent; !a.IsNull; a = a.Parent)
        {
            ref readonly ComputedValues v = ref a.Values;
            if (v.CreatesTransformContext || v.CreatesFilterContainingBlock || v.CreatesFilterContainingBlockOnInline || v.HasLayoutOrPaintContainment || --left < 0)
            {
                return false;
            }
        }

        return true;
    }

    // The root of a vertical flow is cut along its block axis, which the box's physical insets reach from either side, so an absolutely
    // positioned box whose containing block is the initial containing block is not carried along by breaks in the flow.
    private bool AnchoredToFirstPage(Box box, int c, int pi)
    {
        if (_kind != FragmentationKind.Page || box.IsNull || !IsAbsolute(box) || ParentIsFlexOrGrid(c) || HasPositionedAncestor(pi))
        {
            return false;
        }

        Rect r = _t.BorderBoxOf(c);
        return SitsOnEndToEndPages(box, _af[pi].SrcTop + r.Y, r.Height);
    }

    // Whether an absolutely positioned box of the initial containing block is placed by its offset on pages laid end to end at their
    // full height, whole. In a vertical root every such box is. Otherwise it is one that could not be fragmented differently by it: a
    // box with size containment and an offset, or a box placed from the bottom that lies within one of those pages; and no box that
    // holds a fixed one, which has to be found to be repeated.
    private bool SitsOnEndToEndPages(Box box, double top, double height)
    {
        if (box.Values.Position != PositionKind.Absolute)
        {
            return false;
        }

        if (BlockEndOffsets)
        {
            return true;
        }

        bool fromTop = HasTopOffset(box);
        if (box.Values.HasSizeContainment ? !fromTop && !HasBottomOffset(box)
            : fromTop || !HasBottomOffset(box) || !(_avoidLimit >= 1 && _avoidLimit < 1e29) || Math.Floor((top + Eps) / _avoidLimit) != Math.Floor((top + height - Eps) / _avoidLimit))
        {
            return false;
        }

        return !MayHoldFixed(box);
    }

    // Looks at a bounded number of descendants; a larger subtree counts as holding one.
    private static bool MayHoldFixed(Box box)
    {
        int left = 64;
        for (Box c = box.FirstChild; !c.IsNull;)
        {
            if (c.Values.Position == PositionKind.Fixed || --left < 0)
            {
                return true;
            }

            Box next = c.FirstChild;
            for (Box up = c; next.IsNull && up.Index != box.Index; up = up.Parent)
            {
                next = up.NextSibling;
            }

            c = next;
        }

        return false;
    }

    private bool HasPositionedAncestor(int pi)
    {
        for (int fi = pi; fi >= 1; fi--)
        {
            if (_af[fi].Src < 0)
            {
                continue;
            }

            Box a = _boxes.Make(_t.BoxOf(_af[fi].Src));
            if (a.Values.Position != PositionKind.Static || a.Values.WillChangePosition || a.Values.CreatesTransformContext || a.Values.CreatesFilterContainingBlock)
            {
                return true;
            }
        }

        return false;
    }

    // An absolutely positioned box with an inset in the block axis sits at a fixed offset from its containing block, so unlike one
    // placed by its static position it does not depend on how a flex or grid parent fragments its items.
    private bool HasBlockOffset(int c)
    {
        Box b = _boxes.Make(_t.BoxOf(c));
        return IsAbsolute(b) && b.Values.Position == PositionKind.Absolute && (HasTopOffset(b) || HasBottomOffset(b));
    }

    // A flex or grid container the cut left as it was laid out has its positioned children where the strip has them, so they are cut like
    // any others; only in an unfolded one do they stay whole. (The block flow's static-position rules never apply in either.)
    private bool ParentUnfolded(int c) => ParentIsFlexOrGrid(c) && FlexUnfolded(_t.ParentOf(c), out _);

    // Static positions inside flex and grid containers depend on how the container fragments its items, which the strip cut does not
    // model; those boxes stay whole in the fragmentainer where they start.
    // CSS Break 3 section 5.2: the margin after a forced break is kept, a negative one too, so the box can start above the top of the
    // fragmentainer the break moved it to and still belong to it.
    private int AfterConsumedBreak(int k, int c, in AFrame p) =>
        _consumed.TryGetValue(c, out double at) ? Math.Max(k, FindK(at, p.KStart, p.KEnd, in p)) : k;

    // Break 3 section 3: a break between two siblings falls between their boxes, so a later sibling that a negative margin pulls back
    // over that break still belongs to the fragmentainer after it, above its top edge.
    private int PulledPastBreak(int k, Box box, int c, in AFrame p)
    {
        if (_kind != FragmentationKind.Column || !p.HasLast || box.IsNull || box.Level != BoxLevel.Block || (box.Flags & BoxTraits.OutOfFlow) != 0
            || BlockMargin(box.Values.MarginTop, 0) >= 0 || ParentIsFlexOrGrid(c))
        {
            return k;
        }

        return Math.Max(k, FindKEnd(p.LastFlowBottom, p.KStart, p.KEnd, in p));
    }

    // A box with no height that cannot break, but has content reaching out of it, fits at the very end of the column its previous
    // sibling fills; the break falls after it (CSS Break 3 section 4.1), so its content hangs below that column.
    private int StaysAtColumnEnd(int k, Box box, int c, double cTop, in AFrame p)
    {
        if (_kind != FragmentationKind.Column || !p.HasLast || box.IsNull || box.Level != BoxLevel.Block || (box.Flags & BoxTraits.OutOfFlow) != 0
            || !box.Values.HasSizeContainment || _t.BorderBoxOf(c).Height > Eps || _t.OverflowOf(c).Bottom <= Eps || p.LastFlowBottom < cTop - Eps
            || (Map(box.Values.BreakBefore) & ForcedMask) != 0)
        {
            return k;
        }

        int before = FindKEnd(cTop, p.KStart, p.KEnd, in p);
        return before == k - 1 ? before : k;
    }

    // Only asked of a box whose parent is a flex or grid container.
    private bool ParentIsGrid(int c) => _boxes.Make(_t.BoxOf(_t.ParentOf(c))).Context == FormattingContext.Grid;

    private bool ParentIsFlexOrGrid(int c)
    {
        int parent = _t.ParentOf(c);
        if (parent < 0 || (FragmentKind)_t.KindOf(parent) != FragmentKind.Box)
        {
            return false;
        }

        return _boxes.Make(_t.BoxOf(parent)).Context is FormattingContext.Flex or FormattingContext.Grid;
    }

    // Where the content of the box before ends: a margin a flex item keeps after it, at the bottom of a row container of automatic
    // height, is dropped at a break (CSS Break 3 section 5.2), so what is placed after the container stays in the column the items
    // end in.
    private double WithoutTrailingFlexMargin(int frag, double bottom)
    {
        if ((FragmentKind)_t.KindOf(frag) != FragmentKind.Box || _t.BoxOf(frag) < 0)
        {
            return bottom;
        }

        Box box = _boxes.Make(_t.BoxOf(frag));
        if (box.Context != FormattingContext.Flex || box.Values.Height.Kind != LengthKind.Auto || box.Values.FlexWrap != FlexWrapKind.NoWrap
            || box.Values.FlexDirection != FlexDirectionKind.Row)
        {
            return bottom;
        }

        double end = 0, margin = 0;
        for (int g = _t.FirstChildOf(frag); g >= 0; g = _t.NextSiblingOf(g))
        {
            double b = _t.BorderBoxOf(g).Bottom;
            if (b > end && InFlowBox(g))
            {
                end = b;
                Length m = _boxes.Make(_t.BoxOf(g)).Values.MarginBottom;
                margin = m.Kind == LengthKind.Px ? Math.Max(0, m.Value) : 0;
            }
        }

        return Math.Abs(end + margin - _t.BorderBoxOf(frag).Height) <= Eps ? bottom - margin : bottom;
    }

    // An absolutely positioned box whose containing block is the container being fragmented (or lies outside it) and whose block offset
    // is given by `top`, not by its static position.
    private bool PhysicalAbsolute(Box box, int c, int pi)
    {
        if (_kind != FragmentationKind.Column || box.IsNull || !IsAbsolute(box) || box.Values.Position != PositionKind.Absolute || (ParentIsFlexOrGrid(c) && !HasBlockOffset(c)) || SplitsHere(c, pi))
        {
            return false;
        }

        // A `bottom` offset against a container whose height is definite lands at a fixed distance above the container's bottom edge
        // the same way (the strip position was measured from that height), whichever way the columns were cut.
        return HasTopOffset(box) || (box.Values.Bottom.Kind != LengthKind.Auto && _rPlan.DefiniteH && !_rPlan.Wrap && !_rPlan.Nested);
    }

    private static bool HoldsAbsolutes(Box box)
    {
        ref readonly ComputedValues v = ref box.Values;
        return v.Position != PositionKind.Static || v.WillChangePosition || v.CreatesTransformContext || v.CreatesFilterContainingBlock
            || v.HasLayoutOrPaintContainment;
    }

    private int _rootNode;

    // The last answer, which holds for every box with the same parent node.
    private int _againstParent = -1;
    private bool _against;

    // Whether the box's containing block is the multi-column container itself: nothing between the two, inline boxes that the box
    // tree has split apart included, establishes one (CSS Position 3 section 2.1).
    private bool AgainstColumns(in Box box)
    {
        int node = _boxes.NodeIndexOf(box.Index);
        if (!_rootHoldsAbsolutes || _rootNode < 0 || node < 0)
        {
            return false;
        }

        StyledTree tree = _boxes.Styled;
        int parent = tree.ParentOf(node);
        if (parent != _againstParent)
        {
            _againstParent = parent;
            _against = ReachesColumns(tree, parent);
        }

        return _against;
    }

    private bool ReachesColumns(StyledTree tree, int parent)
    {
        for (int n = parent; n >= 0; n = tree.ParentOf(n))
        {
            if (n == _rootNode)
            {
                return true;
            }

            ComputedValues v = tree.Styles[tree.StyleOf(n)];
            if (v.Position != PositionKind.Static || v.WillChangePosition || v.CreatesTransformContext || v.CreatesFilterContainingBlock
                || v.HasLayoutOrPaintContainment)
            {
                return false;
            }
        }

        return false;
    }

    private bool PositionedOutside(Box box, int c, int pi) =>
        _kind == FragmentationKind.Column && !_rootHoldsAbsolutes && !_rNest && !box.IsNull && IsAbsolute(box) && box.Values.Position == PositionKind.Absolute
        && !ParentIsFlexOrGrid(c) && !SplitsHere(c, pi);

    // `left` or `right` given as a length or by an anchor function or a position area; otherwise the box sits at its static position, in the column it was laid out in.
    private static bool HasInlineOffset(Box b)
    {
        if (b.Values.Left.Kind != LengthKind.Auto || b.Values.Right.Kind != LengthKind.Auto)
        {
            return true;
        }

        AnchorStyle? an = b.Values.AnchorData;
        return an is not null && (an.Area.IsSet || (an.Exprs is { Length: > 0 } && (an.Exprs[(int)AnchorSlot.Left] is not null || an.Exprs[(int)AnchorSlot.Right] is not null)));
    }

    // `top` given as a length, or by an anchor function or a position area (which fix the offset the same way).
    private static bool HasTopOffset(Box b)
    {
        if (b.Values.Top.Kind != LengthKind.Auto)
        {
            return true;
        }

        AnchorStyle? an = b.Values.AnchorData;
        return an is not null && (an.Area.IsSet || (an.Exprs is { Length: > 0 } && an.Exprs[(int)AnchorSlot.Top] is not null));
    }

    // Neither inset in the block axis, given directly or through anchor() or a position area: the box keeps its static position there.
    private static bool StaticInBlockAxis(Box b) => !HasTopOffset(b) && !HasBottomOffset(b);

    private static bool HasBottomOffset(Box b)
    {
        AnchorStyle? an = b.Values.AnchorData;
        return b.Values.Bottom.Kind != LengthKind.Auto || (an?.Exprs is { Length: > 0 } && an.Exprs[(int)AnchorSlot.Bottom] is not null);
    }

    // The last fragmentainer in which box, a child of frame pi, can still be seen: the last one of each ancestor that clips it. Past it
    // the box gets no pieces that hang from further up, where nothing would clip them. Overflow clips what the box is the containing
    // block of (CSS Overflow 3 section 3); paint containment, clip paths and masks clip every descendant.
    private int LastUnclipped(int pi, in Box box)
    {
        int last = int.MaxValue;
        PositionKind escaping = box.IsNull ? PositionKind.Static : box.Values.Position;
        if (escaping is not (PositionKind.Absolute or PositionKind.Fixed))
        {
            escaping = PositionKind.Static;
        }

        for (int i = pi; i >= 1; i--)
        {
            int index = _af[i].Src >= 0 ? _t.BoxOf(_af[i].Src) : -1;
            if (index < 0)
            {
                continue;
            }

            Box a = _boxes.Make(index);
            ref readonly ComputedValues v = ref a.Values;
            if (escaping != PositionKind.Static && (v.CreatesTransformContext || v.CreatesFilterContainingBlock
                || (escaping == PositionKind.Absolute && (v.Position != PositionKind.Static || v.WillChangePosition))))
            {
                escaping = PositionKind.Static;
            }

            if (v.ClipsDescendantPaint
                || (escaping == PositionKind.Static && index != _viewportSource && v.OverflowY != OverflowKind.Visible && a.Context != FormattingContext.Table))
            {
                last = Math.Min(last, _af[i].KEnd);
            }

            if (escaping == PositionKind.Static && v.Position is PositionKind.Absolute or PositionKind.Fixed)
            {
                escaping = v.Position;
            }
        }

        return last;
    }

    // CSS Transforms 1 §3, Filter Effects 1 §5 and Containment 2 §3.3: under such an ancestor a fixed box is placed against that ancestor
    // like an absolute one, so it is neither repeated on every page nor free of the ancestor's clip. Filters on the root are excepted.
    private bool UnderFixedContainingBlock(int pi)
    {
        for (int fi = pi; fi >= 1; fi--)
        {
            if (_af[fi].Src >= 0)
            {
                ref readonly ComputedValues v = ref _boxes.Make(_t.BoxOf(_af[fi].Src)).Values;
                if (v.CreatesTransformContext || (fi > 1 && v.CreatesFilterContainingBlock))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>The pages on which content of the document's own starts, counted by the last page fragmentation of two pages or more.</summary>
    internal int ContentPages { get; private set; }

    // Counts the pages on which a leaf of the flow starts (text, a picture, a box with nothing in it), leaving fixed boxes out.
    private int RepeatAllowance(in PlanRecord plan, CancellationToken ct)
    {
        RowRecord row = _rows[plan.RowStart];
        _rFk = row.FkStart;
        int pages = row.FkCount;
        if (pages < 2)
        {
            return RepeatedFragments;
        }

        var seen = new bool[pages];
        int found = 0, steps = 0, root = plan.Frag;
        double off = -plan.ContentTop;
        for (int c = _t.FirstChildOf(root); c >= 0;)
        {
            if ((++steps & 4095) == 0)
            {
                ct.ThrowIfCancellationRequested();
            }

            double top = off + _t.BorderBoxOf(c).Y;
            bool fixedBox = (FragmentKind)_t.KindOf(c) == FragmentKind.Box && _t.BoxOf(c) >= 0 && _boxes.Make(_t.BoxOf(c)).Values.Position == PositionKind.Fixed;
            if (!fixedBox)
            {
                if (_t.FirstChildOf(c) >= 0)
                {
                    off = top;
                    c = _t.FirstChildOf(c);
                    continue;
                }

                int k = FindK(top, 0, pages - 1);
                if (!seen[k])
                {
                    seen[k] = true;
                    found++;
                }
            }

            while (c >= 0 && _t.NextSiblingOf(c) < 0)
            {
                c = _t.ParentOf(c);
                if (c == root)
                {
                    c = -1;
                }
                else
                {
                    off -= _t.BorderBoxOf(c).Y;
                }
            }

            c = c >= 0 ? _t.NextSiblingOf(c) : -1;
        }

        ContentPages = found;
        return (int)Math.Min(MaxRepeatedFragments, RepeatedFragments + ((long)RepeatedFragmentsPerPage * found));
    }

    // CSS2 §9.6.1: in paged media a fixed box is positioned against the page area and repeats on every page. Its fragment was laid out
    // against the first page's area; the original goes to the first page and a copy to each later one, at the same place in it.
    private void PlaceFixed(int pi, int c, Rect r, double cTop)
    {
        double x = r.X + _af[0].XShift;
        for (int i = 1; i <= pi; i++)
        {
            x += _af[i].BoxX;
        }

        // A clip path, mask or clip property around the box clips its copies too (Masking 1), so they hang from that ancestor's pieces
        // and stop where it ends.
        int seen = LastUnclipped(pi, _boxes.Make(_t.BoxOf(c)));
        int count = Math.Max(1, Math.Min(_af[0].KEnd, seen) - _af[0].KStart + 1);
        if (count > 1 && _pieceBudget < count)
        {
            _pieceLimitHit = true;
            count = 1;
        }

        _pieceBudget -= count - 1;
        for (int j = 0; j < count; j++)
        {
            int k = _af[0].KStart + j;
            int parentPiece = _pieces[_af[0].PiecesBase + j];
            double atX = x;
            if (seen != int.MaxValue)
            {
                parentPiece = AncestorPiece(pi, k, out double xOff, out _);
                atX = r.X + xOff;
            }

            var rect = new Rect(atX, cTop + _pT[_rFk + k] - _pcTop[parentPiece], r.Width, r.Height);
            int piece;
            if (j == 0)
            {
                piece = c;
                _t.SetBorderBox(new Fragment(_t, c), rect);
                _t.AppendChild(parentPiece, c);
            }
            else if (_repeatBudget <= 0)
            {
                // Every copy costs memory on every page: a few thousand fixed boxes on a long document would exhaust it.
                _pieceLimitHit = true;
                return;
            }
            else
            {
                int before = _t.Count;
                piece = _t.CloneSubtree(c, parentPiece, rect);
                _repeatBudget -= _t.Count - before + RepeatedBoxCost;
                EnsureFragments(_t.Count + 16);
            }

            SetIndexSubtree(piece, _rColBase + k);
            Contribute(parentPiece, rect, _t.OverflowOf(c));
        }
    }

    // CSS Fragmentation 3 section 4.1 (parallel flows): a forced break cuts the flow it stands in, not the floats that began before it.
    // The break ends the page early in the strip, but a float whose margin box starts on that page and still ends within it stays there.
    private int PageOfFloat(Box box, double cTop, double cBot, int k, double containingWidth, in AFrame p)
    {
        ref readonly ComputedValues v = ref box.Values;
        double margin = v.MarginTop.Kind is LengthKind.Px or LengthKind.Percent or LengthKind.Calc ? v.MarginTop.Resolve(containingWidth) : 0;
        if (!(margin > 0) || !(_rH >= 1 && _rH < 1e29))
        {
            margin = 0;
        }

        int first = FindK(cTop - margin, p.KStart, p.KEnd, in p);
        return first < k && cBot - YsV(first, in p) <= _rH + Eps ? first : k;
    }

    private static bool IsAbsolute(Box b) => !b.IsNull && (b.Flags & BoxTraits.OutOfFlow) != 0 && b.Values.Floating == FloatKind.None
        && b.Values.Position is PositionKind.Absolute or PositionKind.Fixed;

    // The piece of the open frames that holds fragmentainer k, nearest frame first, and the x offset from that piece's frame to frame pi.
    private int AncestorPiece(int pi, int k, out double xOff, out double yOff)
    {
        int fi = pi;
        while (fi > 0 && (k < _af[fi].KStart || k > _af[fi].KEnd))
        {
            fi--;
        }

        xOff = fi == 0 ? _af[0].XShift : 0;
        for (int i = fi + 1; i <= pi; i++)
        {
            xOff += _af[i].BoxX;
        }

        // A relatively positioned ancestor with no piece here would have moved the box with it (CSS Position 3 section 3.1).
        yOff = 0;
        for (int i = fi + 1; i <= pi; i++)
        {
            int src = _af[i].Src;
            if (src >= 0 && src < _relAt.Length && _relAt[src] > 0)
            {
                xOff += _rel[_relAt[src] - 1].Dx;
                yOff += _rel[_relAt[src] - 1].Dy;
            }
        }

        return _pieces[_af[fi].PiecesBase + (k - _af[fi].KStart)];
    }

    // CSS Break 3 §5.1: an absolutely positioned box is fragmented by the fragmentainers it spans, whichever of its ancestors have pieces
    // there. Each piece hangs from the nearest ancestor piece in the same fragmentainer; the continuation pieces start at the top of it.
    private void PlaceOutOfFlow(int pi, int c, in Box box, Rect r, double cTop, double cBot, int kS, int kE, int kOv, in AFrame pv)
    {
        // Pieces past kE (the box's own end) have no height; they hold the descendants that overflow the box.
        int count = kOv - kS + 1;
        if (count > 1 && _pieceBudget < count)
        {
            _pieceLimitHit = true;
            kE = kOv = kS;
            count = 1;
        }

        _pieceBudget -= count - 1;
        if (_plTop + count > _pieces.Length)
        {
            Array.Resize(ref _pieces, Math.Max(_plTop + count, _pieces.Length * 2));
        }

        int pbase = _plTop;
        _plTop += count;
        Insets border = _t.BorderOf(c), pad = _t.PaddingOf(c);
        bool clone = box.Values.BoxDecorationBreak == BoxDecorationBreakKind.Clone;
        int firstChild = _t.DetachChildren(c);
        int prev = c;
        for (int j = 0; j < count; j++)
        {
            int k = kS + j;
            int parentPiece = AncestorPiece(pi, k, out double xOff, out double yOff);
            double topCol = j == 0 ? cTop - YsV(k, in pv) + TV(k, in pv) : TV(k, in pv);
            double botCol = k == kE ? cBot - YsV(k, in pv) + TV(k, in pv) : YeV(k, in pv) - YsV(k, in pv) + TV(k, in pv);
            double h = k > kE ? 0 : Math.Max(0, botCol - topCol);
            bool first = j == 0, lastPiece = k == kE || (kE == kOv && j == count - 1);
            var b2 = new Insets(first || clone ? border.Top : 0, border.Right, lastPiece || clone ? border.Bottom : 0, border.Left);
            var p2 = new Insets(first || clone ? pad.Top : 0, pad.Right, lastPiece || clone ? pad.Bottom : 0, pad.Left);
            var rect = new Rect(r.X + xOff, topCol + yOff - _pcTop[parentPiece], r.Width, h);
            int piece;
            if (first)
            {
                piece = c;
            }
            else
            {
                piece = _t.NewPiece(c, prev, rect);
                EnsureFragments(_t.Count + 16);
            }

            _t.SetRaw(piece, rect, b2, p2);
            _t.AppendChild(parentPiece, piece);
            _t.SetFragmentainer(piece, _rColBase + k);
            _pcTop[piece] = topCol;
            _pcContent[piece] = topCol + b2.Top + p2.Top;
            _accL[piece] = 0;
            _accT[piece] = 0;
            _accR[piece] = r.Width;
            _accB[piece] = h;
            _pieces[pbase + j] = piece;
            prev = piece;
        }

        if (kE > kS && !clone)
        {
            MarkBlockPieces(pbase, kE - kS + 1);
        }

        PushFrame(new AFrame
        {
            Src = c,
            Next = firstChild,
            KStart = kS,
            KEnd = kOv,
            PiecesBase = pbase,
            SrcTop = cTop,
            XShift = 0,
            AccBottom = clone ? border.Bottom + pad.Bottom : 0,
            BoxX = r.X,
            LineTop = double.NaN,
            Oof = true,
            PvOn = pv.PvOn,
            PvK = pv.PvK,
            PvY = pv.PvY,
        });
    }

    // Monolithic overflow (CSS Break 4 §4.1): a box that cannot break and is taller than the page stays whole on the page it starts
    // on; its background and borders carry on in the pages the overflow reaches, as pieces without content, attached to the nearest
    // ancestor that has a piece on that page.
    private void ContinueMonolithic(int pi, int c, in Box box, Rect r, double cBot, int k)
    {
        int rootEnd = _af[0].KEnd;
        // A box placed against the first page (an absolutely positioned one with no positioned ancestor) is measured from the pages laid
        // end to end at their own sizes, not from the strip, which the breaks before it have shortened.
        bool anchored = _kind == FragmentationKind.Page && !box.IsNull && IsAbsolute(box) && box.Values.Position == PositionKind.Absolute
            && !ParentIsFlexOrGrid(c) && !HasPositionedAncestor(pi);
        double reachBot = cBot;
        if (_kind == FragmentationKind.Page && IsAbsolute(box) && !ClipsBlockOverflow(box))
        {
            // CSS Break 4 section 4.1: what a monolithic box holds past its own end is drawn on the pages it reaches.
            reachBot = Math.Max(cBot, cBot - r.Height + _t.OverflowOf(c).Bottom);
        }

        int kE = Math.Max(k, FindKEnd(reachBot, k, rootEnd));
        if (kE > k)
        {
            kE = Math.Max(k, Math.Min(kE, LastUnclipped(pi, in box)));
        }

        double nominalNext = 0;
        if (anchored)
        {
            double at = 0;
            kE = 0;
            for (int n = 0; n < rootEnd; n++)
            {
                at += ColumnHeightOf(n);
                if (reachBot > at + Eps)
                {
                    kE = n + 1;
                }
            }

            kE = Math.Max(kE, k);
        }
        if (kE <= k)
        {
            return;
        }

        int count = kE - k;
        if (_pieceBudget < count)
        {
            _pieceLimitHit = true;
            return;
        }

        _pieceBudget -= count;
        for (int j = k + 1; j <= kE; j++)
        {
            int fi = pi;
            while (fi > 0 && (j < _af[fi].KStart || j > _af[fi].KEnd))
            {
                fi--;
            }

            double x = r.X + _af[0].XShift * (fi == 0 ? 1 : 0);
            for (int i = fi + 1; i <= pi; i++)
            {
                x += _af[i].BoxX;
            }

            int parentPiece = _pieces[_af[fi].PiecesBase + (j - _af[fi].KStart)];
            // The box is not cut: the part of it below the break is drawn again at the top of this page, content included, and the page
            // clips it (CSS Break 4 section 4.1, monolithic overflow). Its geometry is the box's own, shifted up by what the earlier pages took.
            double cTop = cBot - r.Height;
            double y = cTop - _pYs[_rFk + j] + _pT[_rFk + j];
            if (anchored)
            {
                nominalNext = 0;
                for (int n = 0; n < j; n++)
                {
                    nominalNext += ColumnHeightOf(n);
                }

                y = cTop - nominalNext;
            }

            var rect = new Rect(x, y - _pcTop[parentPiece], r.Width, r.Height);
            int piece = _t.CloneSubtree(c, parentPiece, rect);
            EnsureFragments(_t.Count + 16);
            SetIndexSubtree(piece, _rColBase + j);
            _pcTop[piece] = y;
            _pcContent[piece] = y;
            _accL[piece] = 0;
            _accT[piece] = 0;
            _accR[piece] = r.Width;
            _accB[piece] = rect.Height;
            Contribute(parentPiece, rect, _t.OverflowOf(c));
        }
    }

    // Per piece of the grid container being split: how much shorter the box was made than the fragmentainer ran (GridBreakBottom).
    private double[] _gridCut = new double[16];

    // Where the last in-flow child of a grid container that ends by the break at strip position cut ends, when a later child is pushed past the
    // break and none straddles it (a child cut by the break keeps the fragment running to it). False when the break is not between rows.
    private bool GridBreakBottom(int grid, int firstChild, double cTop, double cut, out double end)
    {
        end = double.NaN;
        bool pushed = false, forced = false;
        double endArea = double.NaN, pushedArea = double.PositiveInfinity;
        for (int ch = firstChild; ch >= 0; ch = _t.NextSiblingOf(ch))
        {
            Box cb = _boxes.Make(_t.BoxOf(ch));
            if (!cb.IsNull && (cb.Flags & BoxTraits.OutOfFlow) != 0)
            {
                continue;
            }

            Rect r = _t.BorderBoxOf(ch);
            double top = cTop + r.Y, bottom = top + r.Height;
            if (top < cut - Eps && bottom > cut + Eps)
            {
                return false;
            }

            bool placed = _t.TryGridArea(ch, out double areaOffset, out double areaHeight);
            if (top >= cut - Eps && bottom > top + Eps)
            {
                pushed = true;
                forced |= (ChainBits(ch, true, out _) & ForcedMask) != 0;
                pushedArea = placed ? Math.Min(pushedArea, r.Y + areaOffset) : pushedArea;
            }
            else if (bottom <= cut + Eps && (double.IsNaN(end) || bottom > end))
            {
                end = bottom;
                endArea = placed ? r.Y + areaOffset + areaHeight : double.NaN;
            }
        }

        // Rows with nothing in them between the last row before the break and the one after it run on to the break themselves, and a
        // forced break uses up what is left of the column (Break 3 section 4).
        return pushed && !forced && !double.IsNaN(end) && !(pushedArea < double.MaxValue && pushedArea - endArea > RowGutter(grid) + Eps);
    }

    // CSS Break 3 §5.4: with box-decoration-break: slice the box is drawn as if cut from one unfragmented box, so the corners that
    // face a break are square.
    private void MarkBlockPieces(int pbase, int count)
    {
        for (int j = 0; j < count; j++)
        {
            int piece = _pieces[pbase + j];
            var t = (FragmentTraits)_t.TraitsOf(piece);
            if (j > 0)
            {
                t |= FragmentTraits.BlockContinuesBefore;
            }

            if (j < count - 1)
            {
                t |= FragmentTraits.BlockContinuesAfter;
            }

            _t.SetKindFlag(piece, t);
        }
    }

    private void Contribute(int parentPiece, Rect rect, Rect overflow)
    {
        _accL[parentPiece] = Math.Min(_accL[parentPiece], rect.X + overflow.X);
        _accT[parentPiece] = Math.Min(_accT[parentPiece], rect.Y + overflow.Y);
        _accR[parentPiece] = Math.Max(_accR[parentPiece], rect.X + overflow.Right);
        _accB[parentPiece] = Math.Max(_accB[parentPiece], rect.Y + overflow.Bottom);
    }

    private void FinishFrame(int top)
    {
        AFrame f = _af[top];
        AFrame parent = _af[top - 1];
        int count = f.KEnd - f.KStart + 1;
        for (int j = 0; j < count; j++)
        {
            int piece = _pieces[f.PiecesBase + j];
            var ov = new Rect(_accL[piece], _accT[piece], _accR[piece] - _accL[piece], _accB[piece] - _accT[piece]);
            _t.SetOverflowRaw(piece, ov);
            int parentPiece = f.Oof ? _t.ParentOf(piece) : _pieces[parent.PiecesBase + (f.KStart + j - parent.KStart)];
            Contribute(parentPiece, _t.BorderBoxOf(piece), ov);
        }

        _plTop = f.PiecesBase;
    }

    private void SetIndexSubtree(int c, int index)
    {
        int i = c;
        while (true)
        {
            _t.SetFragmentainer(i, index);
            int f = _t.FirstChildOf(i);
            if (f >= 0)
            {
                i = f;
                continue;
            }

            while (i != c && _t.NextSiblingOf(i) < 0)
            {
                i = _t.ParentOf(i);
            }

            if (i == c)
            {
                return;
            }

            i = _t.NextSiblingOf(i);
        }
    }
}

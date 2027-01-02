using OneRender.Style;

namespace OneRender.Layout;

/// <summary>What the planner needs to know about a multi-column container whose content has been laid out as one strip.</summary>
internal struct PlanInput
{
    public int Frag;

    /// <summary>The container's box, which keys what an earlier layout pass learned about its positioned content.</summary>
    public int Box;
    public double ContentLeft;
    public double ContentTop;
    public double ColW;
    public double Stride;
    public double ContentW;
    public bool Rtl;
    public int Columns;
    public bool Balance;
    public double Height;

    /// <summary><see cref="Height"/> is the container's maximum height, not its height: the columns end with their content below it.</summary>
    public bool HeightIsMax;
    public double StripH;

    /// <summary>The fixed block size of every column (Multicol 2 column-height), or NaN when it follows the content or the container.</summary>
    public double ColHeight;

    /// <summary>Overflow columns start a new row below instead of continuing sideways (Multicol 2 column-wrap).</summary>
    public bool Wrap;

    /// <summary>The gap between rows of columns when <see cref="Wrap"/> is set.</summary>
    public double RowGap;

    /// <summary>
    /// The container sits in a column-filling multi-column container of a definite column height and has an auto height (Fragmentation 3 §4,
    /// Multicol 1 §8): its columns fill the room left in the outer column, and the columns that do not fit continue in a row below, in the
    /// next outer column.
    /// </summary>
    public bool Nested;

    /// <summary>
    /// A wrapping container inside a column-filling one: it lays out its own rows of columns (Multicol 2 column-wrap), and the outer
    /// columns cut them between rows.
    /// </summary>
    public bool CutRows;

    /// <summary>The columns in a row of the outer container when it balances the last row of a wrapped grid that holds this container alone; 0 otherwise.</summary>
    public int NestOuterRow;

    /// <summary><c>column-wrap: wrap</c> without a column height: the columns that forced breaks add make further rows.</summary>
    public bool WrapForced;

    /// <summary>The nested container holds absolutely positioned boxes.</summary>
    public bool NestOof;

    /// <summary>The room left in the outer column where the container's first row of columns starts.</summary>
    public double NestFirstH;

    /// <summary>The block size of the outer columns, which every later row of columns fills.</summary>
    public double NestH;

    /// <summary>The container may not start a new row of columns by itself: a <c>break-before: avoid</c> on it makes breaking before it a rule violation.</summary>
    public bool NestAvoidBefore;

    /// <summary>The container's content-box <c>min-height</c>, which its last row of columns makes up.</summary>
    public double NestMinH;

    /// <summary>The container's definite content-box height, or NaN when it is <c>auto</c>.</summary>
    public double NestSpecH;
}

internal sealed partial class Fragmenter
{
    private PlanRecord[] _plans = new PlanRecord[4];
    private int _planN;
    private RowRecord[] _rows = new RowRecord[8];
    private int _rowN;
    private SpannerRecord[] _spans = new SpannerRecord[4];
    private int _spanN;
    private double[] _pYs = new double[16];
    private double[] _pYe = new double[16];
    private double[] _pT = new double[16];
    private double[] _pB = new double[16];
    private int _pN;

    // Plan index + 1 of the nested multi-column container whose fragment has this index (see PlanInput.Nested), or 0.
    private int[] _nm = [];
    private bool _nmUsed;
    private double[] _nestSizes = new double[8];
    private bool _emptyOk;

    // Slicing a nested container: monolithic content is moved to a later column but never cut (CSS Break 4 section 4.1: it overflows).
    private bool _nestMode;

    // The container being collected sits inside another multicol container (its columns are planned per outer column).
    private bool _collectNested;

    // The columns at the end of the size list that stand for overflow rows: content is not left behind to reach them.
    private int _nestTail;

    internal int PlanCount => _planN;

    // Content moved within its container after planning (a table cell's vertical alignment) takes the columns with it.
    internal void ShiftPlan(int planIndex, double dy) => _plans[planIndex].ContentTop += dy;

    internal PlanRecord PlanAt(int i) => _plans[i];

    /// <summary>Forgets every plan; storage is kept.</summary>
    internal void ClearPlans()
    {
        _planN = 0;
        _rowN = 0;
        _spanN = 0;
        _pN = 0;
        _unevenN = 0;
        _fgN = 0;
        ClearRelative();
        ClearConsumed();
        if (_bmUsed)
        {
            Array.Clear(_bm);
            _bmUsed = false;
        }

        if (_nmUsed)
        {
            Array.Clear(_nm);
            _nmUsed = false;
        }
    }

    /// <summary>Drops the plans of containers whose fragments were discarded by a trial layout (index at or after <paramref name="fragmentCount"/>).</summary>
    internal void DropPlansFrom(int fragmentCount)
    {
        DropRelativeFrom(fragmentCount);
        DropConsumedFrom(fragmentCount);
        while (_fgN > 0 && _fg[_fgN - 1].Frag >= fragmentCount)
        {
            _fgN--;
        }

        if (_bmUsed && fragmentCount < _bm.Length)
        {
            Array.Clear(_bm, fragmentCount, _bm.Length - fragmentCount);
        }

        if (_nmUsed && fragmentCount < _nm.Length)
        {
            Array.Clear(_nm, fragmentCount, _nm.Length - fragmentCount);
        }

        while (_planN > 0 && _plans[_planN - 1].Frag >= fragmentCount)
        {
            _planN--;
            _rowN = _plans[_planN].RowStart;
            _spanN = _plans[_planN].SpanStart;
            _pN = _rowN > 0 ? _rows[_rowN - 1].FkStart + _rows[_rowN - 1].FkCount : 0;
        }
    }

    /// <summary>
    /// Plans the columns of a multi-column container (Multicol 1 §5 to §8): splits the strip into rows at <c>column-span: all</c>
    /// children, picks each row's column height (balanced, or filled up to the container's height for the last row), and cuts the
    /// row into columns. The tree is not changed until <see cref="Apply"/>.
    /// </summary>
    /// <returns>The container's content height when its own height is <c>auto</c>.</returns>
    internal double Plan(FragmentTree tree, in PlanInput input, CancellationToken ct)
    {
        PlanInput inp = input;
        UnshiftRelative(tree, inp.Frag, inp.ColW);
        _overflownSpanners.Clear();
        // A nested container with positioned boxes keeps the blocks around a spanner whole: its outer columns do not yet place a
        // positioned box whose containing block the spanner splits.
        if (!inp.Nested || !inp.NestOof)
        {
            inp.StripH += LiftSpanners(tree, inp.Frag);
        }

        int planMark = _planN, rowMark = _rowN, spanMark = _spanN, pMark = _pN;
        _parallelDone = 0;
        _consumedHeight = 0;
        _consumedAt.Clear();
        _consumedFlex.Clear();
        bool consumed = false;
        _ufN = 0;
        _ufBN = 0;
        double unfoldedAt = double.NaN;
        while (true)
        {
            _flexCollect = true;
            double outH = PlanOnce(tree, in inp, ct);
            _flexCollect = false;
            if (!consumed)
            {
                consumed = true;
                if (_kind == FragmentationKind.Column && TryConsumeBreaks(tree, ref inp))
                {
                    _planN = planMark;
                    _rowN = rowMark;
                    _spanN = spanMark;
                    _pN = pMark;
                    continue;
                }
            }

            if (!TryUnfold(tree, ref inp, ct))
            {
                if (_kind == FragmentationKind.Column && (TryParallelFloats(tree, in inp) || TryPushWholeFloat(tree, in inp)))
                {
                    // The strip changed: plan it again.
                    _planN = planMark;
                    _rowN = rowMark;
                    _spanN = spanMark;
                    _pN = pMark;
                    continue;
                }

                if (inp.Balance && !inp.Wrap && !inp.Nested && !double.IsNaN(unfoldedAt) && _plans[_planN - 1].RowCount == 1)
                {
                    NoteUnfoldHeight(inp.Box, unfoldedAt, _rows[rowMark].H, _rows[rowMark].FkCount > inp.Columns);
                }

                return outH;
            }

            if (double.IsNaN(unfoldedAt))
            {
                unfoldedAt = _ufH;
            }

            // A flex container the plan cuts through was unfolded, so the strip changed: plan it again.
            _planN = planMark;
            _rowN = rowMark;
            _spanN = spanMark;
            _pN = pMark;
        }
    }

    // Multicol 2 section 4.4: the rows of a wrapped container lie on a grid from the container's top, a column-height plus a row gap
    // apart; an offset that falls in the gap (or at the end of a row) belongs to the next row.
    private static double SnapToRow(double y, double colH, double gap)
    {
        double period = colH + gap;
        if (!(period > 0) || !(colH > 0))
        {
            return y;
        }

        double j = Math.Floor((y + Eps) / period);
        double within = y - (j * period);
        return within >= colH - Eps && within > Eps ? (j + 1) * period : y;
    }

    private double[] _wsz = new double[8];

    // The rows of wrapped containers whose rows differ in height (see RowRecord.Uneven): where each starts and how tall it is.
    private (double Top, double Height)[] _uneven = [];
    private int _unevenN;

    // Whether the candidates in [c0, c1) hold an authored forced break with content after it (a forced break at the very end of the content
    // starts nothing, and the breaks an unfolded flex container carries are the fragmenter's own, so neither makes columns beyond the count).
    private bool AnyForcedCut(int c0, int c1, double contentEnd)
    {
        for (int i = c0; i < c1; i++)
        {
            if (_c[i].Forced && (_c[i].Bits & BreakBits.Unfolded) == 0 && _c[i].Ye < contentEnd - Eps)
            {
                return true;
            }
        }

        return false;
    }

    // The column height as far as it is known before the content is cut, for the limit on repeated table groups: the set or definite
    // height, and no more than an even share of the content when the columns are balanced.
    private static double ExpectedColumnHeight(in PlanInput inp)
    {
        double h = !double.IsNaN(inp.ColHeight) ? inp.ColHeight : !double.IsNaN(inp.Height) ? inp.Height : double.PositiveInfinity;
        if (inp.Nested)
        {
            // The first row of inner columns decides for all of them: it may be shorter than the outer columns.
            h = Math.Min(h, inp.NestFirstH > 0 ? inp.NestFirstH : inp.NestH);
        }

        return inp.Balance && inp.Columns > 0 ? Math.Min(h, inp.StripH / inp.Columns) : h;
    }

    private double PlanOnce(FragmentTree tree, in PlanInput inp, CancellationToken ct)
    {
        bool wrap = inp.Wrap && inp.Columns > 0 && !double.IsNaN(inp.ColHeight);
        bool definite = (!double.IsNaN(inp.Height) && !double.IsInfinity(inp.Height)) || !double.IsNaN(inp.ColHeight) || inp.Nested;
        _maxCols = inp.Columns > 0 && !wrap && !inp.Nested ? inp.Columns : int.MaxValue;
        if (inp.Frag < _nm.Length)
        {
            _nm[inp.Frag] = 0;
        }

        _heightDefinite = definite;
        _collectNested = inp.Nested;
        _repeatLimit = ExpectedColumnHeight(in inp) / 4;
        _floatsBreak = true;
        _balancingFloats = inp.Balance;
        _leadTop = double.NegativeInfinity;
        Collect(tree, inp.Frag, inp.ContentTop, FragmentationKind.Column, true, ct);
        Finish();
        int spans = SpannerCount;
        if (inp.Nested && spans == 0 && inp.Columns > 0 && (RowHasChildren(0) || inp.NestSpecH > inp.NestFirstH))
        {
            return PlanNested(in inp);
        }
        if (_planN == _plans.Length)
        {
            Array.Resize(ref _plans, _planN * 2);
        }

        var plan = new PlanRecord
        {
            Frag = inp.Frag,
            Repeats = _repeats.Count > 0 ? [.. _repeats] : null,
            ContentLeft = inp.ContentLeft,
            ContentTop = inp.ContentTop,
            ColW = inp.ColW,
            Stride = inp.Stride,
            ContentW = inp.ContentW,
            Rtl = inp.Rtl,
            RowStart = _rowN,
            RowCount = spans + 1,
            SpanStart = _spanN,
            SpanCount = spans,
            Balanced = inp.Balance,
            Wrap = wrap,
            PerRow = inp.Columns,
            RowGap = inp.RowGap,
            DefiniteH = definite,
        };
        double stripPos = 0, cursor = 0, stripReach = 0;
        // A nested container with spanners: its rows of columns end where the outer columns do (Multicol 1 section 8). The phase is how
        // far down an outer column the next row or spanner starts.
        bool nestSpans = inp.Nested && spans > 0 && !wrap && !inp.NestOof && inp.Columns > 0 && inp.NestH >= 1;
        double phase = nestSpans ? OuterPhase(inp.NestH - inp.NestFirstH, inp.NestH) : 0;
        bool prevSpanner = false;
        int colBase = 0;
        for (int r = 0; r <= spans; r++)
        {
            bool last = r == spans;
            var row = new RowRecord { FkStart = _pN, ColBase = colBase, LastH = double.NaN, Room = double.NaN, FirstH = double.NaN };
            double balancedRowH = double.NaN;
            if (RowHasChildren(r))
            {
                double cs = RowFirst(r), ce = Math.Max(cs, RowLast(r));
                // The end trim of the container's last line (CSS Inline 3 section 6.2) has shortened the strip; the line box still reaches past it,
                // and the last column ends where the trimmed content does.
                if (last && (_boxes.Make(_t.BoxOf(inp.Frag)).Values.Ext.TextBoxTrim & 2) != 0)
                {
                    ce = Math.Max(cs, Math.Min(ce, inp.StripH));
                }

                double overflowEnd = double.NaN;
                if (!last && RowOverflowsInto(SpannerAt(r).Frag, out double above))
                {
                    ce = Math.Max(cs, SpannerAt(r).Top - above);
                    overflowEnd = ce;
                }

                // What overflows a block before the spanner is a flow beside the row's own (CSS Break 3 section 5.1): once the row's own
                // content has ended, a column is cut at its full height through the overflow.
                _inEnd = double.IsNaN(overflowEnd) ? double.PositiveInfinity : RowLast(r);

                // Multicol 1 section 7: balancing spreads all the content over the columns, what overflows a box of a set height included
                // (it is fragmented too, CSS Break 3 section 5.1), so the flow to be cut ends where that overflow does, whether the columns
                // have a height to fill or are as tall as that flow.
                // Filled columns of a set height take it in too when a box there that must stay whole would be cut at a column's foot.
                if (last && !wrap && !inp.Nested && (inp.Balance || double.IsNaN(inp.Height) || double.IsInfinity(inp.Height) || _overflowKeptReach > cs + inp.Height + Eps))
                {
                    ce = Math.Max(ce, _overflowReach);
                }

                // The first row's columns start at the container's content edge, so the first child's leading margin is inside the first
                // column (it is a block formatting context root: Multicol 1 section 2; the margin is not truncated at the container's
                // top) and a later column starts at the break (Fragmentation 3 section 5.2: margins at an unforced break are truncated).
                double rs = r == 0 ? stripPos : cs;
                // The columns after a spanner start where its own margin ends, so the leading margin of what follows it is inside the first
                // column too.
                if (r > 0 && !wrap && _boxes.Make(_t.BoxOf(SpannerAt(r - 1).Frag)) is var before && before.Values.ColumnSpan == ColumnSpanKind.All)
                {
                    rs = Math.Min(cs, SpannerAt(r - 1).Bottom + Math.Max(0, MarginPxOf(before.Values.MarginBottom, inp.ContentW)));
                }

                // A negative margin pulls what follows a spanner up over it; the columns still start below the spanner, and what lies above
                // that line lies above their top edge (CSS Break 3 section 5.2).
                if (r > 0 && !wrap && rs < SpannerAt(r - 1).Bottom - Eps && ce > SpannerAt(r - 1).Bottom + Eps)
                {
                    rs = SpannerAt(r - 1).Bottom;
                }

                _leadTop = !inp.Nested && !wrap && (r == 0 || rs < cs) ? cs : double.NegativeInfinity;
                if (!wrap)
                {
                    cursor += rs - stripPos;
                }

                int c0 = r == 0 ? 0 : LowerBound(SpannerAt(r - 1).Bottom - Eps);
                int c1 = last ? CandidateCount : LowerBound((double.IsNaN(overflowEnd) ? SpannerAt(r).Top : Math.Max(SpannerAt(r).Top, overflowEnd + (2 * Eps))) - Eps);
                if (c1 < c0)
                {
                    c1 = c0;
                }

                double avail = double.PositiveInfinity;
                if (!double.IsNaN(inp.Height) && !double.IsInfinity(inp.Height))
                {
                    // Multicol 1 section 8: the columns of a row before a spanner are balanced too, but no taller than what is left
                    // of the container's height; the columns that do not fit overflow sideways.
                    avail = Math.Max(0, inp.Height - cursor - (last && inp.Balance ? Math.Max(0, inp.StripH - ce) : 0));
                }

                bool balance = inp.Balance || !last;
                double h;
                bool balancedLast = false;
                int count;
                if (wrap)
                {
                    // Multicol 2 section 4.2: every column is column-height tall; the content of the last row is balanced among that
                    // row's columns when column-fill asks for it, and the row keeps its full height with the space left empty.
                    h = inp.ColHeight;
                    // Multicol 2 section 4.4: the rows lie on a grid that starts at the container's top (a column-height plus a row gap
                    // apart), so a row that starts after a spanner, inside a grid row, is only as tall as what is left of that row.
                    double period = h + inp.RowGap;
                    double rowTop = cursor;
                    double within = period > 0 ? rowTop - (Math.Floor((rowTop + Eps) / period) * period) : 0;
                    double firstH = within > Eps && within < h - Eps ? h - within : double.NaN;
                    row.FirstH = firstH;
                    int perRow = Math.Min(Math.Max(1, inp.Columns), 4096);
                    if (_wsz.Length < perRow + 1)
                    {
                        _wsz = new double[perRow + 1];
                    }

                    double[] wsz = _wsz;
                    for (int q = 0; q < perRow; q++)
                    {
                        wsz[q] = double.IsNaN(firstH) ? h : firstH;
                    }

                    wsz[perRow] = h;
                    ClearRecord();
                    SliceResult wr = Slice(c0, c1, rs, ce, new ReadOnlySpan<double>(wsz, 0, perRow + 1), int.MaxValue, true);
                    if (balance && wr.Count > 0)
                    {
                        int first = (wr.Count - 1) / inp.Columns * inp.Columns;
                        double ys = first == 0 ? rs : _fkYs[first];
                        double cap = first == 0 ? wsz[0] : h;
                        _fkN = first;
                        _skipStartForced = first > 0;
                        double hb = Balance(c0, c1, ys, ce, inp.Columns, cap);
                        Slice(c0, c1, ys, ce, Math.Min(hb, cap), int.MaxValue, true);
                        _skipStartForced = false;
                        balancedRowH = Math.Min(hb, cap);
                    }

                    count = _fkN;
                }
                else
                {
                    if (balance)
                    {
                        _balIvN = 0;
                        if (last && spans == 0 && double.IsInfinity(avail) && !inp.Nested)
                        {
                            LoadHints(inp.Box);
                        }
                        else if (spans > 0)
                        {
                            // Multicol 1 section 7.1: a positioned box in a row of a container with spanners makes that row's columns tall
                            // enough for it, no taller than what the container's height leaves.
                            // A box whose static position is at the very end of the row belongs to it too.
                            LoadHints(inp.Box, rs, last ? double.PositiveInfinity : ce + (2 * Eps));
                        }

                        // Room kept for a trailing margin is given up when the content does not fit the columns without it.
                        if (last && !double.IsInfinity(avail) && inp.StripH > ce && !Fits(c0, c1, rs, ce, avail, inp.Columns, false))
                        {
                            avail = Math.Max(avail, inp.Height - cursor);
                        }

                        h = Balance(c0, c1, rs, ce, inp.Columns, avail);
                        _balIvN = 0;
                        // A trailing margin longer than the content itself (a monolithic float with 40px margins around 20px of box) is not
                        // shared out among the columns; it trails them as before (evidence: the monolithic-float margin reftests).
                        if (last && inp.Columns > 0 && inp.StripH - ce <= ce - cs)
                        {
                            // Balancing starts from an equal share of everything, trailing margin included, and only grows from there; the
                            // columns end at that height and nothing trails them (evidence: docs/layout-conventions.md, balanced columns).
                            double ideal = Math.Ceiling((inp.StripH - rs) / inp.Columns * 64) / 64;
                            if (h < ideal && ideal <= avail)
                            {
                                h = ideal;
                            }

                            balancedLast = true;
                        }

                        // Containers unfolded for a height keep it: with their pushes made, a lower balance would cut them elsewhere.
                        if (spans == 0 && !inp.Nested && UnfoldHeight(inp.Box) is double kept && h < kept)
                        {
                            h = Math.Min(kept, avail);
                        }
                    }
                    else
                    {
                        h = double.IsInfinity(avail) ? 1e30 : avail;
                    }

                    if (!double.IsNaN(inp.ColHeight) && last)
                    {
                        // Multicol 2 section 4.2: with column-height set the block size is not flexible.
                        h = inp.ColHeight;
                    }

                    if (_consumedHeight > 0 && spans == 0 && !inp.Nested)
                    {
                        h = Math.Min(_consumedHeight, avail);
                    }

                    ClearRecord();
                    SliceResult sr = Slice(c0, c1, rs, ce, h, int.MaxValue, true);
                    if (h >= 1e29 || (!last && h < sr.MaxExtent) || (!balance && inp.HeightIsMax && sr.Count == 1 && !sr.Overflow && sr.MaxExtent < h))
                    {
                        h = sr.MaxExtent;
                    }
                    else if (balance && last && double.IsNaN(inp.ColHeight) && inp.Columns > 0 && sr.Count > inp.Columns && sr.MaxExtent >= 1 && h > sr.MaxExtent + Eps && AnyForcedCut(c0, c1, ce))
                    {
                        // Multicol 1 section 8: forced breaks that make more columns than the container has leave nothing to balance; the
                        // columns are as tall as the tallest of them, not as the whole content (the overflow columns exist whatever the height).
                        h = sr.MaxExtent;
                    }

                    count = sr.Count;
                }

                // Multicol 2 section 4.4: with column-wrap: wrap the columns forced breaks add beyond the column count start new rows,
                // each as tall as its tallest column when no column height sets one.
                double wrapped = double.NaN;
                if (inp.WrapForced && spans == 0 && inp.Columns > 0 && count > inp.Columns && AllForced(c0, c1, count, ce))
                {
                    wrapped = NoteUnevenRows(ref row, inp.Columns, inp.RowGap, out h);
                    plan.Wrap = true;
                }

                if (nestSpans && h > inp.NestH - phase + Eps && ce - cs > Eps)
                {
                    double left = double.IsNaN(inp.NestSpecH) ? double.NaN : inp.NestSpecH - cursor;
                    wrapped = SliceNestedRows(ref row, in inp, c0, c1, rs, ce, inp.NestH - phase, left, balance);
                    count = _fkN;
                    plan.Wrap = true;
                    plan.SplitRows = true;
                }

                for (int i = 0; i < _fkN; i++)
                {
                    if (_pN == _pYs.Length)
                    {
                        int n = _pN * 2;
                        Array.Resize(ref _pYs, n);
                        Array.Resize(ref _pYe, n);
                        Array.Resize(ref _pT, n);
                        Array.Resize(ref _pB, n);
                    }

                    _pYs[_pN] = _fkYs[i];
                    _pYe[_pN] = _fkYe[i];
                    _pT[_pN] = _fkT[i];
                    _pB[_pN] = _fkB[i];
                    _pN++;
                }

                ClearRecord();
                row.FkCount = count;
                row.H = h;
                row.LastH = last ? balancedRowH : double.NaN;
                row.OutY = cursor;
                colBase += count;
                plan.MaxRowColumns = Math.Max(plan.MaxRowColumns, count);
                if (wrap)
                {
                    int rowsHere = Math.Max(1, (count + inp.Columns - 1) / inp.Columns);
                    double s0 = double.IsNaN(row.FirstH) ? h : row.FirstH;
                    double lastSlot = rowsHere == 1 ? s0 : h;
                    double lastOff = rowsHere == 1 ? 0 : s0 + inp.RowGap + ((rowsHere - 2) * (h + inp.RowGap));
                    // A row before a spanner ends where its content does (balanced); the last row keeps its full height.
                    double lastDraw = !last && !double.IsNaN(balancedRowH) ? Math.Min(balancedRowH, lastSlot) : lastSlot;
                    cursor += lastOff + lastDraw;
                    if (!last && lastDraw < lastSlot - Eps)
                    {
                        row.LastH = balancedRowH;
                    }

                    stripPos = ce;
                }
                else
                {
                    cursor += double.IsNaN(wrapped) ? h : wrapped;
                    phase = nestSpans ? OuterPhase(phase + (double.IsNaN(wrapped) ? h : wrapped), inp.NestH) : 0;
                    stripPos = balancedLast ? inp.StripH : ce;
                    stripReach = Math.Max(stripReach, ce);
                    prevSpanner = false;
                }

                if (!wrap && (!last || spans > 0) && !inp.Nested && h < 1 && ce - cs < 1 && !double.IsInfinity(avail) && avail >= 1)
                {
                    // A row with no in-flow height: positioned boxes in it may still reach into columns as tall as the room left in the
                    // container (Multicol 1 section 7.1; Break 3 section 5.1), which the fragmenter opens once it sees where they end.
                    row.Room = avail;
                    row.RoomStart = _pYs[row.FkStart];
                }
            }
            else if (last && spans > 0 && !wrap && !inp.Nested && !double.IsNaN(inp.Height) && !double.IsInfinity(inp.Height) && inp.Height - cursor >= 1)
            {
                // The last row has no in-flow content; a positioned box in it may reach on into columns as tall as the room left.
                row.Room = inp.Height - cursor;
                row.RoomStart = stripPos;
                row.OutY = cursor;
            }

            if (_rowN == _rows.Length)
            {
                Array.Resize(ref _rows, _rowN * 2);
            }

            _rows[_rowN++] = row;
            if (!last)
            {
                SpannerRecord sp = SpannerAt(r);
                if (wrap)
                {
                    // Multicol 2 section 4.2 and 4.4: a spanner starts at the end of the row above it (or at the next grid row when that
                    // row was full), and what follows starts where the spanner ends, inside a grid row or at the next one.
                    cursor = SnapToRow(cursor, inp.ColHeight, inp.RowGap);
                    double spanPeriod = inp.ColHeight + inp.RowGap;
                    if (spanPeriod > 0 && inp.ColHeight > 0)
                    {
                        // A spanner that does not fit in what is left of the grid row it would start in starts the next one.
                        double rowAt = Math.Floor((cursor + Eps) / spanPeriod) * spanPeriod;
                        double within = cursor - rowAt;
                        if (within > Eps && sp.Bottom - sp.Top > inp.ColHeight - within + Eps)
                        {
                            cursor = rowAt + spanPeriod;
                        }
                    }

                    sp.OutY = cursor;
                    cursor = SnapToRow(cursor + (sp.Bottom - sp.Top), inp.ColHeight, inp.RowGap);
                }
                else
                {
                    // The spanner follows the row above it; floats in that row reach below the spanner's own offset in the strip, so
                    // the gap is never negative (Multicol 1 section 6.1: the spanner is placed after the columns before it).
                    // A rendered legend lies in the fieldset's border, above the content box, where block layout put it.
                    // A negative margin does pull it up over the columns before it (CSS2 section 8.3).
                    double pull = _boxes.Make(_t.BoxOf(sp.Frag)) is var spanning && !spanning.IsNull ? Math.Min(0, MarginPxOf(spanning.Values.MarginTop, inp.ContentW)) : 0;
                    cursor += prevSpanner ? sp.Top - stripPos : Math.Max(Math.Max(pull, -cursor), sp.Top - stripPos);
                    sp.OutY = cursor;
                    cursor += sp.Bottom - sp.Top;
                    if (nestSpans)
                    {
                        // A spanner kept whole that does not fit what is left of the outer column starts the next one.
                        double tall = sp.Bottom - sp.Top;
                        phase = phase + tall > inp.NestH + Eps && tall <= inp.NestH + Eps && KeptWholeSpanner(sp.Frag) ? tall : phase + tall;
                        phase = OuterPhase(phase, inp.NestH);
                    }
                }

                stripPos = sp.Bottom;
                prevSpanner = true;
                if (_spanN == _spans.Length)
                {
                    Array.Resize(ref _spans, _spanN * 2);
                }

                _spans[_spanN++] = sp;
            }
        }

        if (!wrap)
        {
            // What the strip holds below the last spanner; floats of an earlier row can reach below it and are already counted.
            cursor += Math.Max(0, inp.StripH - Math.Max(stripPos, stripReach));
        }

        _inEnd = double.PositiveInfinity;
        plan.OutH = cursor;
        plan.Columns = colBase;
        if (inp.Nested && spans > 0 && !wrap || inp.CutRows && wrap)
        {
            if (_nm.Length <= inp.Frag)
            {
                Array.Resize(ref _nm, Math.Max(inp.Frag + 1, _nm.Length * 2));
            }

            _nm[inp.Frag] = -(_planN + 1);
            _nmUsed = true;
        }

        _leadTop = double.NegativeInfinity;
        _plans[_planN++] = plan;
        return cursor;
    }

    // Whether every one of the count columns after the first starts at a forced break.
    private bool AllForced(int c0, int c1, int count, double contentEnd)
    {
        int forced = 0;
        for (int i = c0; i < c1; i++)
        {
            forced += _c[i].Forced && (_c[i].Bits & BreakBits.Unfolded) == 0 && _c[i].Ye < contentEnd - Eps ? 1 : 0;
        }

        return forced >= count - 1;
    }

    // The heights and offsets of the rows the recorded columns make, perRow to a row. Returns the height of all rows with their gaps.
    private double NoteUnevenRows(ref RowRecord row, int perRow, double gap, out double firstHeight)
    {
        row.Uneven = _unevenN + 1;
        double top = 0;
        firstHeight = 0;
        for (int first = 0; first < _fkN; first += perRow)
        {
            double height = 0;
            for (int k = first; k < Math.Min(_fkN, first + perRow); k++)
            {
                height = Math.Max(height, _fkYe[k] - _fkYs[k] + _fkT[k] + _fkB[k]);
            }

            if (_unevenN == _uneven.Length)
            {
                Array.Resize(ref _uneven, Math.Max(8, _unevenN * 2));
            }

            _uneven[_unevenN++] = (top, height);
            firstHeight = first == 0 ? height : firstHeight;
            top += height + gap;
        }

        return top - gap;
    }

    // Slices the nested container's content into rows of columns (see NestedRowSize for the heights; auto: the first row first tall and the
    // later ones rest tall), balancing the row that ends the content when asked, and leaves the fragmentainers recorded. cost is the worst
    // rule the cut breaks: 0 none, 1 orphans or widows, 2 an avoid rule, 3 content that does not fit.
    private void NestedSlice(double first, double rest, double spec, int cols, bool balance, double ce, out int cost, out double balancedH, bool emptyOk = true)
    {
        bool definite = !double.IsNaN(spec);
        // Rows past the container's height (overflow) are as tall as the outer columns, so one more row of that size ends the list.
        int rows = definite ? Math.Min(NestedRows(first, rest, spec), 256) : 1;
        int n = definite ? rows * cols : cols + 1;
        if (_nestSizes.Length < n)
        {
            _nestSizes = new double[n];
        }

        if (definite)
        {
            for (int r = 0; r < rows; r++)
            {
                double h = NestedRowSize(r, first, rest, spec);
                for (int c = 0; c < cols; c++)
                {
                    _nestSizes[(r * cols) + c] = h;
                }
            }
        }
        else
        {
            for (int i = 0; i < cols; i++)
            {
                _nestSizes[i] = first;
            }

            _nestSizes[cols] = rest;
        }

        ClearRecord();
        _emptyOk = emptyOk;
        _nestMode = true;
        _nestTail = 0;
        _monoH = emptyOk ? rest : 0; // content that fits a whole outer column is moved to one, not cut
        SliceResult res = Slice(0, CandidateCount, 0, ce, new ReadOnlySpan<double>(_nestSizes, 0, n), int.MaxValue, true);
        _emptyOk = false;
        balancedH = double.NaN;
        // Content that overflows the rows of a definite height leaves nothing to balance: the columns keep the height of their row.
        if (balance && _fkN > 0 && (!definite || _fkN <= rows * cols))
        {
            // Multicol 1 section 7: the columns of the row that ends the content are balanced, within the room the outer column leaves.
            int lastRow = (_fkN - 1) / cols;
            int firstOfLast = lastRow * cols;
            double ys = firstOfLast == 0 ? 0 : _fkYs[firstOfLast];
            double cap = definite ? NestedRowSize(lastRow, first, rest, spec) : (firstOfLast == 0 ? first : rest);
            double hb = Balance(0, CandidateCount, ys, ce, cols, cap);
            if (hb < cap - Eps)
            {
                _fkN = firstOfLast;
                res = Slice(0, CandidateCount, ys, ce, hb, int.MaxValue, true);
                balancedH = hb;
            }
        }

        _monoH = 0;
        _nestMode = false;
        cost = res.Overflow ? 4 : res.MaxLevel;
        _firstColumnCost = res.Overflow ? 4 : res.FirstColumnLevel;
        // Content that does not fit a whole outer column, cut or not.
        _nestedDidNotFit |= res.Overflow || res.MaxExtent > rest + Eps;
    }

    // Multicol 1 section 7 with Multicol 2 section 4.4: the outer container balances the last row of its grid, so the rows of nested
    // columns that fall in it share what is left among all their columns. The rows before it are full outer columns. Returns one
    // more than the first such row, or 0 when the content does not get shorter.
    private int BalanceOuterRow(double rest, int cols, int outerRow, double ce, ref double balancedH)
    {
        int rows = (_fkN + cols - 1) / cols;
        int start = (rows - 1) / outerRow * outerRow;
        if ((long)cols * outerRow > 4096)
        {
            return 0;
        }

        double ys = start == 0 ? 0 : _fkYs[start * cols];
        _nestMode = true;
        double h = Balance(0, CandidateCount, ys, ce, cols * outerRow, rest);
        int tail = 0;
        if (h < rest - Eps)
        {
            _fkN = start * cols;
            Slice(0, CandidateCount, ys, ce, h, int.MaxValue, true);
            balancedH = h;
            tail = start + 1;
        }

        _nestMode = false;
        return tail;
    }

    // Where in an outer column of the given height a position falls; the very end of one is the start of the next.
    private static double OuterPhase(double y, double height)
    {
        double phase = Math.Max(0, y - (Math.Floor((Math.Max(0, y) + Eps) / height) * height));
        return phase < Eps ? 0 : phase;
    }

    // A row of a nested container with spanners that does not fit the room left in the outer column: its columns are that tall, and
    // further rows of columns, as tall as the outer columns, follow in the next ones; the row where the content ends is balanced
    // (Multicol 1 section 7). Returns the height of the rows, which are recorded as the row's uneven sub-rows.
    private double SliceNestedRows(ref RowRecord row, in PlanInput inp, int c0, int c1, double rs, double ce, double room, double specLeft, bool balance)
    {
        int cols = Math.Min(Math.Max(1, inp.Columns), 4096);
        double rest = Math.Max(1, inp.NestH);
        bool definite = specLeft > Eps;
        room = Math.Max(1, definite ? Math.Min(room, specLeft) : room);
        int rows = definite ? Math.Min(NestedRows(room, rest, specLeft), 4096 / cols) : 1;
        int n = definite ? Math.Max(1, rows) * cols : cols + 1;
        if (_nestSizes.Length < n)
        {
            _nestSizes = new double[n];
        }

        for (int i = 0; i < n; i++)
        {
            _nestSizes[i] = definite ? NestedRowSize(i / cols, room, rest, specLeft) : i < cols ? room : rest;
        }

        ClearRecord();
        _emptyOk = true;
        _nestMode = true;
        _monoH = rest;
        Slice(c0, c1, rs, ce, new ReadOnlySpan<double>(_nestSizes, 0, n), int.MaxValue, true);
        _emptyOk = false;
        double lastHeight = double.NaN;
        if (_fkN > 0)
        {
            int lastRow = (_fkN - 1) / cols;
            int first = lastRow * cols;
            double ys = first == 0 ? rs : _fkYs[first];
            double cap = definite ? NestedRowSize(lastRow, room, rest, specLeft) : lastRow == 0 ? room : rest;
            if (balance)
            {
                double hb = Math.Min(Balance(c0, c1, ys, ce, cols, cap), cap);
                _fkN = first;
                _skipStartForced = first > 0;
                Slice(c0, c1, ys, ce, hb, int.MaxValue, true);
                _skipStartForced = false;
                lastHeight = hb;
            }
            else if (!definite)
            {
                double tallest = 0;
                for (int k = first; k < _fkN; k++)
                {
                    tallest = Math.Max(tallest, _fkYe[k] - _fkYs[k] + _fkT[k] + _fkB[k]);
                }

                lastHeight = Math.Min(cap, tallest);
            }
        }

        _monoH = 0;
        _nestMode = false;
        row.Uneven = _unevenN + 1;
        double top = 0;
        int count = Math.Max(1, (_fkN + cols - 1) / cols);
        for (int s = 0; s < count; s++)
        {
            double height = definite ? NestedRowSize(s, room, rest, specLeft) : s == 0 ? room : rest;
            if (s == count - 1 && !double.IsNaN(lastHeight))
            {
                height = lastHeight;
            }

            if (_unevenN == _uneven.Length)
            {
                Array.Resize(ref _uneven, Math.Max(8, _unevenN * 2));
            }

            _uneven[_unevenN++] = (top, height);
            top += height;
        }

        return top;
    }

    // The worst rule broken by the cut that ends the first column of the nested container last sliced.
    private int _firstColumnCost;

    private bool FirstRowEmpty(int cols)
    {
        int empty = 0;
        while (empty < cols && empty < _fkN && _fkYe[empty] - _fkYs[empty] < Eps)
        {
            empty++;
        }

        return empty == cols && _fkN > cols;
    }

    // The columns planned for the container with fragment frag, when they are all the same height after the first: where the content box
    // starts below the fragment's top, the height of the first column and of the later ones.
    internal bool TryColumnsOf(int frag, out double contentTop, out double first, out double rest)
    {
        contentTop = first = rest = 0;
        for (int i = _planN - 1, seen = 0; i >= 0 && seen < 256; i--, seen++)
        {
            ref readonly PlanRecord plan = ref _plans[i];
            if (plan.Frag != frag)
            {
                continue;
            }

            if (plan.RowCount != 1 || plan.SpanCount != 0 || (plan.Balanced && !plan.DefiniteH) || (plan.Wrap && !plan.Nested))
            {
                return false;
            }

            contentTop = plan.ContentTop;
            first = plan.Nested ? plan.FirstH : _rows[plan.RowStart].H;
            rest = plan.Nested ? plan.RestH : first;
            return first >= 1 && rest >= 1 && !double.IsInfinity(rest);
        }

        return false;
    }

    internal bool IsNested(int frag) => frag < _nm.Length && _nm[frag] > 0;

    // A container with spanners inside a column-filling container: its rows of columns and its spanners are what the outer columns cut.
    internal bool IsSpanNested(int frag) => frag < _nm.Length && _nm[frag] < 0;

    /// <summary>
    /// Plans a container nested in a column-filling container (Fragmentation 3 §4.4, Multicol 1 §8): the first row of columns is as tall
    /// as the room left in the outer column, later rows as tall as the outer columns, and a column that would only hold content that
    /// cannot be cut where it stands stays empty so the content starts the next, taller row.
    /// </summary>
    private double PlanNested(in PlanInput inp)
    {
        int cols = inp.Columns;
        double cs = RowFirst(0), ce = Math.Max(cs, RowLast(0));
        double first = Math.Max(1, inp.NestFirstH), rest = Math.Max(1, inp.NestH);
        double spec = inp.NestSpecH;
        bool definite = !double.IsNaN(spec);
        if (definite)
        {
            first = Math.Min(first, Math.Max(1, spec));
        }

        NestedSlice(first, rest, spec, cols, inp.Balance, ce, out int cost, out double balancedH);
        if (inp.NestAvoidBefore && first < rest - Eps && FirstRowEmpty(cols))
        {
            // Leaving the whole first row empty is a break before the container, which is to be avoided: cutting the content where it
            // stands breaks a rule of the same rank at worst and is then preferred (Fragmentation 3 section 4.4).
            NestedSlice(first, rest, spec, cols, inp.Balance, ce, out int cutCost, out double cutBalanced, false);
            if (cutCost <= 2)
            {
                cost = cutCost;
                balancedH = cutBalanced;
            }
            else
            {
                NestedSlice(first, rest, spec, cols, inp.Balance, ce, out cost, out balancedH);
            }
        }

        double lead = 0;
        bool pushed = false;
        // Only a rule broken where the first column ends is a reason to start further on: a later column is cut as best it can be.
        if (first < rest - Eps && cost > 0 && _firstColumnCost > 0)
        {
            // Fragmentation 3 section 4.4: breaking before the container is a break between siblings, so when the first row cannot be cut
            // without breaking a rule (or at all) and the whole of the next outer column can, the container starts there instead.
            int costBefore = inp.NestAvoidBefore ? 2 : 0;
            if (costBefore < cost)
            {
                NestedSlice(rest, rest, spec, cols, inp.Balance, ce, out int cost2, out double balanced2);
                if (Math.Max(costBefore, cost2) < cost)
                {
                    pushed = true;
                    first = rest;
                    balancedH = balanced2;
                }
                else
                {
                    NestedSlice(first, rest, spec, cols, inp.Balance, ce, out _, out balancedH);
                }
            }
        }

        int tail = 0;
        if (inp.NestOuterRow > 1 && inp.Balance && !definite && _fkN > 0)
        {
            tail = BalanceOuterRow(rest, cols, inp.NestOuterRow, ce, ref balancedH);
        }

        int count = _fkN;
        if (!definite && _oofEnd > ce + Eps && count > 0 && count < MaxFragmentainers)
        {
            // Overflow of a fixed-height box inside the flow continues in the columns that follow the last one (CSS Break 3 section 5.1).
            int last = count - 1;
            double lastSize = !double.IsNaN(balancedH) ? balancedH : (last < cols ? first : rest);
            double limit = _fkYs[last] + lastSize - _fkT[last];
            if (_oofEnd > limit + Eps)
            {
                _fkYe[last] = limit;
                while (limit < _oofEnd - Eps && _fkN < MaxFragmentainers)
                {
                    double ye = Math.Min(limit + rest, _oofEnd);
                    Record(limit, ye, 0, 0);
                    limit += rest;
                }

                count = _fkN;
            }
        }

        int contentRows = Math.Max(1, (count + cols - 1) / cols);
        int subRows = contentRows;
        double colLastH;
        double total;
        if (definite)
        {
            // A definite block size is cut into rows by the outer columns whether or not content fills them; the columns of the row that
            // ends the content are as tall as the row, or balanced within it.
            subRows = NestedRows(first, rest, spec);
            contentRows = Math.Min(contentRows, subRows);
            colLastH = double.IsNaN(balancedH) ? NestedRowSize(contentRows - 1, first, rest, spec) : balancedH;
            total = lead + spec;
        }
        else
        {
            // A column cut because the room ran out reaches the bottom of the outer column; only the column that ends the content, and
            // columns cut by a forced break, are as tall as their content.
            double lastExt = 0;
            double lastCap = contentRows == 1 ? first : rest;
            for (int i = (contentRows - 1) * cols; i < count; i++)
            {
                bool open = i < count - 1 && !_fkForced[i];
                lastExt = Math.Max(lastExt, open && double.IsNaN(balancedH) ? lastCap : _fkYe[i] - _fkYs[i] + _fkT[i] + _fkB[i]);
            }

            colLastH = Math.Min(lastCap, double.IsNaN(balancedH) ? lastExt : Math.Max(balancedH, lastExt));
            // min-height makes the container taller than its content; the extra room is in its last row of columns.
            double before = lead + (contentRows == 1 ? 0 : first + ((contentRows - 2) * rest));
            if (tail > 0)
            {
                before = lead + (tail == 1 ? 0 : first + ((tail - 2) * rest)) + ((contentRows - tail) * balancedH);
            }

            colLastH = Math.Min(lastCap, Math.Max(colLastH, inp.NestMinH - before));
            total = before + colLastH + Math.Max(0, inp.StripH - ce);
            if (inp.NestOof && ce - cs < 1)
            {
                // With nothing in the flow the columns still have the outer column's room for positioned content to be cut by
                // (CSS Break 3 section 5.1); they add nothing to the container's height.
                colLastH = lastCap;
            }
        }

        if (_pN + count > _pYs.Length)
        {
            int n = Math.Max(_pN + count, _pYs.Length * 2);
            Array.Resize(ref _pYs, n);
            Array.Resize(ref _pYe, n);
            Array.Resize(ref _pT, n);
            Array.Resize(ref _pB, n);
        }

        var row = new RowRecord { FkStart = _pN, FkCount = count, H = definite ? NestedRowSize(subRows - 1, first, rest, spec) : rest, OutY = 0, ColBase = 0 };
        for (int i = 0; i < count; i++)
        {
            _pYs[_pN] = _fkYs[i];
            _pYe[_pN] = _fkYe[i];
            _pT[_pN] = _fkT[i];
            _pB[_pN] = _fkB[i];
            _pN++;
        }

        ClearRecord();
        if (_planN == _plans.Length)
        {
            Array.Resize(ref _plans, _planN * 2);
        }

        if (_rowN == _rows.Length)
        {
            Array.Resize(ref _rows, _rowN * 2);
        }

        var plan = new PlanRecord
        {
            Frag = inp.Frag,
            Repeats = _repeats.Count > 0 ? [.. _repeats] : null,
            ContentLeft = inp.ContentLeft,
            ContentTop = inp.ContentTop,
            ColW = inp.ColW,
            Stride = inp.Stride,
            ContentW = inp.ContentW,
            Rtl = inp.Rtl,
            RowStart = _rowN,
            RowCount = 1,
            SpanStart = _spanN,
            SpanCount = 0,
            Balanced = false,
            Wrap = true,
            PerRow = cols,
            RowGap = 0,
            Nested = true,
            Lead = lead,
            Definite = definite,
            PushBefore = pushed,
            FirstH = first,
            RestH = rest,
            LastH = colLastH,
            ContentRows = contentRows,
            SubRows = subRows,
            Tail = tail,
            OutH = total,
            Columns = count,
            MaxRowColumns = count,
        };
        _rows[_rowN++] = row;
        if (_nm.Length <= inp.Frag)
        {
            Array.Resize(ref _nm, Math.Max(inp.Frag + 1, _nm.Length * 2));
        }

        _nm[inp.Frag] = _planN + 1;
        _nmUsed = true;
        _plans[_planN++] = plan;
        return total;
    }

    // The rows a block size of spec makes when the first row is first tall and the others rest tall, and the size of row r.
    private static int NestedRows(double first, double rest, double spec) =>
        spec <= first + Eps ? 1 : (int)Math.Min(1_000_000, 1 + Math.Ceiling(((spec - first) / rest) - Eps));

    private static double NestedRowSize(int r, double first, double rest, double spec)
    {
        double start = r == 0 ? 0 : first + ((r - 1) * rest);
        if (r > 0 && start >= spec - Eps)
        {
            return rest; // content past the container's height overflows into further rows
        }

        return Math.Max(1, Math.Min(r == 0 ? first : rest, spec - start));
    }

}

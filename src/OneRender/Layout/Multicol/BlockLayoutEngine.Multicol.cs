using OneRender.Style;
using OneRender.Tree;

namespace OneRender.Layout;

public sealed partial class BlockLayoutEngine
{
    /// <summary>The most columns a multi-column container uses in one row (Multicol 1 §3.4 lets a user agent cap the count).</summary>
    internal const int MaxColumns = 10_000;

    // Made by the first multi-column box: its working arrays are some 30 KB, which a document without one does not need.
    private Fragmenter? _fragMade;
    private Fragmenter _frag => _fragMade ??= new();

    // Multicol 1 section 2: the column properties apply to block containers, table cells and captions among them; a table box
    // and the other layout modes' containers are not block containers.
    private static bool HoldsColumns(FormattingContext context) =>
        context is FormattingContext.Block or FormattingContext.FlowRoot or FormattingContext.TableCell or FormattingContext.TableCaption;

    /// <summary>
    /// Multicol 1 §3.4: the used column count and width for a container whose content box is <paramref name="available"/> wide.
    /// <c>column-gap: normal</c> is 1em (§4.1).
    /// </summary>
    internal static void ResolveColumns(in ComputedValues v, double available, out double colWidth, out double gap, out int count)
    {
        Length g = v.ColumnGap;
        gap = g.Kind switch
        {
            LengthKind.Normal => v.FontSize,
            LengthKind.Px or LengthKind.Percent or LengthKind.Calc => g.Resolve(available),
            _ => 0,
        };
        if (double.IsNaN(gap) || gap < 0)
        {
            gap = 0;
        }

        double w = Math.Max(0, available);
        int n;
        if (v.ColumnWidth.Kind != LengthKind.Auto)
        {
            // Multicol 1 section 3.1: used column widths are at least 1px.
            double cw = Math.Max(1, v.ColumnWidth.Value);
            double denom = cw + gap;
            double fit = denom > 0 ? Math.Floor((w + gap) / denom) : MaxColumns;
            n = (int)Math.Clamp(fit, 1, MaxColumns);
            if (v.ColumnCount > 0)
            {
                n = Math.Min(n, v.ColumnCount);
            }
        }
        else
        {
            n = Math.Clamp(v.ColumnCount, 1, MaxColumns);
        }

        count = n;
        colWidth = Math.Max(0, (w - ((n - 1) * gap)) / n);
    }

    /// <summary>
    /// Multicol 1 section 6.1: whether a <c>column-span: all</c> box opened in frame <paramref name="pi"/> spans a multi-column container:
    /// the frames between them are in-flow block containers that start no formatting context of their own (a float, flex item, scroll
    /// container or flow root keeps the span inside it). Returns the container's frame.
    /// </summary>
    private bool SpannerContainer(int pi, out int mcIndex)
    {
        mcIndex = -1;
        for (int j = pi; j >= 0; j--)
        {
            ref Frame f = ref _frames[j];
            if ((f.Flags & FrameFlags.Multicol) != 0)
            {
                mcIndex = j;
                return j < pi;
            }

            if ((f.Flags & (FrameFlags.Float | FrameFlags.Flex | FrameFlags.ScrollContainer | FrameFlags.Marker)) != 0 || f.Box < 0 || !Fragmenter.SpanPasses(_boxes.Make(f.Box)))
            {
                return false;
            }
        }

        return false;
    }

    // Whether the in-flow box before this one is a spanner. A few boxes out of flow between them are passed over.
    private static bool FollowsSpanner(Box box)
    {
        Box before = box.PreviousSibling;
        for (int steps = 0; !before.IsNull && steps < 8; before = before.PreviousSibling, steps++)
        {
            if ((before.Flags & BoxTraits.OutOfFlow) == 0)
            {
                return before.Values.ColumnSpan == ColumnSpanKind.All;
            }
        }

        return false;
    }

    private static void MulticolOpen(ref Frame nf, in ComputedValues v, double contentW)
    {
        ResolveColumns(in v, contentW, out double colW, out double gap, out int count);
        nf.Flags |= FrameFlags.Multicol;
        nf.McFullW = contentW;
        nf.McColW = colW;
        nf.McGap = gap;
        nf.McCount = count;
        nf.ContentWidth = colW;
    }

    /// <summary>
    /// Closes a multi-column container: plans its columns from the strip laid out at column width, and returns the content height.
    /// The fragment tree is rewritten after the whole layout is done (see <see cref="ApplyColumns"/>).
    /// </summary>
    private double MulticolClose(int ti)
    {
        ref Frame t = ref _frames[ti];
        double strip = t.Cursor + _pos + _neg;
        _pos = _neg = 0;
        _clearedRun = false;
        if (_bsp > 0)
        {
            strip = Math.Max(strip, _bfcs[_bsp - 1].MaxBottom);
        }

        strip = Math.Max(0, strip);
        ref readonly ComputedValues v = ref _boxes.Make(t.Box).Values;
        double height = t.SpecH;
        if (double.IsNaN(height) && !double.IsInfinity(t.MaxH))
        {
            height = t.MaxH;
        }

        // CSS 2.2 section 17.5.3: a table cell's height is a minimum for its row, so balanced columns are as tall as their content asks,
        // however small the height; a taller one is applied to the cell by the row.
        bool balancedCell = _boxes.Make(t.Box).Context == FormattingContext.TableCell && v.ColumnFill == ColumnFillKind.Balance && v.ColumnHeight.Kind != LengthKind.Px && v.ColumnWrap != ColumnWrapKind.Wrap;
        if (balancedCell)
        {
            height = double.NaN;
        }

        // Multicol 2 section 4.2 and 4.4: a set column-height fixes the columns' block size and column-wrap (auto: wrap) puts overflow
        // columns in new rows below; without column-height a wrapping container with a definite height uses that height for its
        // columns (the open question in section 4.4 resolves to the available space).
        double colHeight = double.NaN;
        bool wrap = false;
        if (v.ColumnHeight.Kind == LengthKind.Px)
        {
            colHeight = Math.Max(0, v.ColumnHeight.Value);
            wrap = v.ColumnWrap != ColumnWrapKind.Nowrap;
        }
        else if (v.ColumnWrap == ColumnWrapKind.Wrap && !double.IsNaN(height) && !double.IsInfinity(height))
        {
            colHeight = height;
            wrap = true;
        }

        double rowGap = v.RowGap.Kind switch
        {
            LengthKind.Normal => v.FontSize,
            LengthKind.Px or LengthKind.Percent or LengthKind.Calc => v.RowGap.Resolve(double.NaN),
            _ => 0,
        };
        if (double.IsNaN(rowGap) || rowGap < 0)
        {
            rowGap = 0;
        }

        bool rtl = (t.Flags & FrameFlags.Rtl) != 0;
        var input = new PlanInput
        {
            Frag = t.Frag,
            Box = t.Box,
            ContentLeft = t.ContentLeft,
            ContentTop = t.ContentTop,
            ColW = t.McColW,
            Stride = t.McColW + t.McGap,
            ContentW = t.McFullW,
            Rtl = rtl,
            Columns = t.McCount,
            Balance = v.ColumnFill == ColumnFillKind.Balance,
            Height = height,
            HeightIsMax = double.IsNaN(t.SpecH) && !double.IsNaN(height) && double.IsNaN(colHeight),
            StripH = strip,
            ColHeight = colHeight,
            Wrap = wrap,
            RowGap = rowGap,
        };
        // Multicol 1 section 7: columns are filled in order only where their length is constrained. Inside a container that is still
        // looking for its own height nothing constrains it, so the columns are balanced.
        input.Balance |= double.IsNaN(height) && double.IsNaN(colHeight) && BalancesToItsContent(_boxes.Make(t.Box));
        if (double.IsNaN(colHeight) && NestedContext(ti, out double firstH, out double outerH))
        {
            input.Nested = true;
            input.NestOof = HasPositionedDescendant(_boxes.Make(_frames[ti].Box));
            input.NestFirstH = firstH;
            input.NestH = outerH;
            input.NestOuterRow = BalancedOuterRow(ti, firstH, outerH);
            if (v.BoxDecorationBreak == BoxDecorationBreakKind.Clone)
            {
                // Break 3 section 5.4: every fragment has its own border and padding, which its columns leave room for.
                Fragment own = FragmentAt(in t);
                if (!own.IsNull)
                {
                    Insets border = _out.BorderOf(own.Index), padding = _out.PaddingOf(own.Index);
                    double top = border.Top + padding.Top, bottom = border.Bottom + padding.Bottom;
                    input.NestFirstH = Math.Max(1, firstH - bottom);
                    input.NestH = Math.Max(1, outerH - top - bottom);
                }
            }

            input.NestMinH = t.MinH;
            input.NestSpecH = t.SpecH;
            input.NestAvoidBefore = v.BreakBefore is BreakKind.Avoid or BreakKind.AvoidColumn;
            if (_boxes.Make(t.Box).Context == FormattingContext.TableCell && !double.IsNaN(t.SpecH))
            {
                // CSS2 section 17.5.3: a cell's height is a minimum, so it does not limit the columns and max-height does not apply.
                input.Height = double.NaN;
                input.HeightIsMax = false;
                input.NestSpecH = double.NaN;
                input.NestMinH = t.SpecH;
            }
        }

        input.CutRows = wrap && NestedContext(ti, out _, out _);
        input.WrapForced = v.ColumnWrap == ColumnWrapKind.Wrap && double.IsNaN(colHeight) && !input.Nested;

        double outH = _frag.Plan(_out, in input, _token);
        PlanRecord plan = _frag.PlanAt((_fragMade?.PlanCount ?? 0) - 1);
        // Multicol 1 with Box Alignment 3 section 9.1: the container's baseline comes from the columns, not from the strip they are cut from.
        double columnBaseline = _frag.FirstBaseline(_out, in plan);
        if (!double.IsNaN(columnBaseline))
        {
            t.FirstBaseline = t.ContentTop + columnBaseline;
        }

        double firstRow = _frag.FirstRowHeight(in plan);
        if (plan.RowCount == 1)
        {
            double share = Math.Ceiling(strip / Math.Max(1, t.McCount));
            _frag.NoteColumnHeight(t.Box, firstRow, double.IsNaN(height) ? share : Math.Min(share, height));
        }

        if (v.Ext.Continue == 1 && !double.IsNaN(firstRow) && double.IsNaN(t.SpecH))
        {
            // continue: discard drops the rows below the first, so the container ends with the first row's columns.
            outH = Math.Min(outH, firstRow);
        }

        double contentH = !double.IsNaN(t.SpecH) ? (plan.Nested ? outH : t.SpecH) : Math.Max(t.MinH, Math.Min(t.MaxH, outH));
        if (balancedCell)
        {
            // A cell is at least as tall as its columns; max-height has no meaning on it (CSS 2.2 section 10.7).
            contentH = Math.Max(outH, double.IsNaN(t.SpecH) ? t.MinH : t.SpecH);
        }

        // The strip is as tall as all the columns together; the container's overflow is its columns, which can stick out sideways.
        t.OvT = 0;
        t.OvB = 0;
        t.OvL = 0;
        t.OvR = t.W;
        int cols = Math.Max(plan.Wrap ? Math.Min(plan.Columns, t.McCount) : plan.MaxRowColumns, 1);
        if (rtl)
        {
            t.OvL = Math.Min(0, t.ContentLeft + t.McFullW - t.McColW - ((cols - 1) * (t.McColW + t.McGap)));
        }
        else
        {
            t.OvR = Math.Max(t.W, t.ContentLeft + ((cols - 1) * (t.McColW + t.McGap)) + t.McColW);
        }

        return contentH;
    }

    // The number of columns in a row of the outer container when it wraps rows of a set column height, balances the last of them and
    // holds nothing but the container at frame ti, which starts at the top of a column; 0 otherwise.
    private int BalancedOuterRow(int ti, double firstH, double outerH)
    {
        Box box = _boxes.Make(_frames[ti].Box);
        Box parent = box.Parent;
        if (firstH < outerH - Fragmenter.Eps || parent.IsNull || !parent.Values.IsMulticol || parent.FirstChild.Index != box.Index || !box.NextSibling.IsNull)
        {
            return 0;
        }

        ref readonly ComputedValues v = ref parent.Values;
        if (v.ColumnHeight.Kind != LengthKind.Px || v.ColumnWrap == ColumnWrapKind.Nowrap || v.ColumnFill != ColumnFillKind.Balance)
        {
            return 0;
        }

        for (int j = ti - 1; j >= 0; j--)
        {
            if (_frames[j].Box == parent.Index)
            {
                return (_frames[j].Flags & FrameFlags.Multicol) != 0 ? _frames[j].McCount : 0;
            }
        }

        return 0;
    }

    // Whether the nearest multi-column container around this one balances columns of a height that only its content gives.
    private static bool BalancesToItsContent(Box box)
    {
        int steps = 0;
        for (Box p = box.Parent; !p.IsNull && ++steps <= 64; p = p.Parent)
        {
            if (p.Values.IsMulticol)
            {
                ref readonly ComputedValues v = ref p.Values;
                return v.ColumnFill == ColumnFillKind.Balance && v.Height.Kind == LengthKind.Auto && v.MaxHeight.Kind is LengthKind.Auto or LengthKind.None
                    && v.ColumnHeight.Kind != LengthKind.Px;
            }
        }

        return false;
    }

    // Whether the container holds absolutely positioned boxes, which may reach columns its flow does not.
    private static bool HasPositionedDescendant(Box root) => HasDescendant(root, false);

    // A positioned box, or with columns set a multi-column container, anywhere inside root.
    private static bool HasDescendant(Box root, bool columns)
    {
        Box b = root.FirstChild;
        int steps = 0;
        while (!b.IsNull && ++steps <= 20_000)
        {
            if (columns ? b.Values.IsMulticol : (b.Flags & BoxTraits.OutOfFlow) != 0 && b.Values.Floating == FloatKind.None)
            {
                return true;
            }

            Box next = b.FirstChild;
            while (next.IsNull)
            {
                if (b.Index == root.Index)
                {
                    return false;
                }

                next = b.NextSibling;
                if (next.IsNull)
                {
                    b = b.Parent;
                    if (b.IsNull || b.Index == root.Index)
                    {
                        return false;
                    }
                }
            }

            b = next;
        }

        return !b.IsNull;
    }

    /// <summary>
    /// Fragmentation 3 section 4, Multicol 1 section 8: whether the multi-column container at frame <paramref name="ti"/> sits in the in-flow
    /// content of a column-filling container whose columns have a definite height, and if so how much room is left in the outer column
    /// where its content starts and how tall the outer columns are. The position is the one the strip gives; a break the outer container
    /// takes early (before content that must not split) is not accounted for.
    /// </summary>
    // Multicol 1 section 7.1: where a container has no block size of its own, its columns on pages are no taller than the room left on the
    // page, and each page holds its own row of columns (balanced on the last one unless column-fill is auto). The pages then act as the rows
    // of an outer fragmentation context.
    private bool PagedFillContext(int ti, out double firstH, out double outerH)
    {
        firstH = outerH = 0;
        double page = _out.PageBlockSize;
        ref Frame t = ref _frames[ti];
        ref readonly ComputedValues v = ref _boxes.Make(t.Box).Values;
        if (page < 1 || v.ColumnHeight.Kind == LengthKind.Px || !double.IsNaN(t.SpecH) || !double.IsInfinity(t.MaxH)
            || HasPositionedDescendant(_boxes.Make(t.Box))
            // Balanced columns around more columns are not cut at page ends yet: the inner ones would be balanced for the wrong height.
            || (v.ColumnFill != ColumnFillKind.Auto && HasDescendant(_boxes.Make(t.Box), true)))
        {
            return false;
        }

        double y = t.ContentTop;
        for (int j = 1; j <= ti; j++)
        {
            y += _frames[j].Y;
        }

        double used = Math.Max(0, y - (Math.Floor((y + Fragmenter.Eps) / page) * page));
        firstH = page - used;
        outerH = page;
        return true;
    }

    private const int MaxNestedContexts = 8;

    private bool NestedContext(int ti, out double firstH, out double outerH) => NestedContext(ti, 0, out firstH, out outerH);

    // depth counts the containers already climbed through, which is bounded so that deep nesting stays cheap.
    private bool NestedContext(int ti, int depth, out double firstH, out double outerH)
    {
        firstH = outerH = 0;
        int m = -1;
        int oof = -1;
        double spacing = 0;
        bool inFlexItem = false;
        for (int j = ti; j >= 0; j--)
        {
            ref Frame f = ref _frames[j];
            if (j < ti && (f.Flags & FrameFlags.Multicol) != 0)
            {
                m = j;
                break;
            }

            // A flex container's first item starts where the container's content does, so it is placed like a first block child.
            bool flexStart = j < ti && (f.Flags & FrameFlags.Flex) != 0 && f.Box >= 0 && StartsFlexContainer(_frames[j + 1].Box, _boxes.Make(f.Box));
            // The root of the flow: no multi-column container holds this one.
            if (j == 0 && f.Box < 0)
            {
                break;
            }

            FrameFlags blocking = FrameFlags.Float | FrameFlags.ScrollContainer | FrameFlags.TopPending | FrameFlags.Marker | (flexStart ? 0 : FrameFlags.Flex);
            if ((f.Flags & blocking) != 0 || f.Box < 0)
            {
                return false;
            }

            Box b = _boxes.Make(f.Box);
            if (flexStart)
            {
                inFlexItem = true;
                continue;
            }

            if (b.Context == FormattingContext.TableCell)
            {
                // The cell's table lies beyond the frame that stands for its row. Where a cell of the first row starts is known before the
                // rows are sized: below the table's edge and one spacing.
                int k = j - 1;
                while (k > 0 && _frames[k].Box < 0)
                {
                    k--;
                }

                if (k <= 0 || _boxes.Make(_frames[k].Box) is var table && (table.Context != FormattingContext.Table || !InFirstRow(b, table)))
                {
                    return false;
                }

                spacing = table.Values.BorderCollapse == BorderCollapseKind.Collapse ? 0 : table.Values.BorderSpacingV;
                j = k + 1;
                continue;
            }

            if (b.Context is not (FormattingContext.Block or FormattingContext.FlowRoot or FormattingContext.Table))
            {
                return false;
            }

            if (f.Box == _oofBox)
            {
                oof = j;
                break;
            }

            if ((b.Flags & BoxTraits.OutOfFlow) != 0 || b.Level != BoxLevel.Block)
            {
                return false;
            }
        }

        if (oof >= 0)
        {
            return PositionedContext(oof, ti, out firstH, out outerH);
        }

        if (m < 0)
        {
            return PagedFillContext(ti, out firstH, out outerH);
        }

        ref Frame o = ref _frames[m];
        ref readonly ComputedValues ov = ref _boxes.Make(o.Box).Values;
        double h = double.NaN;
        bool balanced = ov.ColumnFill == ColumnFillKind.Balance && ov.ColumnHeight.Kind != LengthKind.Px
            && !(ov.ColumnWrap == ColumnWrapKind.Wrap && !double.IsNaN(o.SpecH));
        if (balanced)
        {
            // Positioned boxes set how low the nested columns can be, which the cut into outer columns does not see yet.
            if (HasPositionedDescendant(_boxes.Make(_frames[ti].Box)))
            {
                return false;
            }

            // Multicol 1 section 7: the outer columns are as tall as balancing makes them, which a definite height only limits.
            h = _frag.BalancedColumnHeight(o.Box);
        }
        else if (ov.ColumnHeight.Kind == LengthKind.Px)
        {
            h = ov.ColumnHeight.Value;
        }
        else if (!double.IsNaN(o.SpecH))
        {
            h = o.SpecH;
        }

        // A container of no height of its own that is nested itself has the columns its own outer container makes: the rows of it
        // are what cuts this one (Multicol 1 section 7 and Break 3 section 2).
        double firstRow = double.NaN;
        if (double.IsNaN(h) && !balanced && depth < MaxNestedContexts && NestedContext(m, depth + 1, out double first, out double rest))
        {
            firstRow = first;
            h = rest;
        }

        if (double.IsNaN(h) || double.IsInfinity(h) || h < 1)
        {
            return false;
        }

        // The container's content top in the outer container's strip (which starts at the outer content box).
        // A frame's Y is measured from its parent's border box, so only the container's own content edge is added to the offsets.
        double y = spacing - o.ContentTop + _frames[ti].ContentTop;
        for (int j = m + 1; j <= ti; j++)
        {
            // A frame without a box stands for a table row, which adds nothing for the first one.
            y += _frames[j].Box < 0 ? 0 : _frames[j].Y;
        }

        double row = h;
        if (!double.IsNaN(firstRow))
        {
            // The first of those rows is only as tall as what its own column has left.
            if (y + Fragmenter.Eps < firstRow)
            {
                row = firstRow;
            }
            else
            {
                y -= firstRow;
            }
        }

        double rem = y - (Math.Floor((y + Fragmenter.Eps) / row) * row);
        if (rem < 0)
        {
            rem = 0;
        }

        // Part of the way down a column, a flex container that cannot start there is not yet moved on as a block is, so its item's
        // columns are only cut by the outer ones where the container starts one.
        if (inFlexItem && rem > Fragmenter.Eps)
        {
            return false;
        }

        firstH = row - rem;
        if (firstH < Fragmenter.Eps)
        {
            firstH = h;
        }

        outerH = h;
        return true;
    }

    // Whether the box is the first item of a flex container that stacks from its start, so nothing comes before it.
    private static bool StartsFlexContainer(int item, Box flex)
    {
        if (item < 0 || flex.Context != FormattingContext.Flex)
        {
            return false;
        }

        ref readonly ComputedValues v = ref flex.Values;
        if (v.FlexDirection is FlexDirectionKind.ColumnReverse or FlexDirectionKind.RowReverse || v.FlexWrap == FlexWrapKind.WrapReverse
            || v.JustifyContent is not (AlignKind.Normal or AlignKind.Start or AlignKind.FlexStart))
        {
            return false;
        }

        Box first = flex.FirstChild;
        return !first.IsNull && first.Index == item && first.Values.Order == 0;
    }

    // Whether the cell lies in the first row of its table: nothing but columns and column groups comes before its row or row group.
    private static bool InFirstRow(Box cell, Box table)
    {
        int steps = 0;
        for (Box b = cell.Parent; !b.IsNull && b.Index != table.Index && ++steps <= 3; b = b.Parent)
        {
            for (Box before = table.FirstChild; b.Parent.Index == table.Index && !before.IsNull && before.Index != b.Index; before = before.NextSibling)
            {
                if (before.Context is FormattingContext.TableRow or FormattingContext.TableRowGroup or FormattingContext.TableHeaderGroup
                    or FormattingContext.TableFooterGroup or FormattingContext.FlowRoot or FormattingContext.Block || ++steps > 1000)
                {
                    return false;
                }
            }

            if (b.Context == FormattingContext.TableRow && b.Parent.Index != table.Index && b.Parent.FirstChild.Index != b.Index)
            {
                return false;
            }
        }

        return true;
    }

    // The positioned box being laid out after the flow (-1 for none), its containing block's fragment and the top of its border box.
    private int _oofBox = -1;
    private int _oofCb;
    private double _oofTop;

    /// <summary>
    /// CSS Position 3 §abspos-breaking: a positioned box is fragmented where its containing block is, so a multi-column container inside one
    /// (frame <paramref name="ti"/>, inside the box's frame <paramref name="oof"/>) has the columns around the containing block as its
    /// outer fragmentainers. They are already planned when the box is laid out.
    /// </summary>
    private bool PositionedContext(int oof, int ti, out double firstH, out double outerH)
    {
        firstH = outerH = 0;
        int holder = _oofCb;
        while (holder >= 0 && !(_out.BoxOf(holder) >= 0 && _boxes.Make(_out.BoxOf(holder)).Values.IsMulticol))
        {
            holder = _out.ParentOf(holder);
        }

        if (holder < 0 || !_frag.TryColumnsOf(holder, out double contentTop, out double first, out double rest))
        {
            return false;
        }

        double y = _oofTop - _oy[holder] - contentTop + _frames[ti].ContentTop;
        for (int j = oof + 1; j <= ti; j++)
        {
            y += _frames[j].Y;
        }

        if (y < first - Fragmenter.Eps)
        {
            firstH = y > 0 ? first - y : first;
        }
        else
        {
            double past = y - first;
            firstH = rest - (past - (Math.Floor((past + Fragmenter.Eps) / rest) * rest));
        }

        outerH = rest;
        return true;
    }

    // Where the plans made while each positioned box was laid out start. Those containers lie inside containers planned before them, so
    // they are cut first, the latest box's before the earlier ones'.
    private readonly List<int> _oofPlans = [];

    private void ApplyColumns()
    {
        if (_fragMade is null)
        {
            return; // nothing was cut into columns
        }

        _frag.ShiftStaticPositioned(_out);
        int end = (_fragMade?.PlanCount ?? 0);
        for (int b = _oofPlans.Count - 1; b >= 0; b--)
        {
            for (int i = _oofPlans[b]; i < end; i++)
            {
                _frag.Apply(_out, i, _token);
            }

            end = Math.Min(end, _oofPlans[b]);
        }

        for (int i = 0; i < end; i++)
        {
            _frag.Apply(_out, i, _token);
        }

        _oofPlans.Clear();

        _frag.ApplyRelative(_out);

        if (_frag.PieceLimitHit)
        {
            _boxes.Styled.Diagnostics.Add(DiagnosticKind.LimitExceeded, "too many column fragments; some boxes are kept whole in one column");
            _frag.ClearLimitFlag();
        }
    }

    /// <summary>
    /// Multicol 1 sizes (no section covers them in level 1): the content of a multi-column container is laid out in columns, so its
    /// min-content width is the number of columns times the content's min-content width plus the gaps, and its max-content width
    /// the same with the max-content width. Without a column count the container is one column wide at its narrowest, and without
    /// a column width a column is as wide as the content needs.
    /// </summary>
    private void MulticolIntrinsic(Box b, ref double min, ref double max, bool spanners = true)
    {
        ref readonly ComputedValues v = ref b.Values;
        if (!v.IsMulticol || !HoldsColumns(b.Context))
        {
            return;
        }

        double gap = v.ColumnGap.Kind switch
        {
            LengthKind.Normal => v.FontSize,
            LengthKind.Px => v.ColumnGap.Value,
            _ => 0,
        };
        gap = Math.Max(0, gap);
        double cw = v.ColumnWidth.Kind == LengthKind.Auto ? 0 : Math.Max(0, v.ColumnWidth.Value);
        int n = Math.Max(1, v.ColumnCount);
        // A given column-width is the column's intrinsic size, whatever the content (it is allowed to overflow the columns); the
        // column-span: all boxes are outside the columns, so the widest of them is a floor for the whole container.
        double colMin = v.ColumnWidth.Kind == LengthKind.Auto ? min : cw;
        double colMax = v.ColumnWidth.Kind == LengthKind.Auto ? max : cw;
        double spanMin = 0, spanMax = 0;
        if (spanners)
        {
            SpannerIntrinsic(b, out spanMin, out spanMax);
        }

        min = Math.Max((n * colMin) + ((n - 1) * gap), spanMin);
        max = Math.Max((n * colMax) + ((n - 1) * gap), spanMax);
    }

    // Spanners further up than this are not looked for, so a deep tree of them cannot make sizing quadratic.
    private const int MaxSpanDepth = 1_000;

    private static bool IsSpanAll(Box b) => b.Kind == BoxKind.Container && b.Level == BoxLevel.Block && b.Values.ColumnSpan == ColumnSpanKind.All;

    // Multicol 1 section 6.1: whether the box spans the columns of a container above it, directly or through blocks a spanner passes.
    // It is then no part of the column content, and neither of the sizes of the blocks in between.
    private static bool SpansColumns(Box b)
    {
        if (!IsSpanAll(b))
        {
            return false;
        }

        Box p = b.Parent;
        for (int depth = 0; !p.IsNull && depth < MaxSpanDepth; depth++, p = p.Parent)
        {
            if (p.Values.IsMulticol)
            {
                return true;
            }

            if (!Fragmenter.SpanPasses(p))
            {
                break;
            }
        }

        return false;
    }

    // The widest of the spanners of a multi-column container, from the sizes already measured for them.
    private void SpannerIntrinsic(Box root, out double min, out double max)
    {
        min = max = 0;
        Box b = root.FirstChild;
        int depth = 0;
        while (!b.IsNull)
        {
            bool descend = false;
            if (IsSpanAll(b) && (b.Flags & BoxTraits.OutOfFlow) == 0)
            {
                if (!double.IsNaN(_minContent[b.Index]))
                {
                    Contribution(b, out double a, out double z);
                    min = Math.Max(min, a);
                    max = Math.Max(max, z);
                }
            }
            else
            {
                descend = depth < MaxSpanDepth && !b.FirstChild.IsNull && !b.Values.HasInlineSizeContainment && Fragmenter.SpanPasses(b);
            }

            if (descend)
            {
                b = b.FirstChild;
                depth++;
                continue;
            }

            while (b.NextSibling.IsNull && depth > 0)
            {
                b = b.Parent;
                depth--;
            }

            b = b.NextSibling;
        }
    }
}

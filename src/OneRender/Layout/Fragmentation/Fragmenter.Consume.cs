using OneRender.Style;
using OneRender.Tree;

namespace OneRender.Layout;

internal sealed partial class Fragmenter
{
    // CSS Break 3 section 4: a forced break uses up what is left of its fragmentainer, and content that overflows a box of a set size is
    // a parallel flow (section 2.1): it is fragmented, but it does not move what follows the box. A strip that is only cut at a forced
    // break shows neither, so where it makes a difference the strip is reshaped before it is cut: what follows a forced break is moved
    // to the start of the next fragmentainer, a box of automatic height grows with it, and one of a set height does not.

    private const int MaxConsumedBreaks = 4096;
    private const int MaxConsumedDepth = 64;

    // The boxes that start after a consumed break, with the strip offset of the fragmentainer each one belongs to, and the boxes before one.
    private readonly Dictionary<int, double> _consumed = [];
    private readonly HashSet<int> _consumedAfter = [];
    private readonly HashSet<int> _masked = [];

    // The boxes around one a break moved: each has a fragment, empty if need be, where that one starts.
    private readonly Dictionary<int, double> _consumedReach = [];

    // The boundaries the consumed breaks of the plan being made fall on; empty for a plan that consumed none.
    private readonly List<double> _consumedAt = [];

    // The members of the frames on the walk's stack, in flow order.
    private readonly List<ConsumeMember> _cm = [];
    private readonly List<ConsumeFrame> _cf = [];
    private readonly List<(int Frag, int Depth)> _cmScan = [];

    // The flex containers whose items this pass placed: unfolding them as well would move the items twice.
    private readonly HashSet<int> _consumedFlex = [];

    // The column height balanced columns take from their forced segments; 0 when the breaks do not set it.
    private double _consumedHeight;

    // The column height of the plan that was made before any reshaping.
    private double _rowH;

    private struct ConsumeMember
    {
        public int Frag;

        /// <summary>Which of the frame's side by side flows the box is in; members of one flow are adjacent.</summary>
        public int Flow;

        /// <summary>Members of one flow with the same group lie side by side: a flex line, or the cells of a table row.</summary>
        public int Group;

        /// <summary>A float: it moves with its flow and takes no part in breaks.</summary>
        public bool Float;

        /// <summary>How much the box's height grew by what moved inside it.</summary>
        public double Grew;
    }

    private struct ConsumeFrame
    {
        public int Node;
        public int Start;
        public int End;
        public int Next;
        public double Top;

        /// <summary>A set block size lies at or above this box, so what moves inside it does not move what follows.</summary>
        public bool Fixed;

        public bool Positioned;
        public double Shift;
        public double OldEnd;
        public double NewEnd;

        /// <summary>The bottom of the group being walked and of the one before it, after moving.</summary>
        public double GroupBottom;
        public double PrevBottom;
        public int Boundary;

        /// <summary>Where the segment between forced breaks that is being walked starts, and how many segments the flow has.</summary>
        public double SegmentStart;
        public int Segments;

        /// <summary>The furthest boundary a break inside the box moved content to; 0 when none did.</summary>
        public double BreakReach;

        /// <summary>Where the segment the container starts in began, as the flow around it sees it.</summary>
        public double OuterStart;
    }

    private struct ConsumeResult
    {
        /// <summary>A forced break falls where the plain cut and the consumed one differ.</summary>
        public bool Matters;

        public int Segments;
        public double Extent;
        public double Growth;

        /// <summary>A column flex container holds several lines.</summary>
        public bool SideBySide;

        /// <summary>A forced break lies past the first fragmentainer of a container with repeated table groups.</summary>
        public bool Repeats;

        /// <summary>The strip offset the moved content reaches.</summary>
        public double Reach;
    }

    private void ClearConsumed()
    {
        _consumed.Clear();
        _consumedAfter.Clear();
        _consumedAt.Clear();
        _masked.Clear();
        _consumedReach.Clear();
        _consumedFlex.Clear();
        _floatReach.Clear();
    }

    // A trial layout gave up its fragments, and their indices are used again.
    private void DropConsumedFrom(int fragmentCount)
    {
        foreach (int frag in _floatReach.Keys)
        {
            if (frag >= fragmentCount)
            {
                _floatReach.Remove(frag);
            }
        }

        if (_consumed.Count == 0 && _consumedAfter.Count == 0 && _consumedReach.Count == 0 && _masked.Count == 0 && _consumedFlex.Count == 0)
        {
            return;
        }

        foreach (int frag in _consumed.Keys)
        {
            if (frag >= fragmentCount)
            {
                _consumed.Remove(frag);
            }
        }

        foreach (int frag in _consumedReach.Keys)
        {
            if (frag >= fragmentCount)
            {
                _consumedReach.Remove(frag);
            }
        }

        DropFrom(_consumedAfter, fragmentCount);
        DropFrom(_masked, fragmentCount);
        DropFrom(_consumedFlex, fragmentCount);
    }

    // A loop rather than RemoveWhere: this runs on relayout, where a capturing predicate would allocate.
    private static void DropFrom(HashSet<int> set, int fragmentCount)
    {
        foreach (int frag in set)
        {
            if (frag >= fragmentCount)
            {
                set.Remove(frag);
            }
        }
    }

    private bool TryConsumeBreaks(FragmentTree tree, ref PlanInput inp)
    {
        if (_planN == 0 || inp.Wrap || inp.Nested || inp.Columns < 1 || !double.IsNaN(inp.ColHeight))
        {
            return false;
        }

        PlanRecord plan = _plans[_planN - 1];
        if (plan.Wrap || plan.Nested || plan.RowCount != 1 || plan.SpanCount != 0)
        {
            return false;
        }

        _t = tree;
        UseBoxes(tree.Boxes);
        if (!AsksForABreak(inp.Frag))
        {
            return false;
        }

        RowRecord row = _rows[plan.RowStart];
        bool balance = inp.Balance || double.IsNaN(inp.Height) || double.IsInfinity(inp.Height);
        _rowH = row.H;
        ConsumeResult dry = WalkBreaks(in inp, 0);
        if (!dry.Matters || dry.Repeats)
        {
            return false;
        }

        // Balanced columns with at least as many forced segments as columns are as tall as the tallest segment (Multicol 1 section 7).
        double h = balance ? (dry.Segments >= inp.Columns ? Math.Min(dry.Extent, double.IsNaN(inp.Height) ? double.PositiveInfinity : inp.Height) : double.NaN) : row.H;
        if (!(h >= 1) || h >= 1e29)
        {
            return false;
        }

        ConsumeResult done = WalkBreaks(in inp, h);
        inp.StripH += done.Growth;
        if (done.SideBySide && _consumedAt.Count > 0)
        {
            // Flows side by side are cut at the same places, so none may end a fragmentainer early for the others: every boundary
            // the content reaches is one, as in an unfolded flex container.
            _consumedAt.Clear();
            for (int j = 1; j < MaxFragmentainers && j * h < done.Reach - Eps; j++)
            {
                _consumedAt.Add(j * h);
            }
        }

        if (balance)
        {
            _consumedHeight = h;
        }

        return _consumedAt.Count > 0 || balance;
    }

    // The cheap test that keeps content without forced breaks on the plain path: whether any box below asks for one. Content nested
    // past the depth bound stays there too: the pass reshapes every box around a break, and the fragments that makes cost more than
    // linearly in how deep the break lies.
    private bool AsksForABreak(int root)
    {
        bool asks = false;
        _cmScan.Clear();
        _cmScan.Add((root, 0));
        while (_cmScan.Count > 0)
        {
            (int node, int depth) = _cmScan[^1];
            _cmScan.RemoveAt(_cmScan.Count - 1);
            for (int g = _t.FirstChildOf(node); g >= 0; g = _t.NextSiblingOf(g))
            {
                if ((FragmentKind)_t.KindOf(g) != FragmentKind.Box || _t.BoxOf(g) < 0)
                {
                    continue;
                }

                if (depth == MaxConsumedDepth)
                {
                    return false;
                }

                ref readonly ComputedValues v = ref _boxes.Make(_t.BoxOf(g)).Values;
                asks |= ((Map(v.BreakBefore) | Map(v.BreakAfter)) & ForcedMask) != 0;
                _cmScan.Add((g, depth + 1));
            }
        }

        return asks;
    }

    // Walks the in-flow boxes of the container. With h zero nothing changes and the walk reports what the breaks look like; with a
    // fragmentainer size it moves what follows each forced break to the next boundary.
    private ConsumeResult WalkBreaks(in PlanInput inp, double h)
    {
        var result = default(ConsumeResult);
        _cm.Clear();
        _cf.Clear();
        PushConsume(inp.Frag, -inp.ContentTop, false, false, double.NaN);
        int breaks = 0;
        while (_cf.Count > 0)
        {
            ConsumeFrame f = _cf[^1];
            if (f.Next == f.End)
            {
                _cf.RemoveAt(_cf.Count - 1);
                _cm.RemoveRange(f.Start, f.End - f.Start);
                double grown = double.IsNegativeInfinity(f.NewEnd) ? 0 : f.NewEnd - f.OldEnd;
                if (_cf.Count == 0)
                {
                    result.Growth = grown;
                    break;
                }

                // What has no boxes of its own in a flow is content of the segment it lies in.
                if (f.Start == f.End)
                {
                    Rect own = _t.BorderBoxOf(f.Node);
                    result.Extent = Math.Max(result.Extent, f.Top + Math.Max(own.Height, _t.OverflowOf(f.Node).Bottom) - (double.IsNaN(f.OuterStart) ? f.Top : f.OuterStart));
                }

                result.Segments = Math.Max(result.Segments, f.Segments);
                LeaveConsume(f.Node, grown, h);
                if (f.BreakReach > 0)
                {
                    // The boxes around one a break moved reach as far as it did; handing that up a level at a time keeps the cost
                    // of a break independent of how deep it lies.
                    _consumedReach[f.Node] = f.BreakReach;
                    ConsumeFrame around = _cf[^1];
                    around.BreakReach = Math.Max(around.BreakReach, f.BreakReach);
                    _cf[^1] = around;
                }

                result.Reach = Math.Max(result.Reach, _cf[^1].NewEnd);
                ConsumeFrame parent = _cf[^1];
                if (f.Start != f.End)
                {
                    parent.Segments += f.Segments - 1;
                    parent.SegmentStart = f.SegmentStart;
                    _cf[^1] = parent;
                }

                continue;
            }

            int i = f.Next;
            ConsumeMember m = _cm[i];
            bool newFlow = i == f.Start || _cm[i - 1].Flow != m.Flow;
            if (newFlow)
            {
                result.Segments = Math.Max(result.Segments, f.Segments);
                f.Shift = 0;
                f.PrevBottom = f.GroupBottom = double.NaN;
                f.Boundary = 0;
                f.SegmentStart = f.OuterStart;
                f.Segments = 1;
            }

            bool newGroup = newFlow || (!m.Float && _cm[i - 1].Group != m.Group);
            if (newGroup && !newFlow)
            {
                f.PrevBottom = f.GroupBottom;
                f.GroupBottom = double.NaN;
            }

            Rect r = _t.BorderBoxOf(m.Frag);
            double top = f.Top + r.Y;
            Box box = _boxes.Make(_t.BoxOf(m.Frag));
            if (m.Float)
            {
                if (h > 0 && Math.Abs(f.Shift) > Eps)
                {
                    MoveConsumed(m.Frag, f.Shift);
                }

                f.Next = i + 1;
                _cf[^1] = f;
                continue;
            }

            if (newFlow && i > f.Start && _boxes.Make(_t.BoxOf(f.Node)).Context == FormattingContext.Flex)
            {
                // Flexbox section 12.1: a forced break before the first item of a later line of a column container is one before the
                // container. It does not cut the lines beside it where the line starts; an item that a margin or alignment has put
                // below the start moves on by itself (see docs/layout-conventions.md, parallel flows).
                result.SideBySide = true;
                if (top > f.Top + Eps)
                {
                    f.PrevBottom = f.Top;
                }
                else if (h > 0)
                {
                    _masked.Add(m.Frag);
                }
            }

            if (newGroup && !double.IsNaN(f.PrevBottom) && ForcedBefore(i, f.End))
            {
                double mt = BlockMargin(box.Values.MarginTop, _t.BorderBoxOf(f.Node).Width);
                f.Segments++;
                f.SegmentStart = top - Math.Min(0, mt);
                // The boundaries below know nothing of the room a repeated header or footer takes, so a table that repeats one is
                // only reshaped within its first fragmentainer.
                if (_repeats.Count > 0 && f.PrevBottom > (h > 0 ? h : _rowH))
                {
                    result.Repeats = true;
                }

                if (f.Fixed || f.Positioned || mt < 0)
                {
                    result.Matters = true;
                }

                if (h > 0 && breaks++ < MaxConsumedBreaks)
                {
                    int j = Math.Max(f.Boundary + 1, (int)Math.Min(Math.Ceiling((f.PrevBottom - Eps) / h), MaxFragmentainers));
                    double b = j * h;
                    f.Boundary = j;
                    f.Shift = b + mt - top;
                    NoteConsumed(i, f.Start, f.End, b);
                    if (_cf.Count > 1)
                    {
                        f.BreakReach = Math.Max(f.BreakReach, b + (1.0 / 64));
                    }
                }
            }

            if (double.IsNaN(f.SegmentStart))
            {
                f.SegmentStart = top;
            }

            if (h > 0 && Math.Abs(f.Shift) > Eps)
            {
                MoveConsumed(m.Frag, f.Shift);
                r = _t.BorderBoxOf(m.Frag);
                top = f.Top + r.Y;
            }

            f.OldEnd = Math.Max(f.OldEnd, top + r.Height - f.Shift);
            f.Next = i + 1;
            _cf[^1] = f;
            if (!ConsumesInto(box, m.Frag))
            {
                result.Extent = Math.Max(result.Extent, top + Math.Max(r.Height, _t.OverflowOf(m.Frag).Bottom) - f.SegmentStart);
                result.Reach = Math.Max(result.Reach, top + Math.Max(r.Height, _t.OverflowOf(m.Frag).Bottom));
                LeaveConsume(m.Frag, 0, h);
                continue;
            }

            bool fixedHere = f.Fixed || !GrowsWithContent(box);
            if (h > 0 && box.Context == FormattingContext.Flex)
            {
                _consumedFlex.Add(m.Frag);
            }

            PushConsume(m.Frag, top, fixedHere, f.Positioned || box.Values.Position != PositionKind.Static, f.SegmentStart);
        }

        _cf.Clear();
        _cm.Clear();
        return result;
    }

    // The child of the frame on top is done: its flow moves on by what it grew, and its group reaches to its bottom.
    private void LeaveConsume(int child, double grown, double h)
    {
        ConsumeFrame p = _cf[^1];
        Rect r = _t.BorderBoxOf(child);
        double before = r.Height;
        if (h > 0 && Math.Abs(grown) > Eps)
        {
            Box b = _boxes.Make(_t.BoxOf(child));
            Rect ov = _t.OverflowOf(child);
            if (GrowsWithContent(b))
            {
                NoteMove(child, grown);
                r = new Rect(r.X, r.Y, r.Width, Math.Max(0, r.Height + grown));
                _t.SetBorderBox(new Fragment(_t, child), r);
            }

            if (ov.Bottom >= before - Eps)
            {
                _t.SetScrollableOverflow(new Fragment(_t, child), new Rect(ov.X, ov.Y, ov.Width, Math.Max(0, ov.Height + grown)));
            }
        }

        int i = p.Next - 1;
        ConsumeMember done = _cm[i];
        done.Grew = r.Height - before;
        _cm[i] = done;
        double bottom = p.Top + r.Bottom;
        p.GroupBottom = double.IsNaN(p.GroupBottom) ? bottom : Math.Max(p.GroupBottom, bottom);
        p.NewEnd = Math.Max(p.NewEnd, bottom);
        // What the box's height grew by moves what follows it in its flow; in a group of boxes side by side the tallest does.
        int next = p.Next;
        while (next < p.End && _cm[next].Float && _cm[next].Flow == done.Flow)
        {
            next++;
        }

        if (next == p.End || _cm[next].Flow != done.Flow || _cm[next].Group != done.Group)
        {
            p.Shift += GroupGrowth(in p, i);
        }

        _cf[^1] = p;
    }

    // How much lower the group ending at member i reaches than it did because its own boxes grew.
    private double GroupGrowth(in ConsumeFrame f, int i)
    {
        double now = double.NegativeInfinity, was = double.NegativeInfinity;
        for (int k = i; k >= f.Start && _cm[k].Flow == _cm[i].Flow && _cm[k].Group == _cm[i].Group; k--)
        {
            if (_cm[k].Float)
            {
                continue;
            }

            Rect r = _t.BorderBoxOf(_cm[k].Frag);
            now = Math.Max(now, r.Bottom);
            was = Math.Max(was, r.Bottom - _cm[k].Grew);
        }

        return double.IsNegativeInfinity(now) ? 0 : now - was;
    }

    private void MoveConsumed(int frag, double d)
    {
        Rect r = _t.BorderBoxOf(frag);
        NoteMove(frag, d);
        _t.SetBorderBox(new Fragment(_t, frag), new Rect(r.X, r.Y + d, r.Width, r.Height));
    }

    private bool ForcedBefore(int i, int end)
    {
        BreakBits bits = BreakBits.None;
        for (int k = i; k < end && _cm[k].Flow == _cm[i].Flow && _cm[k].Group == _cm[i].Group; k++)
        {
            bits |= ChainBits(_cm[k].Frag, true, out _);
        }

        for (int k = i - 1; k >= 0 && _cm[k].Flow == _cm[i].Flow && _cm[k].Group == _cm[i - 1].Group; k--)
        {
            bits |= ChainBits(_cm[k].Frag, false, out _);
        }

        return (bits & ForcedMask) != 0;
    }

    private void NoteConsumed(int i, int start, int end, double boundary)
    {
        for (int k = i; k < end && _cm[k].Flow == _cm[i].Flow && _cm[k].Group == _cm[i].Group; k++)
        {
            _consumed[_cm[k].Frag] = boundary;
        }

        for (int k = i - 1; k >= start && _cm[k].Flow == _cm[i].Flow && _cm[k].Group == _cm[i - 1].Group; k--)
        {
            _consumedAfter.Add(_cm[k].Frag);
        }

        if (!_consumedAt.Contains(boundary))
        {
            _consumedAt.Add(boundary);
        }
    }

    private static bool GrowsWithContent(Box b) =>
        b.Context is FormattingContext.Table or FormattingContext.TableRowGroup or FormattingContext.TableHeaderGroup
            or FormattingContext.TableFooterGroup or FormattingContext.TableRow or FormattingContext.TableCell || SizedByContent(b);

    private bool ConsumesInto(Box b, int frag)
    {
        // What a clipping box hides takes no columns (CSS Break 3 section 5.1), so breaks out of sight use up none.
        if (ClipsBlockOverflow(b) || IsMono(frag, b) || IsNested(frag) || IsSpanNested(frag) || b.Values.IsMulticol || AvoidInside(b.Values.BreakInside))
        {
            return false;
        }

        if (b.Context == FormattingContext.Flex)
        {
            return ConsumesIntoFlex(b, frag);
        }

        return b.Context is FormattingContext.Block or FormattingContext.FlowRoot or FormattingContext.TableCell or FormattingContext.Table
            or FormattingContext.TableRowGroup or FormattingContext.TableHeaderGroup or FormattingContext.TableFooterGroup or FormattingContext.TableRow;
    }

    // A flex container is otherwise unfolded line by line when the columns cut it (see TryUnfold), which places its items better than
    // this walk. What unfolding cannot show is the lines of a column container that break on their own, and the negative margin kept
    // after a forced break (CSS Break 3 section 5.2).
    private bool ConsumesIntoFlex(Box b, int frag)
    {
        bool column = b.Values.FlexDirection == FlexDirectionKind.Column;
        if (!column && b.Values.FlexDirection != FlexDirectionKind.Row || b.Values.FlexWrap == FlexWrapKind.WrapReverse)
        {
            return false;
        }

        double left = double.NaN;
        bool lines = false, forced = false;
        for (int g = _t.FirstChildOf(frag); g >= 0; g = _t.NextSiblingOf(g))
        {
            if ((FragmentKind)_t.KindOf(g) != FragmentKind.Box || !InFlowBox(g))
            {
                continue;
            }

            ref readonly ComputedValues v = ref _boxes.Make(_t.BoxOf(g)).Values;
            bool breaks = (Map(v.BreakBefore) & ForcedMask) != 0;
            if (breaks && BlockMargin(v.MarginTop, _t.BorderBoxOf(frag).Width) < 0)
            {
                return true;
            }

            forced |= breaks;
            double x = _t.BorderBoxOf(g).X - MarginPx(v.MarginLeft, _t.BorderBoxOf(frag).Width);
            lines |= !double.IsNaN(left) && Math.Abs(x - left) > Eps;
            left = double.IsNaN(left) ? x : left;
        }

        return column && lines && forced && b.Values.FlexWrap != FlexWrapKind.NoWrap;
    }

    // Lists the boxes of a container that take part in its flows.
    private void PushConsume(int node, double top, bool fixedSize, bool positioned, double segmentStart)
    {
        Box box = _boxes.Make(_t.BoxOf(node));
        bool flex = box.Context == FormattingContext.Flex;
        bool column = flex && box.Values.FlexDirection == FlexDirectionKind.Column;
        bool cells = box.Context == FormattingContext.TableRow;
        int start = _cm.Count;
        int flow = 0, group = 0;
        double lineStart = double.PositiveInfinity, lineEnd = double.NegativeInfinity;
        for (int g = _t.FirstChildOf(node); g >= 0; g = _t.NextSiblingOf(g))
        {
            if ((FragmentKind)_t.KindOf(g) != FragmentKind.Box || _t.BoxOf(g) < 0)
            {
                continue;
            }

            Box child = _boxes.Make(_t.BoxOf(g));
            if (IsAbsolute(child))
            {
                positioned |= HasTopOffset(child) || HasBottomOffset(child);
                continue;
            }

            if (child.Kind == BoxKind.Marker || child.Context is FormattingContext.TableColumn or FormattingContext.TableColumnGroup)
            {
                continue;
            }

            bool isFloat = child.Values.Floating != FloatKind.None && !flex;
            if (!isFloat && flex)
            {
                // Flex lines: a column container's lie side by side, each its own flow; a row container's follow one another.
                // A column line's items share a horizontal range that the next line leaves; a row line's items sit side by side, so
                // one that goes back over them starts the next line (its height can be nothing, which positions down the page can't tell).
                Rect r = _t.BorderBoxOf(g);
                bool apart = !double.IsNegativeInfinity(lineEnd) && (column ? r.X >= lineEnd - Eps : r.X < lineEnd - Eps && r.Right > lineStart + Eps);
                if (apart)
                {
                    if (column)
                    {
                        flow++;
                    }
                    else
                    {
                        group++;
                    }

                    lineStart = r.X;
                    lineEnd = r.Right;
                }
                else
                {
                    lineStart = Math.Min(lineStart, r.X);
                    lineEnd = Math.Max(lineEnd, r.Right);
                }

                if (column)
                {
                    group++;
                }
            }
            else if (!isFloat && !cells)
            {
                group++;
            }

            _cm.Add(new ConsumeMember { Frag = g, Flow = flow, Group = group, Float = isFloat });
        }

        double none = double.NegativeInfinity;
        _cf.Add(new ConsumeFrame
        {
            Node = node,
            Start = start,
            End = _cm.Count,
            Next = start,
            Top = top,
            Fixed = fixedSize,
            Positioned = positioned,
            OldEnd = none,
            NewEnd = none,
            GroupBottom = double.NaN,
            PrevBottom = double.NaN,
            SegmentStart = segmentStart,
            OuterStart = segmentStart,
        });
    }
}

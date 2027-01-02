using OneRender.Style;
using OneRender.Tree;

namespace OneRender.Layout;

// Grid 2 section 12 with Break 3 section 5.1: a row gutter cut by a break is truncated like a margin, so the rows after it start at the top of
// the next fragmentainer. The unfolding of items does that where a break moves content within a row; this does it from the track sizes
// for the grids that unfolding leaves whole.
internal sealed partial class Fragmenter
{
    private const int MaxCutGutters = 256;

    private readonly double[] _gutterEnd = new double[MaxCutGutters];
    private readonly double[] _gutterCut = new double[MaxCutGutters];
    private int _gutterN;
    private double _gutterGap;
    private (int Frag, double Old, double New, double Trim)[] _gutterStack = new (int, double, double, double)[8];

    private bool TruncateGutters(FragmentTree tree, int rootFrag, in FlexRec f, double l0, double h, out double rootDelta, out int bCount, out double reach)
    {
        rootDelta = 0;
        reach = 0;
        bCount = 0;
        int fFrag = f.Frag;
        Box box = _boxes.Make(tree.BoxOf(fFrag));
        ref readonly ComputedValues v = ref box.Values;
        if (box.Context != FormattingContext.Grid || v.IsGridLanes || v.GridTemplateRows.IsSubgrid || v.WritingMode != WritingModeKind.HorizontalTb
            || AvoidInside(v.BreakInside) || v.AlignContent is not (AlignKind.Normal or AlignKind.Stretch or AlignKind.Start or AlignKind.FlexStart)
            || v.RowGap.Kind is not (LengthKind.Px or LengthKind.Percent or LengthKind.Calc)
            || !tree.TryGridTracks(fFrag, 1, out ReadOnlySpan<double> rows, out _, out _) || rows.Length < 2
            || (_kind == FragmentationKind.Page && ClippedBetween(tree, fFrag, rootFrag)))
        {
            return false;
        }

        bool autoHeight = v.Height.Kind == LengthKind.Auto;
        Rect fr = tree.BorderBoxOf(fFrag);
        Insets border = tree.BorderOf(fFrag), padding = tree.PaddingOf(fFrag);
        double contentHeight = Math.Max(0, fr.Height - border.Vertical - padding.Vertical);
        double gap = v.RowGap.Kind == LengthKind.Px ? v.RowGap.Value : v.RowGap.Resolve(contentHeight);
        if (!(gap > Eps))
        {
            return false;
        }

        _uL0 = l0;
        _uH = h;
        _uLeadN = 0;
        _uShortFirstRow = false;
        _gutterN = 0;
        _gutterGap = gap;
        double fs = f.Top, y = border.Top + padding.Top, shift = 0;
        bool raised = false;
        for (int i = 0, seen = 0; i + 1 < rows.Length && seen < MaxCutGutters; i++)
        {
            y += rows[i];
            double start = fs + y - shift, end = start + gap;
            double boundary = NextBoundary(start);
            if (boundary < end - Eps)
            {
                seen++; // bounds the passes over the items as well as the cuts kept
                double cut = end - Math.Max(start, boundary);
                // With an item to break before after the gutter and none across it, the plain cut already starts the next column there.
                // A gutter that an item spans stays when another starts right after it (cutting it would shorten the spanning item's
                // rows): what starts there loses the part past the break and reaches up to it. A grid of automatic height keeps any
                // spanned gutter, or it would end short of that item.
                if (RaiseAfterSpannedGutter(tree, fFrag, y, y + gap, cut, !autoHeight, ref raised) || (autoHeight && Spanned(fFrag, y, y + gap)))
                {
                }
                else if (PlainCutSkips(fFrag, y, y + gap))
                {
                    shift += cut;
                }
                else
                {
                    _gutterEnd[_gutterN] = y + gap;
                    _gutterCut[_gutterN++] = cut;
                    shift += cut;
                }
            }

            y += gap;
        }

        if (_gutterN == 0 && !raised)
        {
            return false;
        }

        // The decorations of a grid with a set height stay where the unsplit box put them: its pieces take the block sizes the columns consume.
        MoveAcrossGutters(tree, fFrag, autoHeight);
        double grow = autoHeight ? -shift : 0;
        if (grow < -Eps)
        {
            NoteGrowth(fFrag, grow, border.Top + padding.Top, fr.Height - border.Bottom - padding.Bottom);
        }

        Propagate(tree, fFrag, rootFrag, 0, grow, out rootDelta);
        reach = fs + fr.Height + grow;
        for (double b = l0; b < reach - Eps && bCount < MaxCutGutters; b += h)
        {
            if (b > fs + Eps)
            {
                if (_ufBN == _ufB.Length)
                {
                    Array.Resize(ref _ufB, _ufBN * 2);
                }

                _ufB[_ufBN++] = b;
                bCount++;
            }
        }

        return true;
    }

    private const int MaxHeldSubgrids = 64;
    private readonly List<(int Frag, double GutterStart)> _heldSubgrids = [];

    // Where an item spans the gutter and others start right after it, the gutter stays and those items move up into it, growing by the
    // part cut. A subgrid of rows that spans it holds it too in a grid of a set height, whether or not anything starts after it; its
    // own items, which share the grid's rows (Grid 2 section 9), are then treated the same way one level down. False, with nothing
    // moved, where neither applies.
    private bool RaiseAfterSpannedGutter(FragmentTree tree, int grid, double gutterStart, double gutterEnd, double cut, bool setHeight, ref bool raised)
    {
        _heldSubgrids.Clear();
        ScanGutter(grid, gutterStart, gutterEnd, setHeight, out bool spanned, out bool follows);
        if (_heldSubgrids.Count == 0 && (!spanned || !follows))
        {
            return false;
        }

        RaiseFollowers(tree, grid, gutterEnd, cut);
        raised = true;
        double gap = gutterEnd - gutterStart;
        for (int i = 0; i < _heldSubgrids.Count; i++)
        {
            (int sub, double start) = _heldSubgrids[i];
            ScanGutter(sub, start, start + gap, true, out spanned, out _);
            if (spanned || HoldsSubgrid(sub))
            {
                RaiseFollowers(tree, sub, start + gap, cut);
                continue;
            }

            // Nothing in it spans the gutter: its rows lose the cut part as those of a grid with a gutter cut do, and it ends sooner.
            double gapBefore = _gutterGap, endBefore = _gutterEnd[0], cutBefore = _gutterCut[0];
            int countBefore = _gutterN;
            Length own = _boxes.Make(tree.BoxOf(sub)).Values.RowGap;
            double width = own.Kind == LengthKind.Px ? own.Value : gap;
            double end = start + ((gap + width) / 2);
            double at = start + gap - cut; // the break; one before the subgrid's own gutter starts is not one in it
            double lost = at >= end - width - Eps ? Math.Clamp(end - at, 0, Math.Max(0, width)) : 0;
            (_gutterGap, _gutterEnd[0], _gutterCut[0], _gutterN) = (width, end, lost, 1);
            MoveAcrossGutters(tree, sub, true);
            (_gutterGap, _gutterEnd[0], _gutterCut[0], _gutterN) = (gapBefore, endBefore, cutBefore, countBefore);
            Rect r = tree.BorderBoxOf(sub);
            tree.SetBorderBox(new Fragment(tree, sub), new Rect(r.X, r.Y, r.Width, Math.Max(0, r.Height - lost)));
        }

        return true;
    }

    // Which children of a grid's fragment lie across the gutter or start at its end; subgrids of rows across it are listed as held.
    private void ScanGutter(int grid, double gutterStart, double gutterEnd, bool setHeight, out bool spanned, out bool follows)
    {
        spanned = follows = false;
        for (int c = _t.FirstChildOf(grid); c >= 0; c = _t.NextSiblingOf(c))
        {
            if ((FragmentKind)_t.KindOf(c) != FragmentKind.Box || !InFlowBox(c))
            {
                continue;
            }

            Rect r = _t.BorderBoxOf(c);
            follows |= Math.Abs(r.Y - gutterEnd) < 0.01;
            if (r.Y >= gutterStart + Eps || r.Bottom <= gutterEnd - Eps)
            {
                continue;
            }

            if (setHeight && IsRowSubgrid(c))
            {
                if (_heldSubgrids.Count < MaxHeldSubgrids)
                {
                    _heldSubgrids.Add((c, gutterStart - r.Y));
                }
            }
            else
            {
                spanned = true;
            }
        }
    }

    private bool IsRowSubgrid(int frag)
    {
        Box box = _boxes.Make(_t.BoxOf(frag));
        return box.Context == FormattingContext.Grid && box.Values.GridTemplateRows.IsSubgrid;
    }

    private bool HoldsSubgrid(int grid)
    {
        foreach ((int frag, _) in _heldSubgrids)
        {
            if (_t.ParentOf(frag) == grid)
            {
                return true;
            }
        }

        return false;
    }

    private void RaiseFollowers(FragmentTree tree, int grid, double gutterEnd, double cut)
    {
        for (int c = _t.FirstChildOf(grid); c >= 0; c = _t.NextSiblingOf(c))
        {
            if ((FragmentKind)_t.KindOf(c) == FragmentKind.Box && InFlowBox(c))
            {
                Rect r = _t.BorderBoxOf(c);
                if (Math.Abs(r.Y - gutterEnd) < 0.01)
                {
                    tree.SetBorderBox(new Fragment(tree, c), new Rect(r.X, r.Y - cut, r.Width, r.Height + cut));
                }
            }
        }
    }

    private bool Spanned(int grid, double gutterStart, double gutterEnd)
    {
        for (int c = _t.FirstChildOf(grid); c >= 0; c = _t.NextSiblingOf(c))
        {
            if ((FragmentKind)_t.KindOf(c) == FragmentKind.Box && InFlowBox(c))
            {
                Rect r = _t.BorderBoxOf(c);
                if (r.Y < gutterStart + Eps && r.Bottom > gutterEnd - Eps)
                {
                    return true;
                }
            }
        }

        return false;
    }

    private bool PlainCutSkips(int grid, double gutterStart, double gutterEnd)
    {
        // The plain cut skips a gutter only between two items: with nothing above it there is no break to take there.
        bool before = false, after = false;
        for (int c = _t.FirstChildOf(grid); c >= 0; c = _t.NextSiblingOf(c))
        {
            if ((FragmentKind)_t.KindOf(c) == FragmentKind.Box && InFlowBox(c))
            {
                Rect r = _t.BorderBoxOf(c);
                if (r.Y < gutterStart + Eps && r.Bottom > gutterEnd - Eps)
                {
                    return false;
                }

                before |= r.Bottom < gutterStart + Eps;
                after |= r.Y > gutterEnd - Eps;
            }
        }

        return before && after;
    }

    // Where a position of the unsplit grid, from its border-box top, is once the cut parts of the gutters are gone. A subgrid's gutter
    // is centred in the owner's (Grid 2 section 9) and may be narrower or wider by trim on each side: it loses only what the break cuts
    // of its own gutter.
    private double AcrossGutters(double y, double trim = 0)
    {
        double shift = 0;
        for (int i = 0; i < _gutterN; i++)
        {
            double end = _gutterEnd[i] - trim, width = _gutterGap - (2 * trim), at = _gutterEnd[i] - _gutterCut[i];
            // A break before the subgrid's own gutter starts is not one in it.
            double cut = trim == 0 ? _gutterCut[i] : at >= end - width - Eps ? Math.Clamp(end - at, 0, Math.Max(0, width)) : 0;
            if (y >= end - Eps)
            {
                shift += cut;
                continue;
            }

            y = Math.Min(y, end - cut);
            break;
        }

        return y - shift;
    }

    // Moves the grid's items, and its decorations, to their places. A subgrid of its rows shares the gutters (Grid 2 section 9), so it
    // loses the cut parts too and its own contents move the same way; any other item only moves with the row it starts in.
    private void MoveAcrossGutters(FragmentTree tree, int grid, bool moveOwnRules)
    {
        int depth = 0;
        _gutterStack[depth++] = (grid, 0, 0, 0);
        while (depth > 0)
        {
            (int frag, double oldTop, double newTop, double trim) = _gutterStack[--depth];
            if (moveOwnRules || frag != grid)
            {
                MoveGapRulesAcrossGutters(tree, frag, oldTop, newTop, trim);
            }

            for (int c = tree.FirstChildOf(frag); c >= 0; c = tree.NextSiblingOf(c))
            {
                if ((FragmentKind)tree.KindOf(c) != FragmentKind.Box || !InFlowBox(c))
                {
                    continue;
                }

                Rect r = tree.BorderBoxOf(c);
                double was = oldTop + r.Y, now = AcrossGutters(was, trim), height = r.Height;
                Box child = _boxes.Make(tree.BoxOf(c));
                bool subgrid = child.Context == FormattingContext.Grid && child.Values.GridTemplateRows.IsSubgrid;
                double inner = trim;
                if (subgrid)
                {
                    Length own = child.Values.RowGap;
                    if (own.Kind == LengthKind.Px)
                    {
                        inner = (_gutterGap - own.Value) / 2;
                    }

                    height = Math.Max(0, AcrossGutters(was + r.Height, inner) - now);
                }

                double top = now - newTop;
                if (Math.Abs(top - r.Y) > Eps || Math.Abs(height - r.Height) > Eps)
                {
                    tree.SetBorderBox(new Fragment(tree, c), new Rect(r.X, top, r.Width, height));
                    NoteMove(c, top + height - r.Bottom);
                }

                if (subgrid)
                {
                    if (depth == _gutterStack.Length)
                    {
                        Array.Resize(ref _gutterStack, depth * 2);
                    }

                    _gutterStack[depth++] = (c, was, now, inner);
                }
            }
        }
    }

    private void MoveGapRulesAcrossGutters(FragmentTree tree, int frag, double oldTop, double newTop, double trim)
    {
        int n = tree.GapRulesOf(frag, out int first);
        for (int i = 0; i < n; i++)
        {
            ref GapRuleRecord r = ref tree.GapRuleEdit(first + i);
            if (r.Axis == 0 != r.Turned)
            {
                double start = AcrossGutters(oldTop + r.Start, trim) - newTop, end = AcrossGutters(oldTop + r.End, trim) - newTop;
                (r.Start, r.End) = ((float)start, (float)end);
                continue;
            }

            double g0 = AcrossGutters(oldTop + r.Cross - (r.Size / 2), trim) - newTop, g1 = AcrossGutters(oldTop + r.Cross + (r.Size / 2), trim) - newTop;
            r.Cross = (float)((g0 + g1) / 2);
            r.Size = (float)(g1 - g0);
        }
    }
}

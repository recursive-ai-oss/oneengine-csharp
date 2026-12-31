using OneRender.Style;
using OneRender.Tree;

namespace OneRender.Layout;

// Grid 2 section 12 with Break 3 section 5.1: a row gutter cut by a break is truncated like a margin, so the rows after it start at the top of
// the next fragmentainer. The unfolding of items does that where rows can be told apart by their items; this does it from the track sizes
// for the grids that unfolding leaves whole: ones with a set height, whose rows do not grow, and ones with no items at all.
internal sealed partial class Fragmenter
{
    private const int MaxCutGutters = 256;

    private readonly double[] _gutterEnd = new double[MaxCutGutters];
    private readonly double[] _gutterCut = new double[MaxCutGutters];
    private int _gutterN;
    private (int Frag, double Old, double New)[] _gutterStack = new (int, double, double)[8];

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
        if (autoHeight && HasInFlowChild(fFrag))
        {
            return false;
        }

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
        _gutterN = 0;
        double fs = f.Top, y = border.Top + padding.Top, shift = 0;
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
                if (PlainCutSkips(fFrag, y, y + gap))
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

        if (_gutterN == 0)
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

    private bool HasInFlowChild(int frag)
    {
        for (int c = _t.FirstChildOf(frag); c >= 0; c = _t.NextSiblingOf(c))
        {
            if ((FragmentKind)_t.KindOf(c) == FragmentKind.Box && InFlowBox(c))
            {
                return true;
            }
        }

        return false;
    }

    private bool PlainCutSkips(int grid, double gutterStart, double gutterEnd)
    {
        bool after = false;
        for (int c = _t.FirstChildOf(grid); c >= 0; c = _t.NextSiblingOf(c))
        {
            if ((FragmentKind)_t.KindOf(c) == FragmentKind.Box && InFlowBox(c))
            {
                Rect r = _t.BorderBoxOf(c);
                if (r.Y < gutterStart + Eps && r.Bottom > gutterEnd - Eps)
                {
                    return false;
                }

                after |= r.Y > gutterEnd - Eps;
            }
        }

        return after;
    }

    // Where a position of the unsplit grid, from its border-box top, is once the cut parts of the gutters are gone.
    private double AcrossGutters(double y)
    {
        double shift = 0;
        for (int i = 0; i < _gutterN; i++)
        {
            if (y >= _gutterEnd[i] - Eps)
            {
                shift += _gutterCut[i];
                continue;
            }

            y = Math.Min(y, _gutterEnd[i] - _gutterCut[i]);
            break;
        }

        return y - shift;
    }

    // Moves the grid's items, and its decorations, to their places. A subgrid of its rows shares the gutters (Grid 2 section 9), so it
    // loses the cut parts too and its own contents move the same way; any other item only moves with the row it starts in.
    private void MoveAcrossGutters(FragmentTree tree, int grid, bool moveOwnRules)
    {
        int depth = 0;
        _gutterStack[depth++] = (grid, 0, 0);
        while (depth > 0)
        {
            (int frag, double oldTop, double newTop) = _gutterStack[--depth];
            if (moveOwnRules || frag != grid)
            {
                MoveGapRulesAcrossGutters(tree, frag, oldTop, newTop);
            }

            for (int c = tree.FirstChildOf(frag); c >= 0; c = tree.NextSiblingOf(c))
            {
                if ((FragmentKind)tree.KindOf(c) != FragmentKind.Box || !InFlowBox(c))
                {
                    continue;
                }

                Rect r = tree.BorderBoxOf(c);
                double was = oldTop + r.Y, now = AcrossGutters(was), height = r.Height;
                Box child = _boxes.Make(tree.BoxOf(c));
                bool subgrid = child.Context == FormattingContext.Grid && child.Values.GridTemplateRows.IsSubgrid;
                if (subgrid)
                {
                    height = Math.Max(0, AcrossGutters(was + r.Height) - now);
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

                    _gutterStack[depth++] = (c, was, now);
                }
            }
        }
    }

    private void MoveGapRulesAcrossGutters(FragmentTree tree, int frag, double oldTop, double newTop)
    {
        int n = tree.GapRulesOf(frag, out int first);
        for (int i = 0; i < n; i++)
        {
            ref GapRuleRecord r = ref tree.GapRuleEdit(first + i);
            if (r.Axis == 0 != r.Turned)
            {
                double start = AcrossGutters(oldTop + r.Start) - newTop, end = AcrossGutters(oldTop + r.End) - newTop;
                (r.Start, r.End) = ((float)start, (float)end);
                continue;
            }

            double g0 = AcrossGutters(oldTop + r.Cross - (r.Size / 2)) - newTop, g1 = AcrossGutters(oldTop + r.Cross + (r.Size / 2)) - newTop;
            r.Cross = (float)((g0 + g1) / 2);
            r.Size = (float)(g1 - g0);
        }
    }
}

using OneRender.Style;
using OneRender.Tree;

namespace OneRender.Layout;

internal sealed partial class Fragmenter
{
    // The strip offset where the last absolutely positioned box that the fragmentainers cut ends (see SplitsHere), or -infinity.
    // Such a box can reach past the in-flow content; the fragmentainers it reaches are then added, empty of in-flow content
    // (CSS Break 3 §5.1, Multicol 1 §7.1: overflow columns).
    private double _oofEnd = double.NegativeInfinity;
    private int _oofRoot;

    // On pages, the same for the boxes placed against the initial containing block by an offset, which counts in pages laid end to end
    // at their full height rather than in the strip that forced breaks shorten.
    private double _anchoredEnd = double.NegativeInfinity;

    // As _oofEnd, over the boxes that are not absolutely positioned: blocks and floats in or overflowing the flow.
    private double _blockEnd = double.NegativeInfinity;

    // Positioned boxes are placed after the columns are planned, so a balanced container with an auto height learns where its positioned
    // content lies from an earlier layout pass (the strip is the same in every pass): _ivSeen is what this pass found, _ivUse what the
    // planner reads. The owner repeats the pass while the two differ.
    private struct Interval
    {
        public int Box;
        public double Start;
        public double End;
        public bool Mono;

        // The content of a positioned box that cannot break: a balanced column is at least this tall, and the interval places nothing.
        public bool Least;
    }

    private const int MaxIntervals = 256;
    private static void Put(ref Interval[] list, int at, in Interval interval)
    {
        if (at == list.Length)
        {
            Array.Resize(ref list, Math.Clamp(at * 2, 8, MaxIntervals));
        }

        list[at] = interval;
    }

    private Interval[] _ivCur = []; // grown up to MaxIntervals
    private int _ivCurN;
    private Interval[] _ivUse = [];
    private Interval[] _ivSeen = [];
    private int _ivUseN, _ivSeenN;

    // The intervals of the box being balanced, as the planner sees them.
    private Interval[] _balIv = []; // grown up to MaxIntervals
    private int _balIvN;
    private double _balRowStart;

    // Lets go of the tree the last fragmentation worked on; every use sets it again first.
    internal void ReleaseTree() => _t = null!;

    internal void ResetHints()
    {
        _ivUseN = 0;
        _ivSeenN = 0;
        _chUse.Clear();
        _chSeen.Clear();
        _chWanted.Clear();
        _nestedDidNotFit = false;
        _uhUse.Clear();
        _uhSeen.Clear();
    }

    // A balanced container picks its column height when it is planned, after the containers nested in it were cut into rows as tall as
    // that height. The first layout pass leaves those uncut, a second cuts them into an even share of the content per column, and
    // later ones into the height that balancing then found. Uncut is the height of the first pass, which is used again when content
    // that cannot break does not fit the share.
    private readonly record struct ColumnHint(int Box, double Height, double Uncut, bool GaveUp);

    private readonly List<ColumnHint> _chUse = [];
    private readonly List<ColumnHint> _chSeen = [];
    private readonly List<int> _chWanted = [];
    private bool _nestedDidNotFit;

    // The column height the last pass found for a balanced container, or NaN; asking makes this pass report it.
    internal double BalancedColumnHeight(int box)
    {
        if (!_chWanted.Contains(box) && _chWanted.Count < MaxIntervals)
        {
            _chWanted.Add(box);
        }

        foreach (ColumnHint hint in _chUse)
        {
            if (hint.Box == box)
            {
                return hint.Height;
            }
        }

        return double.NaN;
    }

    internal void NoteColumnHeight(int box, double planned, double evenShare)
    {
        if (!_chWanted.Remove(box))
        {
            return;
        }

        bool didNotFit = _nestedDidNotFit;
        _nestedDidNotFit = false;
        var next = new ColumnHint(box, evenShare, planned, false);
        foreach (ColumnHint last in _chUse)
        {
            if (last.Box == box)
            {
                next = didNotFit || last.GaveUp ? last with { Height = last.Uncut, GaveUp = true } : last with { Height = planned };
            }
        }

        if (!(next.Height >= 1) || double.IsInfinity(next.Height))
        {
            return;
        }

        for (int i = 0; i < _chSeen.Count; i++)
        {
            if (_chSeen[i].Box == box)
            {
                _chSeen[i] = next;
                return;
            }
        }

        _chSeen.Add(next);
    }

    // A flex or grid container in balanced columns is unfolded for the column height of the plan before, which what the unfolding
    // pushes down can make taller. A later layout pass then unfolds it for the height balancing ended with.
    private readonly List<(int Box, double Height)> _uhUse = [];
    private readonly List<(int Box, double Height)> _uhSeen = [];
    private double _ufH;
    private bool _ufTooTall;

    private double UnfoldHeight(int box)
    {
        foreach ((int b, double h) in _uhUse)
        {
            if (b == box)
            {
                return h;
            }
        }

        return double.NaN;
    }

    private void NoteUnfoldHeight(int box, double used, double final, bool overflows)
    {
        if (!(final >= 1) || double.IsInfinity(final) || ((!overflows || Math.Abs(final - used) <= Eps) && double.IsNaN(UnfoldHeight(box))))
        {
            return;
        }

        for (int i = 0; i < _uhSeen.Count; i++)
        {
            if (_uhSeen[i].Box == box)
            {
                _uhSeen[i] = (box, final);
                return;
            }
        }

        if (_uhSeen.Count < MaxIntervals)
        {
            _uhSeen.Add((box, final));
        }
    }

    // Loads the positioned-box intervals of a box for balancing one row: all of them (from < 0), or the ones that start inside the strip range [from, to).
    private void LoadHints(int box, double from = -1, double to = double.PositiveInfinity)
    {
        _balIvN = 0;
        _balRowStart = from < 0 ? 0 : from;
        for (int i = 0; i < _ivUseN && _balIvN < MaxIntervals; i++)
        {
            if (_ivUse[i].Box == box && (from < 0 || (_ivUse[i].Start >= from - Eps && _ivUse[i].Start < to - Eps)))
            {
                Put(ref _balIv, _balIvN++, _ivUse[i]);
            }
        }
    }

    private void NoteHint(int box)
    {
        if (box < 0 || _ivCurN == 0)
        {
            return;
        }

        if (_ivSeen.Length < _ivSeenN + _ivCurN)
        {
            Array.Resize(ref _ivSeen, Math.Max(_ivSeenN + _ivCurN, _ivSeen.Length * 2));
            Array.Resize(ref _ivUse, _ivSeen.Length);
        }

        for (int i = 0; i < _ivCurN; i++)
        {
            _ivSeen[_ivSeenN] = _ivCur[i];
            _ivSeen[_ivSeenN].Box = box;
            _ivSeenN++;
        }
    }

    /// <summary>Makes what the last pass found the input of the next; false when that is what the last pass was given.</summary>
    internal bool AdvanceHints()
    {
        bool changed = _ivSeenN != _ivUseN;
        for (int i = 0; !changed && i < _ivSeenN; i++)
        {
            ref Interval a = ref _ivSeen[i];
            ref Interval b = ref _ivUse[i];
            changed = a.Box != b.Box || a.Start != b.Start || a.End != b.End || a.Mono != b.Mono || a.Least != b.Least;
        }

        if (_ivUse.Length < _ivSeenN)
        {
            Array.Resize(ref _ivUse, _ivSeen.Length);
        }

        Array.Copy(_ivSeen, _ivUse, _ivSeenN);
        _ivUseN = _ivSeenN;
        _ivSeenN = 0;
        changed |= _chSeen.Count != _chUse.Count;
        for (int i = 0; !changed && i < _chSeen.Count; i++)
        {
            changed = _chSeen[i] != _chUse[i];
        }

        _chUse.Clear();
        _chUse.AddRange(_chSeen);
        _chSeen.Clear();
        _chWanted.Clear();
        changed |= _uhSeen.Count != _uhUse.Count;
        for (int i = 0; !changed && i < _uhSeen.Count; i++)
        {
            changed = _uhSeen[i] != _uhUse[i];
        }

        _uhUse.Clear();
        _uhUse.AddRange(_uhSeen);
        _uhSeen.Clear();
        return changed;
    }

    // Whether the container being fragmented has a definite block size (see PlanRecord.DefiniteH); an auto-height multicol container grows to hold what overflows its blocks.
    private bool _heightDefinite = true;
    private int[] _oofNode = new int[32];
    private double[] _oofTop = new double[32];
    private bool[] _oofCb = new bool[32];
    private bool[] _oofClip = new bool[32];

    // Whether the bottom of an in-flow box (strip offset bottom) lies below the border box of its parent, whose top is parentTop: a
    // fixed-height parent does not contain it, and the part below continues in the fragmentainers that follow (CSS Break 3 section 5.1).
    private bool OverflowsParent(int node, double parentTop, double bottom)
    {
        int parent = _t.ParentOf(node);
        if (parent < 0 || parent == _oofRoot || (FragmentKind)_t.KindOf(parent) != FragmentKind.Box)
        {
            return false;
        }

        return bottom > parentTop + _t.BorderBoxOf(parent).Height + Eps;
    }

    // An inline box makes no fragment, so a positioned one that contains an abspos box is found in the box tree (CSS Position 3 section 2.1).
    private static bool InPositionedInline(Box box)
    {
        Box p = box.Parent;
        for (int depth = 0; depth < 64 && !p.IsNull && p.Level == BoxLevel.Inline; depth++, p = p.Parent)
        {
            if (p.Values.Position != PositionKind.Static)
            {
                return true;
            }
        }

        return false;
    }

    // A filter on an inline box that a block split makes it the containing block of the fixed boxes in those blocks.
    private bool InFilteredSplitInline(Box box) => box.Values.Position == PositionKind.Fixed && BlockLayoutEngine.SplitFilterInline(_boxes, box) >= 0;

    // The unbreakable boxes of the flow, for the columns that overflow adds after the planned ones: those are not sliced by the planner.
    private (double Top, double Bottom, bool Follows)[] _monoSpans = new (double, double, bool)[8];
    private int _monoN;

    // Where a column that starts at start and would end at end really ends (CSS Fragmentation 3 section 4.1): an unbreakable box crossing
    // the end moves to the next column when there is a break before it, and otherwise overflows, the column reaching to its end.
    private double ColumnEndPastMonoliths(double start, double end)
    {
        for (int pass = 0; pass < 8; pass++)
        {
            double moved = end;
            for (int i = 0; i < _monoN; i++)
            {
                (double top, double bottom, bool follows) = _monoSpans[i];
                if (top < moved - Eps && bottom > moved + Eps)
                {
                    if (follows && top > start + Eps && bottom - top <= end - start + Eps)
                    {
                        return top;
                    }

                    moved = bottom;
                }
            }

            if (moved <= end)
            {
                break;
            }

            end = moved;
        }

        return end;
    }

    // Whether Apply places this box by AnchoredToFirstPage, asked before the frames that reads exist. A vertical root's boxes are
    // counted in the strip.
    private bool AnchoredToPages(Box b, double top, double height)
    {
        if (_kind != FragmentationKind.Page || BlockEndOffsets || (!b.Parent.IsNull && b.Parent.Context is FormattingContext.Flex or FormattingContext.Grid))
        {
            return false;
        }

        int depth = 0;
        for (Box p = b.Parent; !p.IsNull; p = p.Parent)
        {
            if (p.Values.Position != PositionKind.Static || p.Values.WillChangePosition || p.Values.CreatesTransformContext || p.Values.CreatesFilterContainingBlock || ++depth > 512)
            {
                return false;
            }
        }

        return SitsOnEndToEndPages(b, top, height);
    }

    // Walks every fragment once, in tree order with an explicit stack, tracking whether a positioned (or transformed) box is open.
    private void ComputeOofExtent(int root, double rootTop)
    {
        _oofEnd = _blockEnd = _anchoredEnd = double.NegativeInfinity;
        _ivCurN = 0;
        _oofRoot = root;
        _absN = 0;
        _monoN = 0;
        int sp = 0;
        int node = _t.FirstChildOf(root);
        double top = rootTop;
        bool cb = _kind == FragmentationKind.Page, clip = false;
        int steps = 0, absDepth = int.MaxValue;
        while (true)
        {
            if (node < 0)
            {
                if (sp == 0)
                {
                    return;
                }

                sp--;
                node = _t.NextSiblingOf(_oofNode[sp]);
                top = _oofTop[sp];
                cb = _oofCb[sp];
                clip = _oofClip[sp];
                continue;
            }

            if (++steps > 4_000_000)
            {
                return;
            }

            Rect r = _t.BorderBoxOf(node);
            double nodeTop = top + r.Y;
            bool childCb = cb, childClip = clip;
            if (!clip && _kind == FragmentationKind.Column && sp > 0 && (FragmentKind)_t.KindOf(node) == FragmentKind.Column
                && r.Bottom > _t.BorderBoxOf(_oofNode[sp - 1]).Height + Eps)
            {
                // A nested container whose positioned content made further rows reaches into the columns after its own.
                _oofEnd = Math.Max(_oofEnd, nodeTop + r.Height);
            }

            if ((FragmentKind)_t.KindOf(node) == FragmentKind.Box)
            {
                Box b = _boxes.Make(_t.BoxOf(node));
                ref readonly ComputedValues v = ref b.Values;
                bool abs = IsAbsolute(b);
                if (sp <= absDepth)
                {
                    absDepth = abs ? sp : int.MaxValue;
                }
                else if (_kind == FragmentationKind.Column && !clip && r.Height > Eps && _ivCurN < MaxIntervals && AvoidInside(v.BreakInside))
                {
                    // Multicol 1 section 7.1: balancing makes room for content that cannot break, inside positioned boxes too.
                    Put(ref _ivCur, _ivCurN++, new Interval { Start = nodeTop, End = nodeTop + r.Height, Least = true });
                }

                bool viewportFixed = v.Position == PositionKind.Fixed && !(_kind == FragmentationKind.Column && abs && HeldByAncestor(sp, b));
                if (!clip && v.Position != PositionKind.Relative && v.Position != PositionKind.Sticky && ((!abs && b.Level == BoxLevel.Block && (_kind == FragmentationKind.Page || (_heightDefinite && OverflowsParent(node, top, nodeTop + r.Height) && !IsMono(node, b)))) || (abs && (cb || InPositionedInline(b) || InFilteredSplitInline(b)) && !viewportFixed && (!IsMono(node, b) || (_kind == FragmentationKind.Page && v.Position == PositionKind.Absolute && v.Contain != 0 && v.OverflowY is OverflowKind.Visible or OverflowKind.Clip)) && !ParentUnfolded(node))))
                {
                    // In-flow boxes that overflow a fixed-height parent are printed on the pages after it, like abspos boxes (Break 3 §5.1).
                    double h = r.Height;
                    // Transforms are applied after fragmentation (CSS Break 3 section 2): a transformed positioned box takes the pages of
                    // its layout box, not of what its transformed descendants cover, which nested scales can make astronomically large.
                    if (abs && !ClipsBlockOverflow(b) && !v.HasTransform)
                    {
                        h = Math.Max(h, _t.OverflowOf(node).Bottom);
                    }

                    if (abs && AnchoredToPages(b, nodeTop, r.Height))
                    {
                        _anchoredEnd = Math.Max(_anchoredEnd, nodeTop + h);
                    }
                    else
                    {
                        _oofEnd = Math.Max(_oofEnd, nodeTop + h);
                    }

                    if (!abs)
                    {
                        _blockEnd = Math.Max(_blockEnd, nodeTop + h);
                    }

                    if (abs && !viewportFixed)
                    {
                        NoteAbsNode(node);
                    }

                    if (abs && _ivCurN < MaxIntervals)
                    {
                        Put(ref _ivCur, _ivCurN++, new Interval { Start = nodeTop, End = nodeTop + h, Mono = Monolithic(b) });
                    }
                }

                if (_kind == FragmentationKind.Column && r.Height > Eps && _monoN < MaxIntervals && (v.HasSizeContainment || IsMono(node, b)) && !v.IsMulticol)
                {
                    int parent = _t.ParentOf(node);
                    if (_monoN == _monoSpans.Length)
                    {
                        Array.Resize(ref _monoSpans, _monoN * 2);
                    }

                    _monoSpans[_monoN++] = (nodeTop, nodeTop + r.Height, parent >= 0 && _t.FirstChildOf(parent) != node);
                }

                if (ClipsBlockOverflow(b) || (_kind == FragmentationKind.Column && IsMono(node, b) && !b.Values.IsMulticol))
                {
                    // What a monolithic box holds is part of it: it never makes fragmentainers of its own.
                    childClip = true;
                }

                if (v.Position != PositionKind.Static || v.WillChangePosition || v.CreatesTransformContext || v.CreatesFilterContainingBlock)
                {
                    childCb = true;
                }
            }

            int child = _t.FirstChildOf(node);
            if (child >= 0)
            {
                if (sp == _oofNode.Length)
                {
                    Array.Resize(ref _oofNode, sp * 2);
                    Array.Resize(ref _oofTop, sp * 2);
                    Array.Resize(ref _oofCb, sp * 2);
                    Array.Resize(ref _oofClip, sp * 2);
                }

                _oofNode[sp] = node;
                _oofTop[sp] = top;
                _oofCb[sp] = cb;
                _oofClip[sp] = clip;
                sp++;
                top = nodeTop;
                cb = childCb;
                clip = childClip;
                node = child;
            }
            else
            {
                node = _t.NextSiblingOf(node);
            }
        }
    }

    // Whether a box open above this one in the walk holds fixed boxes: it is transformed or filtered (CSS Transforms 1 section 3, Filter
    // Effects 1 section 5). Only the nearest boxes are asked, which bounds the work in a deep tree.
    private bool HeldByAncestor(int sp, Box box)
    {
        Box p = box.Parent;
        for (int depth = 0; depth < 64 && !p.IsNull && p.Level == BoxLevel.Inline; depth++, p = p.Parent)
        {
            if (p.Values.CreatesFilterContainingBlockOnInline)
            {
                return true;
            }
        }

        if (InFilteredSplitInline(box))
        {
            return true;
        }

        for (int i = sp - 1; i >= 0 && i >= sp - 64; i--)
        {
            if ((FragmentKind)_t.KindOf(_oofNode[i]) == FragmentKind.Box && _boxes.Make(_t.BoxOf(_oofNode[i])).Values is var a
                && (a.CreatesTransformContext || a.CreatesFilterContainingBlock))
            {
                return true;
            }
        }

        return false;
    }
}

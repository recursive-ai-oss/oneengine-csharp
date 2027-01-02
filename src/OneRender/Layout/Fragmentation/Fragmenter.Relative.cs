using OneRender.Style;
using OneRender.Tree;

namespace OneRender.Layout;

internal sealed partial class Fragmenter
{
    // CSS Positioned Layout 3 §3.1 and Break 3 §5.3: a relative offset moves each fragment of a box after the box has been fragmented;
    // it never changes where the box breaks. Block layout bakes the offset into the border box, so the strip is put back to the
    // unshifted position before the columns are planned and every piece is moved again once the columns are applied.
    private struct RelRecord
    {
        public int Frag;
        public double Dx;
        public double Dy;
    }

    private const int MaxRelative = 1_000_000;
    private RelRecord[] _rel = new RelRecord[16];
    private int _relN;
    private int[] _relAt = [];

    /// <summary>The relative offsets taken off fragment <paramref name="node"/> and those around it, up to but not including
    /// <paramref name="stop"/>, while the columns are planned: what has to be added to see it where it will be painted in its column.</summary>
    internal (double Dx, double Dy) UnshiftedBy(FragmentTree tree, int node, int stop)
    {
        double dx = 0, dy = 0;
        if (_relN > 0 && ReferenceEquals(tree, _t))
        {
            for (int n = node, guard = 0; n >= 0 && n != stop && guard < 4096; n = tree.ParentOf(n), guard++)
            {
                if (n < _relAt.Length && _relAt[n] > 0)
                {
                    dx += _rel[_relAt[n] - 1].Dx;
                    dy += _rel[_relAt[n] - 1].Dy;
                }
            }
        }

        return (dx, dy);
    }

    private void ClearRelative()
    {
        if (_relN > 0)
        {
            for (int i = 0; i < _relN; i++)
            {
                if (_rel[i].Frag < _relAt.Length)
                {
                    _relAt[_rel[i].Frag] = 0;
                }
            }

            _relN = 0;
        }
    }

    private void DropRelativeFrom(int fragmentCount)
    {
        int w = 0;
        for (int i = 0; i < _relN; i++)
        {
            if (_rel[i].Frag >= fragmentCount)
            {
                if (_rel[i].Frag < _relAt.Length)
                {
                    _relAt[_rel[i].Frag] = 0;
                }

                continue;
            }

            if (w != i)
            {
                _rel[w] = _rel[i];
                _relAt[_rel[w].Frag] = w + 1;
            }

            w++;
        }

        _relN = w;
    }

    // Puts every relatively positioned box of the strip under root back where the flow placed it.
    private void UnshiftRelative(FragmentTree tree, int root, double colW)
    {
        _t = tree;
        UseBoxes(tree.Boxes);
        // A vertical root cuts the strip along x, and the physical offsets apply to it the same way. Inline-level boxes carry their offset
        // in their line and keep the baked one, as do boxes in a flow of another writing mode than the root's.
        if (tree.BoxOf(root) < 0)
        {
            return;
        }

        WritingModeKind flow = _boxes.Make(tree.BoxOf(root)).Values.WritingMode;
        int node = tree.FirstChildOf(root);
        int steps = 0;
        while (node >= 0)
        {
            if (++steps > 4_000_000)
            {
                return;
            }

            if ((FragmentKind)tree.KindOf(node) == FragmentKind.Box)
            {
                Box b = _boxes.Make(tree.BoxOf(node));
                if (!b.IsNull && (b.Values.Position == PositionKind.Relative || _boxes.SplitOriginOf(b.Index) >= 0) && b.Level == BoxLevel.Block && b.Values.WritingMode == flow && b.Values.Floating == FloatKind.None && (b.Flags & BoxTraits.OutOfFlow) == 0
                    && (node >= _relAt.Length || _relAt[node] == 0) && _relN < MaxRelative)
                {
                    int parent = tree.ParentOf(node);
                    double w = colW;
                    bool rtl = false;
                    if (parent != root && parent >= 0 && (FragmentKind)tree.KindOf(parent) == FragmentKind.Box)
                    {
                        Rect pr = tree.BorderBoxOf(parent);
                        Insets pb = tree.BorderOf(parent), pp = tree.PaddingOf(parent);
                        w = Math.Max(0, pr.Width - pb.Left - pb.Right - pp.Left - pp.Right);
                        rtl = _boxes.Make(tree.BoxOf(parent)).Values.Direction == DirectionKind.Rtl;
                    }

                    Rect r = tree.BorderBoxOf(node);
                    BlockLayoutEngine.RelativeOffset(in b.Values, w, double.NaN, rtl, out double dx, out double dy, r.Width);
                    // CSS2 section 9.4.3: the offset of a relatively positioned inline box that a block split moves the block too.
                    for (int io = _boxes.SplitOriginOf(b.Index), up = 0; io >= 0 && up < 256 && _boxes.Make(io).Kind == BoxKind.Inline; io = _boxes.ParentOf(io), up++)
                    {
                        BlockLayoutEngine.RelativeOffset(in _boxes.Make(io).Values, w, double.NaN, rtl, out double idx, out double idy);
                        dx += idx;
                        dy += idy;
                    }
                    if (dx != 0 || dy != 0)
                    {
                        NoteRelative(node, dx, dy);
                        tree.SetBorderBox(new Fragment(tree, node), new Rect(r.X - dx, r.Y - dy, r.Width, r.Height));
                    }
                }
            }

            int child = tree.FirstChildOf(node);
            if (child >= 0)
            {
                node = child;
                continue;
            }

            while (node >= 0 && node != root && tree.NextSiblingOf(node) < 0)
            {
                node = tree.ParentOf(node);
            }

            if (node < 0 || node == root)
            {
                return;
            }

            node = tree.NextSiblingOf(node);
        }
    }

    // A fixed box at its static position is placed against the unshifted strip, but its place in its containing block counts the offsets
    // of the relative boxes in between (CSS Position 3 section 3.5): the columns are cut where it lies there.
    internal void ShiftStaticPositioned(FragmentTree tree)
    {
        _t = tree;
        if (_planN > 1)
        {
            LiftPositionedOutOfColumns(tree);
        }

        if (_relN > 0)
        {
            MovePositioned(tree, 1);
        }

        // As for the strip (see UnshiftRelative), vertical writing modes keep the baked offsets.
        if (_planN > 0 && tree.BoxOf(0) >= 0 && _boxes.Make(tree.BoxOf(0)).Values.WritingMode == WritingModeKind.HorizontalTb)
        {
            UnshiftInInlines(tree);
        }
    }

    // An absolutely positioned box in a relatively positioned inline box was laid out where the inline box is painted, offsets
    // included, while the blocks around it are cut where the flow put them: it is cut there too (CSS Break 3 section 5.3).
    private void UnshiftInInlines(FragmentTree tree)
    {
        int node = 0;
        for (int steps = 0; node >= 0 && steps < 4_000_000; steps++)
        {
            if ((FragmentKind)tree.KindOf(node) == FragmentKind.Box && (node >= _relAt.Length || _relAt[node] == 0) && _relN < MaxRelative)
            {
                Box b = _boxes.Make(tree.BoxOf(node));
                if (!b.IsNull && IsAbsolute(b) && b.Values.Position == PositionKind.Absolute)
                {
                    UnshiftInInline(tree, node, in b);
                }

                // A positioned box is laid out after the strips are planned, so the relative boxes in it still carry their offsets.
                if (!b.IsNull && IsAbsolute(b) && tree.FirstChildOf(node) >= 0)
                {
                    UnshiftRelative(tree, node, tree.BorderBoxOf(node).Width);
                }
            }

            int child = tree.FirstChildOf(node);
            if (child >= 0)
            {
                node = child;
                continue;
            }

            while (node > 0 && tree.NextSiblingOf(node) < 0)
            {
                node = tree.ParentOf(node);
            }

            node = node > 0 ? tree.NextSiblingOf(node) : -1;
        }
    }

    private void UnshiftInInline(FragmentTree tree, int node, in Box box)
    {
        double width = tree.ParentOf(node) is int parent and >= 0 ? tree.BorderBoxOf(parent).Width : 0;
        int io = _boxes.SplitOriginOf(box.Index);
        io = io >= 0 ? io : _boxes.ParentOf(box.Index);
        double dx = 0, dy = 0;
        for (int up = 0; io >= 0 && up < 256 && _boxes.Make(io).Kind == BoxKind.Inline; io = _boxes.ParentOf(io), up++)
        {
            Box a = _boxes.Make(io);
            if (a.Values.Position == PositionKind.Relative)
            {
                BlockLayoutEngine.RelativeOffset(in a.Values, width, double.NaN, a.Values.Direction == DirectionKind.Rtl, out double idx, out double idy);
                dx += idx;
                dy += idy;
            }
        }

        if (dx != 0 || dy != 0)
        {
            Rect r = tree.BorderBoxOf(node);
            NoteRelative(node, dx, dy);
            tree.SetBorderBox(new Fragment(tree, node), new Rect(r.X - dx, r.Y - dy, r.Width, r.Height));
        }
    }

    private void NoteRelative(int node, double dx, double dy)
    {
        if (_relN == _rel.Length)
        {
            Array.Resize(ref _rel, _relN * 2);
        }

        if (_relAt.Length <= node)
        {
            Array.Resize(ref _relAt, Math.Max(node + 1, Math.Max(64, _relAt.Length * 2)));
        }

        _rel[_relN++] = new RelRecord { Frag = node, Dx = dx, Dy = dy };
        _relAt[node] = _relN;
    }

    // A box with insets in both axes is placed by its containing block alone. Where that lies outside a multi-column container the box
    // is written in, the box is no part of those columns (CSS Position 3 section 2.1): it goes under its containing block, so that only
    // what fragments the containing block cuts it.
    private void LiftPositionedOutOfColumns(FragmentTree tree)
    {
        List<(int Node, int Holder)>? lifts = null;
        int node = 0;
        for (int steps = 0; node >= 0 && steps < 4_000_000; steps++)
        {
            if ((FragmentKind)tree.KindOf(node) == FragmentKind.Box)
            {
                Box b = _boxes.Make(tree.BoxOf(node));
                if (!b.IsNull && b.Values.Position is PositionKind.Absolute or PositionKind.Fixed
                    && (b.Values.Top.Kind != LengthKind.Auto || b.Values.Bottom.Kind != LengthKind.Auto)
                    && (b.Values.Left.Kind != LengthKind.Auto || b.Values.Right.Kind != LengthKind.Auto)
                    && HolderBeyondColumns(b) is { IsNull: false } holder && tree.FragmentOf(holder) is { IsNull: false } held)
                {
                    // An inline box's own piece does not hold blocks: the block around it does.
                    int under = holder.Kind == BoxKind.Inline ? tree.ParentOf(held.Index) : held.Index;
                    if (under >= 0 && under != tree.ParentOf(node))
                    {
                        (lifts ??= []).Add((node, under));
                    }
                }
            }

            int child = tree.FirstChildOf(node);
            if (child >= 0)
            {
                node = child;
                continue;
            }

            while (node > 0 && tree.NextSiblingOf(node) < 0)
            {
                node = tree.ParentOf(node);
            }

            node = node > 0 ? tree.NextSiblingOf(node) : -1;
        }

        if (lifts is null)
        {
            return;
        }

        foreach ((int lifted, int holder) in lifts)
        {
            Rect at = tree.AbsoluteBorderBox(new Fragment(tree, lifted)), origin = tree.AbsoluteBorderBox(new Fragment(tree, holder));
            tree.Reparent(new Fragment(tree, lifted), new Fragment(tree, holder));
            tree.SetBorderBox(new Fragment(tree, lifted), new Rect(at.X - origin.X, at.Y - origin.Y, at.Width, at.Height));
        }
    }

    // The containing block of a positioned box, when a multi-column container lies between the two; the null box otherwise. The nearest
    // 256 ancestors are asked.
    private Box HolderBeyondColumns(Box box)
    {
        bool fixedBox = box.Values.Position == PositionKind.Fixed, columns = false;
        Box a = box.Parent;
        int filtered = fixedBox ? BlockLayoutEngine.SplitFilterInline(_boxes, box) : -1;
        for (int guard = 0; !a.IsNull && guard < 256; guard++, a = a.Parent)
        {
            ref readonly ComputedValues av = ref a.Values;
            if (av.CreatesTransformContext || av.CreatesFilterContainingBlock || (!fixedBox && av.Position != PositionKind.Static))
            {
                return columns ? a : default;
            }

            columns |= av.IsMulticol;
            // The blocks that split the inline stand beside its pieces, not under them: the split's origin names it.
            if (filtered >= 0 && SplitFrom(a.Index, filtered))
            {
                return columns ? _boxes.Make(filtered) : default;
            }
        }

        return default;
    }

    // Whether the block is one that splits the inline box, directly or through the inline boxes inside that one.
    private bool SplitFrom(int block, int inline)
    {
        for (int io = _boxes.SplitOriginOf(block), up = 0; io >= 0 && up < 64 && _boxes.Make(io).Kind == BoxKind.Inline; io = _boxes.ParentOf(io), up++)
        {
            if (io == inline)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Moves every piece of every relatively positioned box in the strips that were fragmented by the offset it was given.</summary>
    internal void ApplyRelative(FragmentTree tree)
    {
        MoveRelativePieces(tree, 0);
        if (_relN > 0)
        {
            MovePositioned(tree, -1);
            Array.Clear(_relAt);
        }

        ClearRelative();
    }

    /// <summary>The same for the boxes at fragment <paramref name="first"/> and later alone: a flow root with another writing mode than its
    /// parent's has its columns cut, and their offsets applied, before it is turned into the page's axes.</summary>
    internal void ApplyRelativeFrom(FragmentTree tree, int first)
    {
        MoveRelativePieces(tree, first);
        DropRelativeFrom(first);
    }

    private void MoveRelativePieces(FragmentTree tree, int first)
    {
        _t = tree;
        for (int i = 0; i < _relN; i++)
        {
            RelRecord rec = _rel[i];
            if (rec.Frag < first)
            {
                continue;
            }

            int pieces = 0;
            for (Fragment f = new Fragment(tree, rec.Frag); !f.IsNull && pieces < MaxFragmentainers; f = f.NextOfBox, pieces++)
            {
                int piece = f.Index;
                if (_relAt.Length <= piece)
                {
                    Array.Resize(ref _relAt, Math.Max(piece + 1, _relAt.Length * 2));
                }

                _relAt[piece] = i + 1;
                Rect r = tree.BorderBoxOf(piece);
                Rect moved = new(r.X + rec.Dx, r.Y + rec.Dy, r.Width, r.Height);
                tree.SetBorderBox(new Fragment(tree, piece), moved);
                // The ancestors' scrollable overflow reaches the moved piece and what it holds.
                Rect ov = tree.OverflowOf(piece);
                double l = moved.X + ov.X, t = moved.Y + ov.Y, rr = moved.X + ov.Right, bb = moved.Y + ov.Bottom;
                int a = tree.ParentOf(piece);
                for (int guard = 0; a >= 0 && guard < 100_000; guard++)
                {
                    Rect ar = tree.BorderBoxOf(a);
                    bool clip = false, contains = false;
                    if ((FragmentKind)tree.KindOf(a) == FragmentKind.Box)
                    {
                        Box ab = _boxes.Make(tree.BoxOf(a));
                        ref readonly ComputedValues v = ref ab.Values;
                        clip = ab.Index != _viewportSource && v.OverflowX != OverflowKind.Visible && v.OverflowY != OverflowKind.Visible;
                        // Containment 2 sections 3.2 and 3.4: what overflows a layout- or paint-contained box is not scrollable overflow of the
                        // boxes around it.
                        contains = v.HasLayoutOrPaintContainment && ab.Index != _viewportSource;
                    }

                    if (clip)
                    {
                        break;
                    }

                    Rect ao = tree.OverflowOf(a);
                    double nl = Math.Min(ao.X, l), nt = Math.Min(ao.Y, t), nr = Math.Max(ao.Right, rr), nb = Math.Max(ao.Bottom, bb);
                    if (nl != ao.X || nt != ao.Y || nr != ao.Right || nb != ao.Bottom)
                    {
                        tree.SetOverflowRaw(a, new Rect(nl, nt, nr - nl, nb - nt));
                    }

                    if (contains)
                    {
                        break;
                    }

                    l += ar.X;
                    t += ar.Y;
                    rr += ar.X;
                    bb += ar.Y;
                    a = tree.ParentOf(a);
                }
            }
        }
    }

    // Before the cut (sign 1) the fixed boxes at their static position are given the offsets; afterwards (sign -1) every fixed box
    // already sits where its containing block has it, so moving the relative boxes above it must not move it again.
    private void MovePositioned(FragmentTree tree, int sign)
    {
        int node = 0;
        for (int steps = 0; node >= 0 && steps < 4_000_000; steps++)
        {
            if ((FragmentKind)tree.KindOf(node) == FragmentKind.Box)
            {
                Box b = _boxes.Make(tree.BoxOf(node));
                if (!b.IsNull && b.Values.Position == PositionKind.Fixed)
                {
                    ref readonly ComputedValues v = ref b.Values;
                    (double dx, double dy) = OffsetsBelowContainingBlock(tree, in b);
                    if (sign > 0)
                    {
                        dx = v.Left.Kind == LengthKind.Auto && v.Right.Kind == LengthKind.Auto ? dx : 0;
                        dy = v.Top.Kind == LengthKind.Auto && v.Bottom.Kind == LengthKind.Auto ? dy : 0;
                    }

                    if (dx != 0 || dy != 0)
                    {
                        Rect r = tree.BorderBoxOf(node);
                        tree.SetBorderBox(new Fragment(tree, node), new Rect(r.X + (sign * dx), r.Y + (sign * dy), r.Width, r.Height));
                    }
                }
            }

            int child = tree.FirstChildOf(node);
            if (child >= 0)
            {
                node = child;
                continue;
            }

            while (node > 0 && tree.NextSiblingOf(node) < 0)
            {
                node = tree.ParentOf(node);
            }

            node = node > 0 ? tree.NextSiblingOf(node) : -1;
        }
    }

    // The offsets of the unshifted relative boxes between a fixed box and its containing block, looked for in the nearest 256
    // ancestors. (A relative box above an absolute one contains it, so only fixed boxes have any.) The box tree is asked, as a piece of
    // the box can hang from an ancestor's piece above those boxes.
    private (double Dx, double Dy) OffsetsBelowContainingBlock(FragmentTree tree, in Box box)
    {
        double dx = 0, dy = 0;
        Box a = box.Parent;
        int filtered = BlockLayoutEngine.SplitFilterInline(_boxes, box);
        for (int guard = 0; !a.IsNull && guard < 256; guard++, a = a.Parent)
        {
            ref readonly ComputedValues av = ref a.Values;
            if (av.CreatesTransformContext || av.CreatesFilterContainingBlock)
            {
                break;
            }

            bool splits = filtered >= 0 && SplitFrom(a.Index, filtered);
            if ((av.Position == PositionKind.Relative || splits) && tree.FragmentOf(a) is { IsNull: false } f && f.Index < _relAt.Length && _relAt[f.Index] > 0)
            {
                dx += _rel[_relAt[f.Index] - 1].Dx;
                dy += _rel[_relAt[f.Index] - 1].Dy;
                if (splits)
                {
                    // The filtered inline box is the containing block: its own offsets, which its blocks carry, move that.
                    double width = tree.ParentOf(f.Index) is int parent and >= 0 ? tree.BorderBoxOf(parent).Width : 0;
                    for (int io = filtered, up = 0; io >= 0 && up < 256 && _boxes.Make(io).Kind == BoxKind.Inline; io = _boxes.ParentOf(io), up++)
                    {
                        ref readonly ComputedValues iv = ref _boxes.Make(io).Values;
                        BlockLayoutEngine.RelativeOffset(in iv, width, double.NaN, iv.Direction == DirectionKind.Rtl, out double idx, out double idy);
                        dx -= idx;
                        dy -= idy;
                    }
                }
            }

            if (splits)
            {
                break;
            }
        }

        return (dx, dy);
    }
}

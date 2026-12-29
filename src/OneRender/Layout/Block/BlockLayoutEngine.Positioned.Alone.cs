using OneRender.Style;
using OneRender.Tree;

namespace OneRender.Layout;

public sealed partial class BlockLayoutEngine
{
    // ---- an out-of-flow box laid out alone ----
    //
    // A list of suggestions, a menu or a popup changes what it holds and with it its height. Nothing in flow reads that height, so the box is laid out alone
    // at the width it had, and only the scrollable overflow of its containing block can change.

    // Positioned, of a width its content has no say in.
    private static bool OutOfFlowOfDefiniteWidth(Box b)
    {
        ref readonly ComputedValues v = ref b.Values;
        if (!IsPositioned(in v) || !PlainLength(v.MinWidth) || !PlainLength(v.MaxWidth))
        {
            return false;
        }

        return v.Width.Kind is LengthKind.Px or LengthKind.Percent
            || (v.Width.Kind == LengthKind.Auto && v.Left.Kind != LengthKind.Auto && v.Right.Kind != LengthKind.Auto && b.Kind != BoxKind.Replaced);
    }

    // Whether the box's position follows from its new height alone (CSS2 section 10.6.4): the height comes from the content, at most one of top and
    // bottom is set, and where neither is, the static position is that of a block's child, which its height does not move.
    private static bool PositionedMayResize(Box b)
    {
        ref readonly ComputedValues v = ref b.Values;
        if (!IsPositioned(in v) || b.Kind == BoxKind.Replaced || v.Height.Kind != LengthKind.Auto || v.HasTransform || v.AnchorData is not null || v.AspectRatio > 0
            || !PlainLength(v.MinHeight) || !PlainLength(v.MaxHeight))
        {
            return false;
        }

        bool top = v.Top.Kind != LengthKind.Auto, bottom = v.Bottom.Kind != LengthKind.Auto;
        if (top && bottom)
        {
            return false;
        }

        return top || bottom || (b.Parent is { IsNull: false } p && p.Context is FormattingContext.Block or FormattingContext.FlowRoot
            && v.AlignSelf is AlignKind.Auto or AlignKind.Normal);
    }

    // Whether a positioned box below `root` that did not change, and so is copied where it stood, is placed or sized by a height above it.
    private static bool CopiesBoxesPlacedByHeight(BoxTree boxes, int root)
    {
        for (int b = boxes.FirstChildOf(root); b >= 0;)
        {
            ref readonly ComputedValues v = ref boxes.Make(b).Values;
            if (IsPositioned(in v) && !boxes.IsDirty(b)
                && (v.Bottom.Kind != LengthKind.Auto || v.Top.Kind is not (LengthKind.Auto or LengthKind.Px) || v.Height.Kind is not (LengthKind.Auto or LengthKind.Px)
                    || !PlainLength(v.MinHeight) || !PlainLength(v.MaxHeight)))
            {
                return true;
            }

            int next = boxes.FirstChildOf(b);
            while (next < 0 && b != root)
            {
                next = boxes.NextSiblingOf(b);
                b = next < 0 ? boxes.ParentOf(b) : b;
            }

            b = next;
        }

        return false;
    }

    // What a positioned box that changed does to the containing block it adds its overflow to (CSS Overflow 3 section 2.2). `block` is -1 when
    // no rectangle changes; otherwise it is the containing block's fragment with the overflow it had and has now, and the carry goes on from there.
    private bool PositionedOverflow(BoxTree boxes, FragmentTree output, int c, Rect oldBox, Rect oldOverflow, Rect newBox, Rect newOverflow,
        out int block, out Rect was, out Rect now)
    {
        block = -1;
        was = now = default;
        // The containing block is looked for among the boxes: a positioned inline box is one and has no fragment above this one (CSS Position 3
        // section 2.1). So the fragments up to it have to be those of the box's ancestors, one for one.
        double dx = 0, dy = 0;
        int q = output.ParentOf(c);
        for (int anc = boxes.ParentOf(output.BoxOf(c)); ; anc = boxes.ParentOf(anc), q = output.ParentOf(q))
        {
            if (q < 0 || anc < 0 || output.BoxOf(q) != anc || (FragmentKind)output.KindOf(q) != FragmentKind.Box)
            {
                return Fail(Why.OverflowLine);
            }

            if (q == 0)
            {
                break;
            }

            ref readonly ComputedValues qv = ref boxes.Make(anc).Values;
            if (qv.HasTransform || qv.HasLayoutOrPaintContainment)
            {
                return Fail(Why.OverflowAbsolute, anc);
            }

            if (qv.Position != PositionKind.Static)
            {
                break;
            }

            Rect at = output.BorderBoxOf(q);
            dx += at.X;
            dy += at.Y;
        }

        ref readonly ComputedValues cv = ref boxes.Make(output.BoxOf(c)).Values;
        Contributed(in cv, false, new Rect(oldBox.X + dx, oldBox.Y + dy, oldBox.Width, oldBox.Height), in oldOverflow, out Edges a);
        Contributed(in cv, false, new Rect(newBox.X + dx, newBox.Y + dy, newBox.Width, newBox.Height), in newOverflow, out Edges b);
        if (SameBits(a.L, b.L) && SameBits(a.T, b.T) && SameBits(a.R, b.R) && SameBits(a.B, b.B))
        {
            return true;
        }

        Rect held = OverflowNow(output, q);
        Rect box = output.BorderBoxOf(q);
        // Inside what the block has already, and the old figure held none of its edges (or only one the block's border box holds too).
        if (b.L >= held.X && b.T >= held.Y && b.R <= held.Right && b.B <= held.Bottom
            && (a.L > held.X || (held.X == 0 && a.L >= 0)) && (a.T > held.Y || (held.Y == 0 && a.T >= 0))
            && (a.R < held.Right || (held.Right == box.Width && a.R <= box.Width)) && (a.B < held.Bottom || (held.Bottom == box.Height && a.B <= box.Height)))
        {
            return true;
        }

        // Otherwise the block's area is made again, where that is its border box and this box: a block in flow that neither scrolls nor clips and
        // holds nothing else that reaches out.
        ref readonly ComputedValues bv = ref boxes.Make(output.BoxOf(q)).Values;
        if (q == 0 || bv.OverflowX != OverflowKind.Visible || bv.OverflowY != OverflowKind.Visible || !HoldsNothingOutside(output, q, c, box.Width, box.Height))
        {
            return Fail(Why.OverflowAbsolute, output.BoxOf(q));
        }

        double l = Math.Min(0, b.L), t = Math.Min(0, b.T), r = Math.Max(box.Width, b.R), bottom = Math.Max(box.Height, b.B);
        block = q;
        was = held;
        now = new Rect(l, t, r - l, bottom - t);
        Carry(q, in now);
        return true;
    }

    // Whether every fragment below `root`, other than `skip` and what it holds, stays inside a rectangle of this size at the root.
    private static bool HoldsNothingOutside(FragmentTree t, int root, int skip, double width, double height)
    {
        double x = 0, y = 0;
        int f = t.FirstChildOf(root), seen = 0;
        while (f >= 0)
        {
            if (++seen > 4096)
            {
                return false;
            }

            bool down = false;
            if (f != skip)
            {
                Rect at = t.BorderBoxOf(f), ov = t.OverflowOf(f);
                double left = x + at.X + Math.Min(0, ov.X), top = y + at.Y + Math.Min(0, ov.Y);
                if (left < 0 || top < 0 || x + at.X + Math.Max(at.Width, ov.Right) > width || y + at.Y + Math.Max(at.Height, ov.Bottom) > height)
                {
                    return false;
                }

                if (t.FirstChildOf(f) >= 0)
                {
                    x += at.X;
                    y += at.Y;
                    f = t.FirstChildOf(f);
                    down = true;
                }
            }

            if (down)
            {
                continue;
            }

            while (f >= 0 && t.NextSiblingOf(f) < 0)
            {
                f = t.ParentOf(f);
                if (f == root)
                {
                    return true;
                }

                Rect at = t.BorderBoxOf(f);
                x -= at.X;
                y -= at.Y;
            }

            f = t.NextSiblingOf(f);
        }

        return true;
    }
}

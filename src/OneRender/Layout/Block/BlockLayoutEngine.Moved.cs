using System.Numerics;
using OneRender.Painting;
using OneRender.Style;
using OneRender.Tree;

namespace OneRender.Layout;

// A change of insets or of a transform that sizes nothing: the fragment is moved where it stands and nothing is laid out.
// It holds when the box's old and new areas both lie inside the border box of the box above it, so no scrollable overflow can change.
public sealed partial class BlockLayoutEngine
{
    /// <summary>How many updates moved boxes in place without a layout (a diagnostic for tests and tooling).</summary>
    internal int MovedLayouts { get; private set; }

    private (int Fragment, double Dx, double Dy)[] _moves = new (int, double, double)[8];

    internal bool TryMoveInPlace(BoxTree boxes, FragmentTree output)
    {
        int n = boxes.PlacementCount;
        if (n == 0 || _fontsChanged || output.Count == 0 || output.AnyScrollShift || (boxes.HazardOf(0) & BoxTree.HazardColumns) != 0)
        {
            return false;
        }

        if (_moves.Length < n)
        {
            _moves = new (int, double, double)[Math.Max(n, _moves.Length * 2)];
        }

        // Every box is judged before any is written.
        for (int i = 0; i < n; i++)
        {
            (int box, StyleId before) = boxes.PlacementAt(i);
            if (!CanMove(boxes, output, box, before, out _moves[i]))
            {
                return false;
            }
        }

        Delta.Reset(true);
        for (int i = 0; i < n; i++)
        {
            (int f, double dx, double dy) = _moves[i];
            output.MoveInPlace(f, dx, dy);
            Delta.Add(f, dx != 0 || dy != 0 ? (byte)(LayoutDelta.Changed | LayoutDelta.Moved) : LayoutDelta.Changed);
        }

        output.NoteMoved();
        MovedLayouts++;
        return true;
    }

    private bool CanMove(BoxTree boxes, FragmentTree output, int box, StyleId before, out (int, double, double) move)
    {
        move = default;
        Box b = boxes.Make(box);
        if (b.Kind != BoxKind.Container
            || b.Context is not (FormattingContext.Block or FormattingContext.FlowRoot or FormattingContext.Flex or FormattingContext.Grid)
            || !b.NextPiece.IsNull || b.Parent.IsNull || (boxes.HazardOf(box) & (BoxTree.HazardColumns | BoxTree.HazardForeign)) != 0
            || !SubtreeAllowsContainment(boxes, b))
        {
            return false;
        }

        // Something fixed below does not travel with the box.
        for (int c = boxes.FirstChildOf(box); c >= 0; c = boxes.NextSiblingOf(c))
        {
            if ((boxes.HazardOf(c) & BoxTree.HazardLoose) != 0)
            {
                return false;
            }
        }

        int f = output.FirstFragmentOfBox(box);
        if (f < 0 || output.NextOfBoxOf(f) >= 0 || output.ParentOf(f) < 0 || output.TraitsOf(f) != 0)
        {
            return false;
        }

        ref readonly ComputedValues o = ref boxes.Styled.Styles[before];
        ref readonly ComputedValues v = ref b.Values;
        if (v.Frame != FlowFrame.HorizontalTb || v.OwnFrame != FlowFrame.HorizontalTb || v.HasOffsetPath || v.AnchorData is not null
            || o.HasTransform != v.HasTransform || v.Position == PositionKind.Sticky)
        {
            return false;
        }

        // The boxes above, up to the one whose border box the area is held against.
        double ax = 0, ay = 0;
        int above = output.ParentOf(f);
        while (above >= 0 && (FragmentKind)output.KindOf(above) == FragmentKind.Line)
        {
            Rect line = output.BorderBoxOf(above);
            ax += line.X;
            ay += line.Y;
            above = output.ParentOf(above);
        }

        if (above < 0 || (FragmentKind)output.KindOf(above) != FragmentKind.Box)
        {
            return false;
        }

        ref readonly ComputedValues pv = ref boxes.Make(output.BoxOf(above)).Values;
        if (pv.IsScrollContainer && output.BoxOf(above) != _vpSource && output.ParentOf(above) >= 0
            || pv.Perspective > 0 || pv.OwnFrame != FlowFrame.HorizontalTb)
        {
            return false;
        }

        double dx = 0, dy = 0;
        if (!o.Left.Equals(v.Left) || !o.Right.Equals(v.Right) || !o.Top.Equals(v.Top) || !o.Bottom.Equals(v.Bottom))
        {
            if (v.Position != o.Position || v.Position == PositionKind.Static)
            {
                // Insets of a box that is not positioned place nothing; anything else is not judged.
                return false;
            }

            bool outOfFlow = v.Position != PositionKind.Relative;
            bool rtl = pv.Direction == DirectionKind.Rtl;
            // An absolute box whose width follows the room it has, or that stretches between two insets, changes size with them.
            if (outOfFlow && (!IsGivenSize(v.Width)
                || !IsGivenSize(v.Height) && !v.Top.IsAuto && !v.Bottom.IsAuto
                || (!v.Left.IsAuto && !v.Right.IsAuto && (rtl || v.MarginLeft.IsAuto || v.MarginRight.IsAuto))
                || (!v.Top.IsAuto && !v.Bottom.IsAuto && (v.MarginTop.IsAuto || v.MarginBottom.IsAuto))))
            {
                return false;
            }

            if (!Shift(o.Left, o.Right, v.Left, v.Right, endWins: rtl && !outOfFlow, out dx)
                || !Shift(o.Top, o.Bottom, v.Top, v.Bottom, endWins: false, out dy))
            {
                return false;
            }
        }

        // Fixed boxes add nothing to what can be scrolled to.
        if (v.Position != PositionKind.Fixed)
        {
            Rect old = output.BorderBoxOf(f), room = output.BorderBoxOf(above);
            if (!Within(output, f, in o, old.X + ax, old.Y + ay, room)
                || !Within(output, f, in v, old.X + ax + dx, old.Y + ay + dy, room))
            {
                return false;
            }
        }

        move = (f, dx, dy);
        return true;
    }

    private static bool IsGivenSize(in Length l) => l.IsPx || l.Kind == LengthKind.Percent;

    // How far a box moves along one axis when its two insets change: only between lengths in px, with the same one of the two deciding.
    private static bool Shift(in Length oldStart, in Length oldEnd, in Length start, in Length end, bool endWins, out double d)
    {
        d = 0;
        if (oldStart.IsAuto != start.IsAuto || oldEnd.IsAuto != end.IsAuto
            || !(start.IsAuto || start.IsPx && oldStart.IsPx) || !(end.IsAuto || end.IsPx && oldEnd.IsPx))
        {
            return oldStart.Equals(start) && oldEnd.Equals(end);
        }

        if (!start.IsAuto && !(endWins && !end.IsAuto))
        {
            d = start.Value - oldStart.Value;
        }
        else if (!end.IsAuto)
        {
            d = oldEnd.Value - end.Value;
        }

        return true;
    }

    // Whether the fragment's border box and what reaches out of it, placed at (x, y) and transformed as the style says, lie inside the room.
    private static bool Within(FragmentTree t, int f, in ComputedValues v, double x, double y, Rect room)
    {
        Rect bb = t.BorderBoxOf(f), ov = t.OverflowOf(f);
        double x0 = x + Math.Min(0, ov.X), y0 = y + Math.Min(0, ov.Y);
        double x1 = x + Math.Max(bb.Width, ov.Right), y1 = y + Math.Max(bb.Height, ov.Bottom);
        if (v.HasTransform)
        {
            Insets border = t.BorderOf(f), padding = t.PaddingOf(f);
            var outer = new RectF((float)x, (float)y, (float)bb.Width, (float)bb.Height);
            var content = new RectF((float)(x + border.Left + padding.Left), (float)(y + border.Top + padding.Top),
                (float)Math.Max(0, bb.Width - border.Horizontal - padding.Horizontal), (float)Math.Max(0, bb.Height - border.Vertical - padding.Vertical));
            if (!TransformGeometry.Compute(in v, in outer, in content, out Matrix4x4 m) || m.M14 != 0 || m.M24 != 0)
            {
                return false;
            }

            double l = double.MaxValue, top = double.MaxValue, r = double.MinValue, bottom = double.MinValue;
            for (int corner = 0; corner < 4; corner++)
            {
                Vector2 p = Vector2.Transform(new Vector2((float)((corner & 1) == 0 ? x0 : x1), (float)((corner & 2) == 0 ? y0 : y1)), m);
                l = Math.Min(l, p.X);
                r = Math.Max(r, p.X);
                top = Math.Min(top, p.Y);
                bottom = Math.Max(bottom, p.Y);
            }

            (x0, y0, x1, y1) = (l, top, r, bottom);
        }

        return x0 >= 0 && y0 >= 0 && x1 <= room.Width && y1 <= room.Height;
    }
}

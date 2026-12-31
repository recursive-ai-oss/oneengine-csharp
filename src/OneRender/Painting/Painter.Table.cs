using OneRender.Layout;
using OneRender.Style;
using OneRender.Tree;

namespace OneRender.Painting;

public sealed partial class Painter
{
    // CSS2 §17.6.2: a cell or table in the collapsing border model draws the borders that won the conflict on its sides, in the widths
    // layout gave it (half of each shared border). Returns false when the box has no such borders.
    private bool PaintTableBorders(int f, RectF rect, bool deferred = false)
    {
        if (!_tree.TryGetTableBorders(f, out TableBorderPaint p))
        {
            return false;
        }

        if (!deferred && BorderTableOf(f) is int table && _bordersLater[table] && _ownerFor[f] == _ownerFor[table])
        {
            // Drawn with the table's other collapsed borders, after the blocks inside it.
            return true;
        }

        if (p.PieceCount > 0 && Math.Abs((float)_tree.BorderBoxOf(f).Width - p.PiecesWidth) < 0.01f && Math.Abs((float)_tree.BorderBoxOf(f).Height - p.PiecesHeight) < 0.01f)
        {
            PaintBorderPieces(f, in p);
            return true;
        }

        Insets b = _tree.BorderOf(f);
        PaintColor cur = PaintColor.Black;
        BorderSide top = TableSide(b.Top, p.StyleTop, p.ColorTop, cur);
        BorderSide right = TableSide(b.Right, p.StyleRight, p.ColorRight, cur);
        BorderSide bottom = TableSide(b.Bottom, p.StyleBottom, p.ColorBottom, cur);
        BorderSide left = TableSide(b.Left, p.StyleLeft, p.ColorLeft, cur);
        if (p.Segmented != 0)
        {
            // The outer cells draw these sides (see TableBorderPaint.Segmented); the table keeps their width but paints nothing there.
            if ((p.Segmented & 1) != 0) { top = new BorderSide(top.Width, BorderStyle.None, top.Color); }
            if ((p.Segmented & 2) != 0) { right = new BorderSide(right.Width, BorderStyle.None, right.Color); }
            if ((p.Segmented & 4) != 0) { bottom = new BorderSide(bottom.Width, BorderStyle.None, bottom.Color); }
            if ((p.Segmented & 8) != 0) { left = new BorderSide(left.Width, BorderStyle.None, left.Color); }
        }

        if (top.Width > 0 || right.Width > 0 || bottom.Width > 0 || left.Width > 0)
        {
            if (JoinsDiffer(in top, in right, in bottom, in left))
            {
                // Where borders of different colors or styles meet, the edges that separate the rows run through the joint and the ones
                // between them stop at it, with no diagonal seam (CSS2 §17.6.2.1 leaves the joint to the user agent).
                bool across = BorderTableOf(f) is int tb && _boxes.Make(_tree.BoxOf(tb)).Values.WritingMode != WritingModeKind.HorizontalTb;
                var none = new BorderSide(0, BorderStyle.None, PaintColor.Black);
                if (across)
                {
                    float l = left.Style == BorderStyle.None ? 0 : left.Width, r = right.Style == BorderStyle.None ? 0 : right.Width;
                    _list.DrawBorder(Id(f, 1), rect, default, none, right, none, left);
                    _list.DrawBorder(Id2(f, 48, 0), new RectF(rect.X + l, rect.Y, Math.Max(0, rect.Width - l - r), rect.Height), default, top, none, bottom, none);
                }
                else
                {
                    float tw = top.Style == BorderStyle.None ? 0 : top.Width, bw = bottom.Style == BorderStyle.None ? 0 : bottom.Width;
                    _list.DrawBorder(Id(f, 1), rect, default, top, none, bottom, none);
                    _list.DrawBorder(Id2(f, 48, 0), new RectF(rect.X, rect.Y + tw, rect.Width, Math.Max(0, rect.Height - tw - bw)), default, none, right, none, left);
                }
            }
            else
            {
                _list.DrawBorder(Id(f, 1), rect, default, top, right, bottom, left);
            }

            PaintEmptyRowReach(f, rect, in top, in bottom);
        }

        if (p.OuterTop > 0 || p.OuterRight > 0 || p.OuterBottom > 0 || p.OuterLeft > 0)
        {
            // This cell lies on a side of the table where the outer border changes along the side: it draws its own outer half (CSS2 §17.6.2).
            var none = new BorderSide(0, BorderStyle.None, PaintColor.Black);
            // The outer half of a border ends where the neighbouring cell's border half begins: its end reaches over that half too, so the corner
            // where a border between two cells meets the table's edge is filled even when the neighbour draws nothing along the edge.
            float el = (float)b.Left, er = (float)b.Right, et = (float)b.Top, eb = (float)b.Bottom;
            // Where the edge that separates the rows (top and bottom, or left and right in a vertical table) is another color than the outer
            // half across it, that edge runs through the joint and the outer half stops short of it (see JoinsDiffer).
            int? owner = BorderTableOf(f);
            bool across = owner is int tb0 && _boxes.Make(_tree.BoxOf(tb0)).Values.WritingMode != WritingModeKind.HorizontalTb;
            BorderSide st = TableSide(p.OuterTop, p.StyleTop, p.ColorTop, cur), sb = TableSide(p.OuterBottom, p.StyleBottom, p.ColorBottom, cur);
            BorderSide sl = TableSide(p.OuterLeft, p.StyleLeft, p.ColorLeft, cur), sr = TableSide(p.OuterRight, p.StyleRight, p.ColorRight, cur);
            (float t0, float t1) = across ? JoinStops(in left, in right, in st, rect.X, rect.Right, el, er) : (rect.X - el, rect.Right + er);
            (float b0, float b1) = across ? JoinStops(in left, in right, in sb, rect.X, rect.Right, el, er) : (rect.X - el, rect.Right + er);
            (float l0, float l1) = across ? (rect.Y - et, rect.Bottom + eb) : JoinStops(in top, in bottom, in sl, rect.Y, rect.Bottom, et, eb);
            (float r0, float r1) = across ? (rect.Y - et, rect.Bottom + eb) : JoinStops(in top, in bottom, in sr, rect.Y, rect.Bottom, et, eb);
            if (owner is int owning)
            {
                // A half reaches past the cell by the cell's own share of the crossing border, which for an odd width is the larger one: at the
                // table's edge it ends where the table's border box does.
                RectF grid = GridRect(owning);
                (t0, t1) = (Math.Max(t0, grid.X), Math.Min(t1, grid.Right));
                (b0, b1) = (Math.Max(b0, grid.X), Math.Min(b1, grid.Right));
                (l0, l1) = (Math.Max(l0, grid.Y), Math.Min(l1, grid.Bottom));
                (r0, r1) = (Math.Max(r0, grid.Y), Math.Min(r1, grid.Bottom));
            }

            if (p.OuterTop > 0) { PaintOuterHalf(f, 0, new RectF(t0, rect.Y - p.OuterTop, Math.Max(0, t1 - t0), p.OuterTop), st, none, none, none); }
            if (p.OuterBottom > 0) { PaintOuterHalf(f, 1, new RectF(b0, rect.Bottom, Math.Max(0, b1 - b0), p.OuterBottom), none, none, sb, none); }
            if (p.OuterLeft > 0) { PaintOuterHalf(f, 2, new RectF(rect.X - p.OuterLeft, l0, p.OuterLeft, Math.Max(0, l1 - l0)), none, none, none, sl); }
            if (p.OuterRight > 0) { PaintOuterHalf(f, 3, new RectF(rect.Right, r0, p.OuterRight, Math.Max(0, r1 - r0)), none, sr, none, none); }
        }

        return true;
    }

    // A cell whose borders layout recorded as rectangles: the halves along its sides and the quarters of its joints (see the table layout).
    private void PaintBorderPieces(int f, in TableBorderPaint p)
    {
        var none = new BorderSide(0, BorderStyle.None, PaintColor.Black);
        ReadOnlySpan<TableBorderPiece> pieces = _tree.TableBorderPieces(in p);
        for (int i = 0; i < pieces.Length; i++)
        {
            ref readonly TableBorderPiece q = ref pieces[i];
            RectF area = SnapRect(_absX[f] + q.X, _absY[f] + q.Y, q.Width, q.Height);
            bool across = q.Side is 0 or 2;
            var side = new BorderSide(across ? area.Height : area.Width, MapStyle(q.Style), ToColor(q.Color, PaintColor.Black));
            _list.DrawBorder(Id2(f, 49, i), area, default, q.Side == 0 ? side : none, q.Side == 1 ? side : none, q.Side == 2 ? side : none, q.Side == 3 ? side : none);
        }
    }

    // The span along a cell's side that its outer half of the table border covers. It reaches over the neighbouring halves at both ends
    // (reach0, reach1) unless the edge there is another color, which then runs through the joint: the span starts after the whole edge,
    // that is the cell's own half of the edge (the other half lies on the far side of the grid line, in the neighbour).
    private static (float, float) JoinStops(in BorderSide lo, in BorderSide hi, in BorderSide outer, float from, float to, float reach0, float reach1)
    {
        float start = from - reach0, end = to + reach1;
        if (lo.Width > 0 && lo.Style != BorderStyle.None && (lo.Style != outer.Style || lo.Color != outer.Color))
        {
            start = from + (lo.Width);
        }

        if (hi.Width > 0 && hi.Style != BorderStyle.None && (hi.Style != outer.Style || hi.Color != outer.Color))
        {
            end = to - (hi.Width);
        }

        return (start, Math.Min(Math.Max(start, end), to + reach1));
    }

    // Whether the sides that show differ in color or style, so a single mitered border would draw a diagonal between them.
    private static bool JoinsDiffer(in BorderSide a, in BorderSide b, in BorderSide c, in BorderSide d)
    {
        bool have = false;
        BorderSide first = default;
        for (int i = 0; i < 4; i++)
        {
            BorderSide s = i switch { 0 => a, 1 => b, 2 => c, _ => d };
            if (s.Width <= 0 || s.Style == BorderStyle.None)
            {
                continue;
            }

            if (!have)
            {
                first = s;
                have = true;
            }
            else if (s.Style != first.Style || s.Color != first.Color)
            {
                return true;
            }
        }

        return false;
    }

    // The border box of a table's grid, its captions aside.
    private RectF GridRect(int table)
    {
        ref readonly ComputedValues v = ref _boxes.Make(_tree.BoxOf(table)).Values;
        BoxGeometry g = GeometryOf(table, in v);
        return WithoutCaptions(table, in g).Border;
    }

    private void PaintOuterHalf(int cell, int k, RectF area, BorderSide top, BorderSide right, BorderSide bottom, BorderSide left)
    {
        if (top.Width > 0 || right.Width > 0 || bottom.Width > 0 || left.Width > 0)
        {
            _list.DrawBorder(Id2(cell, 47, k), area, default, top, right, bottom, left);
        }
    }

    // CSS2 §17.6.2: a collapsed border is centred on its grid line, so across a row with no cells it still reaches its full width. A cell only
    // draws its own half inside its box, so where empty rows lie between it and the next row with cells the part of the border that falls in
    // them is drawn here, as far as the border reaches (half its width) and no farther than the next row.
    private void PaintEmptyRowReach(int cell, RectF rect, in BorderSide top, in BorderSide bottom)
    {
        int row = _tree.ParentOf(cell);
        if (row < 0 || (FragmentKind)_tree.KindOf(row) != FragmentKind.Box || _boxes.Make(_tree.BoxOf(row)).Context != FormattingContext.TableRow)
        {
            return;
        }

        int parent = _tree.ParentOf(row);
        if (parent < 0)
        {
            return;
        }

        double cellTop = _absY[cell], cellBottom = _absY[cell] + _tree.BorderBoxOf(cell).Height;
        double prevEdge = double.NaN, nextEdge = double.NaN;
        // Only the nearest row with cells on each side counts. Walking outwards from this row keeps a long table linear.
        for (int s = _tree.PreviousSiblingOf(row); s >= 0; s = _tree.PreviousSiblingOf(s))
        {
            if (IsRowWithCells(s))
            {
                prevEdge = _absY[s] + _tree.BorderBoxOf(s).Height;
                break;
            }
        }

        for (int s = _tree.NextSiblingOf(row); s >= 0; s = _tree.NextSiblingOf(s))
        {
            if (IsRowWithCells(s))
            {
                nextEdge = _absY[s];
                break;
            }
        }

        if (bottom.Width > 0 && bottom.Style == BorderStyle.Solid && !double.IsNaN(nextEdge) && nextEdge > cellBottom + 0.001)
        {
            double reach = Math.Min(bottom.Width, nextEdge - cellBottom);
            _list.FillRect(Id2(cell, 46, 0), new RectF(rect.X, rect.Bottom, rect.Width, (float)reach), bottom.Color);
        }

        if (top.Width > 0 && top.Style == BorderStyle.Solid && !double.IsNaN(prevEdge) && cellTop > prevEdge + 0.001)
        {
            double reach = Math.Min(top.Width, cellTop - prevEdge);
            _list.FillRect(Id2(cell, 46, 1), new RectF(rect.X, rect.Y - (float)reach, rect.Width, (float)reach), top.Color);
        }
    }

    private bool IsRowWithCells(int f) =>
        (FragmentKind)_tree.KindOf(f) == FragmentKind.Box && _boxes.Make(_tree.BoxOf(f)).Context == FormattingContext.TableRow && _tree.FirstChildOf(f) >= 0;

    // The nearest table fragment above a cell, row group, row or the table itself; -1 when none within the table structure.
    private int? BorderTableOf(int f)
    {
        for (int a = f, depth = 0; a >= 0 && depth < 4; a = _tree.ParentOf(a), depth++)
        {
            if ((FragmentKind)_tree.KindOf(a) == FragmentKind.Box && _tree.BoxOf(a) is int b && b >= 0 && _boxes.Make(b).Context == FormattingContext.Table)
            {
                return a;
            }
        }

        return null;
    }

    // The table's own collapsed border and its cells', in tree order, as the one entry CSS Position 4 puts in front of the table's blocks.
    private void PaintCollapsedBorders(int table)
    {
        int f = table;
        int visited = 0;
        while (f >= 0)
        {
            if ((++visited & 511) == 0)
            {
                _token.ThrowIfCancellationRequested();
            }

            if ((FragmentKind)_tree.KindOf(f) == FragmentKind.Box && _hid[f] == 0 && (f == table || (!IsNestedTable(f) && _ownerFor[f] == _ownerFor[table])) && _tree.TryGetTableBorders(f, out _))
            {
                int box = _tree.BoxOf(f);
                if (box >= 0)
                {
                    ref readonly ComputedValues v = ref _boxes.Make(box).Values;
                    if (v.Visibility == VisibilityKind.Visible)
                    {
                        BoxGeometry g = GeometryOf(f, in v);
                        if (f == table)
                        {
                            // The table's own border surrounds its grid, not the captions around it (CSS Tables 3 §2).
                            g = WithoutCaptions(f, in g);
                        }

                        PaintTableBorders(f, g.Border, deferred: true);
                    }
                }
            }

            // Pre-order walk of the table's subtree, not entering a nested table.
            int c = f == table || !IsNestedTable(f) ? _tree.FirstChildOf(f) : -1;
            if (c >= 0)
            {
                f = c;
                continue;
            }

            while (f >= 0 && f != table)
            {
                int next = _tree.NextSiblingOf(f);
                if (next >= 0)
                {
                    f = next;
                    break;
                }

                f = _tree.ParentOf(f);
            }

            if (f == table)
            {
                return;
            }
        }
    }

    private bool IsNestedTable(int f) => (FragmentKind)_tree.KindOf(f) == FragmentKind.Box && _tree.BoxOf(f) is int b && b >= 0 && _boxes.Make(b).Context == FormattingContext.Table;

    private BorderSide TableSide(double width, BorderStyleKind style, ColorValue color, PaintColor current) =>
        new(SnapWidth(SideWidth(width, style)), MapStyle(style), ToColor(color, current));
}

using OneRender.Style;

namespace OneRender.Layout;

// What a cell paints of a collapsed-border table where its four sides do not say it (CSS2 §17.6.2). Every half of a border and every
// quarter of a joint is painted once, by the cell whose grid slot it lies in; a part that lies in an empty slot, or outside the table, is
// painted by the neighbouring cell. Where borders meet, the joint goes to the one that wins the conflict rules; between equals to the one
// that came from the earlier slot, and within one slot from its block-end, then inline-end, then block-start side (CSS2 §17.6.2.1 and
// CSS Tables 3 leave the joint to the user agent; this is what browsers draw).
public sealed partial class BlockLayoutEngine
{
    private TableBorderPiece[] _pieceScratch = new TableBorderPiece[32];
    private int _pieceScratchCount;

    private static void FillSlots(TableLevel L)
    {
        int R = L.RowCount, C = L.ColumnCount;
        if (L.Slots.Length < R * C)
        {
            L.Slots = new int[Math.Max(R * C, L.Slots.Length * 2)];
        }

        L.Slots.AsSpan(0, R * C).Fill(-1);
        for (int i = 0; i < L.CellCount; i++)
        {
            ref readonly TableCell cell = ref L.Cells[i];
            for (int r = cell.Row; cell.Frag >= 0 && r < cell.Row + cell.RowSpan; r++)
            {
                L.Slots.AsSpan((r * C) + cell.Col, cell.ColSpan).Fill(cell.Frag);

                // No border runs inside a spanning cell, whatever the rows and columns it crosses ask for (CSS2 §17.6.2). Where cells
                // overlap, the line is inside as soon as one of them spans it.
                L.Vertical.AsSpan((r * (C + 1)) + cell.Col + 1, cell.ColSpan - 1).Clear();
                if (r > cell.Row)
                {
                    L.Horizontal.AsSpan((r * C) + cell.Col, cell.ColSpan).Clear();
                }
            }
        }
    }

    private static int SlotAt(TableLevel L, int row, int col) =>
        row < 0 || col < 0 || row >= L.RowCount || col >= L.ColumnCount ? -1 : L.Slots[(row * L.ColumnCount) + col];

    // Grid line j (between columns j - 1 and j) and grid line i (between rows i - 1 and i), in table content coordinates.
    private static double LineX(TableLevel L, int j)
    {
        int c = Math.Min(j, L.ColumnCount - 1);
        ref readonly TableColumn col = ref L.Columns[c];
        return col.X + ((L.Rtl ? j < L.ColumnCount : j == L.ColumnCount) && !col.Collapsed ? col.Width : 0);
    }

    private static double LineY(TableLevel L, int i) => i < L.RowCount ? L.Rows[i].Y : L.Rows[i - 1].Y + L.Rows[i - 1].Height;

    private static bool Shows(in TableEdge e) => e.Prio != 0 && e.Width > 0 && (BorderStyleKind)e.Style is not (BorderStyleKind.None or BorderStyleKind.Hidden);

    // An odd width has no whole half on each side. On a whole-pixel grid line the halves layout gave the cells are where the centred border
    // snaps to; on a fractional line they are not, so the border is drawn centred.
    private static bool SplitsUnevenly(double width, double line) => HalfBefore(width) * 2 != width && line != Math.Floor(line);

    private bool SamePaint(in TableEdge a, in TableEdge b) => a.Style == b.Style && EdgeColor(in a).Equals(EdgeColor(in b));

    // The table's box paints an unsegmented side itself, in that side's one color.
    private bool TablePaints(TableLevel L, int side, in TableEdge e)
    {
        ref readonly TableEdge whole = ref (side == 0 ? ref L.Tt : ref side == 1 ? ref L.Tr : ref side == 2 ? ref L.Tb : ref L.Tl);
        return (L.Segmented & (1 << side)) == 0 && Shows(in whole) && SamePaint(in whole, in e);
    }

    // The winner at the joint of grid lines i and j, and the widths of the borders through it in each direction.
    private static TableEdge Joint(TableLevel L, int i, int j, out bool horizontal, out double width, out double height)
    {
        int C = L.ColumnCount;
        TableEdge best = default;
        horizontal = false;
        width = height = 0;
        int bestFrom = 0;
        for (int arm = 0; arm < 4; arm++)
        {
            if (arm switch { 0 => j == 0, 1 => i == 0, 2 => j == C, _ => i == L.RowCount })
            {
                continue;
            }

            bool across = arm is 0 or 2;
            ref readonly TableEdge e = ref (across ? ref L.Horizontal[(i * C) + j - (arm == 0 ? 1 : 0)] : ref L.Vertical[((i - (arm == 1 ? 1 : 0)) * (C + 1)) + j]);
            if (!Shows(in e))
            {
                continue;
            }

            if (across)
            {
                height = Math.Max(height, e.Width);
            }
            else
            {
                width = Math.Max(width, e.Width);
            }

            // The slot the arm's border came from and its side there, as one key: earlier slots first, then block-end, inline-end,
            // block-start, inline-start.
            int side = e.Side == 0 ? 1 : e.Side == 2 ? 3 : (e.Side == 1) != L.Rtl ? 2 : 0;
            int row = across ? i - (side == 3 ? 1 : 0) : i - (arm == 1 ? 1 : 0);
            int col = across ? j - (arm == 0 ? 1 : 0) : j - (side == 2 ? 1 : 0);
            int from = (((row * (C + 1)) + col) * 4) + (3 - side);
            bool wins = best.Prio == 0 || (e.Width != best.Width ? e.Width > best.Width
                : e.Style != best.Style ? StyleRank((BorderStyleKind)e.Style) > StyleRank((BorderStyleKind)best.Style)
                : e.Prio != best.Prio ? e.Prio > best.Prio : from < bestFrom);
            if (wins)
            {
                best = e;
                bestFrom = from;
                horizontal = across;
            }
        }

        return best;
    }

    private void AddPiece(double x0, double y0, double x1, double y1, in TableEdge e, int side)
    {
        if (x1 <= x0 || y1 <= y0)
        {
            return;
        }

        if (_pieceScratchCount == _pieceScratch.Length)
        {
            Array.Resize(ref _pieceScratch, _pieceScratchCount * 2);
        }

        _pieceScratch[_pieceScratchCount++] = new TableBorderPiece
        {
            X = (float)x0, Y = (float)y0, Width = (float)(x1 - x0), Height = (float)(y1 - y0),
            Color = EdgeColor(in e), Style = EdgeStyle(in e), Side = (byte)side,
        };
    }

    // Records the pieces of a cell whose box starts at cellX (table content coordinates) and is cellH high, when its four sides alone would
    // paint it wrong: a side that changes along a spanning cell, an empty slot beside it, or a joint that another border wins.
    private void SetCellBorderPieces(TableLevel L, in TableCell cell, double cellX, double cellH)
    {
        _pieceScratchCount = 0;
        bool plain = true;
        double cellY = L.Rows[cell.Row].Y;
        int r0 = cell.Row, r1 = r0 + cell.RowSpan, c0 = cell.Col, c1 = c0 + cell.ColSpan;

        // The halves of the top and bottom borders.
        for (int bottom = 0; bottom < 2; bottom++)
        {
            int i = bottom == 0 ? r0 : r1, side = bottom * 2;
            ref readonly TableEdge own = ref (bottom == 0 ? ref cell.Et : ref cell.Eb);
            double line = LineY(L, i) - cellY;
            for (int k = c0; k < c1; k++)
            {
                ref readonly TableEdge e = ref L.Horizontal[(i * L.ColumnCount) + k];
                bool shows = Shows(in e);
                plain &= shows == Shows(in own) && (!shows || e.Width == own.Width && SamePaint(in e, in own));
                if (!shows)
                {
                    continue;
                }

                plain &= !SplitsUnevenly(e.Width, LineY(L, i));
                bool outer = i == 0 || i == L.RowCount;
                int beyond = bottom == 0 ? i - 1 : i;
                bool other = SlotAt(L, beyond, k) < 0 && !(outer && TablePaints(L, side, in e));
                // The four sides also draw the outer half of a segmented table side, and reach across a row with no cells.
                plain &= !other || (outer ? (L.Segmented & (1 << side)) != 0 : L.Rows[beyond].CellCount == 0);
                int left = L.Rtl ? k + 1 : k, right = L.Rtl ? k : k + 1;
                Joint(L, i, left, out _, out double lw, out _);
                Joint(L, i, right, out _, out double rw, out _);
                double x0 = LineX(L, left) - cellX + (lw / 2), x1 = LineX(L, right) - cellX - (rw / 2);
                double half = e.Width / 2;
                bool above = bottom == 1 || other, below = bottom == 0 || other;
                AddPiece(x0, above ? line - half : line, x1, below ? line + half : line, in e, side);
            }
        }

        // The halves of the left and right borders.
        for (int rightSide = 0; rightSide < 2; rightSide++)
        {
            int j = (rightSide == 0) != L.Rtl ? c0 : c1, side = rightSide == 0 ? 3 : 1;
            ref readonly TableEdge own = ref (rightSide == 0 ? ref cell.El : ref cell.Er);
            double line = LineX(L, j) - cellX;

            // The columns physically left and right of the line.
            int leftCol = L.Rtl ? j : j - 1, rightCol = L.Rtl ? j - 1 : j;
            for (int r = r0; r < r1; r++)
            {
                ref readonly TableEdge e = ref L.Vertical[(r * (L.ColumnCount + 1)) + j];
                bool shows = Shows(in e);
                plain &= shows == Shows(in own) && (!shows || e.Width == own.Width && SamePaint(in e, in own));
                if (!shows)
                {
                    continue;
                }

                plain &= !SplitsUnevenly(e.Width, LineX(L, j));
                bool outer = j == 0 || j == L.ColumnCount;
                bool other = SlotAt(L, r, rightSide == 0 ? leftCol : rightCol) < 0 && !(outer && TablePaints(L, side, in e));
                plain &= !other || (outer && (L.Segmented & (1 << side)) != 0);
                Joint(L, r, j, out _, out _, out double th);
                Joint(L, r + 1, j, out _, out _, out double bh);
                double y0 = LineY(L, r) - cellY + (th / 2), y1 = LineY(L, r + 1) - cellY - (bh / 2);
                double half = e.Width / 2;
                bool leftHalf = rightSide == 1 || other, rightHalf = rightSide == 0 || other;
                AddPiece(leftHalf ? line - half : line, y0, rightHalf ? line + half : line, y1, in e, side);
            }
        }

        // The joints around the cell.
        for (int i = r0; i <= r1; i++)
        {
            for (int j = c0; j <= c1; j += i == r0 || i == r1 ? 1 : c1 - c0)
            {
                plain &= CellJoint(L, in cell, i, j, cellX, cellY);
            }
        }

        if (!plain)
        {
            _out.SetTableBorderPieces(cell.Frag, _pieceScratch.AsSpan(0, _pieceScratchCount));
        }
    }

    // Adds the quarters of one joint that the cell paints; false when the cell's own four sides would not paint them.
    private bool CellJoint(TableLevel L, in TableCell cell, int i, int j, double cellX, double cellY)
    {
        TableEdge win = Joint(L, i, j, out bool horizontal, out double width, out double height);
        if (win.Prio == 0 || width <= 0 || height <= 0)
        {
            return true;
        }

        // The cell's sides that run into this joint.
        bool top = i == cell.Row, bottom = i == cell.Row + cell.RowSpan;
        bool left = j == (L.Rtl ? cell.Col + cell.ColSpan : cell.Col), right = j == (L.Rtl ? cell.Col : cell.Col + cell.ColSpan);
        bool covered = false, same = true;
        if (top || bottom)
        {
            ref readonly TableEdge e = ref (top ? ref cell.Et : ref cell.Eb);
            same &= !Shows(in e) || SamePaint(in e, in win);
            covered |= Shows(in e) && e.Width >= height;
        }

        if (left || right)
        {
            ref readonly TableEdge e = ref (left ? ref cell.El : ref cell.Er);
            same &= !Shows(in e) || SamePaint(in e, in win);
            covered |= Shows(in e) && e.Width >= width;
        }

        double x = LineX(L, j) - cellX, y = LineY(L, i) - cellY;
        double x0 = x - (width / 2), x1 = x + (width / 2), y0 = y - (height / 2), y1 = y + (height / 2);
        int leftCol = L.Rtl ? j : j - 1, rightCol = L.Rtl ? j - 1 : j;
        for (int below = 0; below < 2; below++)
        {
            int row = i - 1 + below;
            bool mineLeft = PaintsQuarter(L, cell.Frag, row, leftCol, i - below, rightCol, i, j, in win);
            bool mineRight = PaintsQuarter(L, cell.Frag, row, rightCol, i - below, leftCol, i, j, in win);
            if (mineLeft || mineRight)
            {
                int side = horizontal ? (below == 0 ? 2 : 0) : mineLeft ? 1 : 3;
                AddPiece(mineLeft ? x0 : x, below == 0 ? y0 : y, mineRight ? x1 : x, below == 0 ? y : y1, in win, side);

                // A quarter outside the table lies beyond the cell's four sides. Only the outer half of a segmented table side reaches there.
                bool overUnder = row < 0 || row >= L.RowCount;
                bool startOut = (mineLeft && leftCol < 0) || (mineLeft && leftCol >= L.ColumnCount);
                bool endOut = (mineRight && rightCol < 0) || (mineRight && rightCol >= L.ColumnCount);
                if (overUnder || startOut || endOut)
                {
                    covered &= (overUnder && OuterHalfCovers(L, row < 0 ? 0 : 2, row < 0 ? cell.Et : cell.Eb, in win, height))
                        || (startOut && OuterHalfCovers(L, 3, cell.El, in win, width))
                        || (endOut && OuterHalfCovers(L, 1, cell.Er, in win, width));
                }
            }
        }

        return covered && same;
    }

    private bool OuterHalfCovers(TableLevel L, int side, TableEdge own, in TableEdge win, double width) =>
        (L.Segmented & (1 << side)) != 0 && Shows(in own) && own.Width >= width && SamePaint(in own, in win);

    // Whether the cell paints the quarter of a joint that lies in slot (row, col): the slot's cell does, else the nearest neighbour. A quarter
    // outside the table is left to the table's box where that paints it in the joint's color.
    private bool PaintsQuarter(TableLevel L, int frag, int row, int col, int otherRow, int otherCol, int i, int j, in TableEdge win)
    {
        bool aboveTable = row < 0, belowTable = row >= L.RowCount, outsideColumns = col < 0 || col >= L.ColumnCount;
        if ((aboveTable || belowTable || outsideColumns)
            && (!aboveTable || TablePaints(L, 0, in win))
            && (!belowTable || TablePaints(L, 2, in win))
            && (!outsideColumns || TablePaints(L, j == (L.Rtl ? L.ColumnCount : 0) ? 3 : 1, in win)))
        {
            return false;
        }

        int owner = SlotAt(L, row, col);
        owner = owner >= 0 ? owner : SlotAt(L, row, otherCol);
        owner = owner >= 0 ? owner : SlotAt(L, otherRow, col);
        owner = owner >= 0 ? owner : SlotAt(L, otherRow, otherCol);
        return owner == frag;
    }
}

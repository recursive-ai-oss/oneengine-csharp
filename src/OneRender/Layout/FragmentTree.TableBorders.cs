using OneRender.Style;

namespace OneRender.Layout;

/// <summary>The border styles and colors a box paints in the collapsing border model (CSS2 §17.6.2): the winners of the conflict resolution on each side.</summary>
internal struct TableBorderPaint
{
    public BorderStyleKind StyleTop, StyleRight, StyleBottom, StyleLeft;
    public ColorValue ColorTop, ColorRight, ColorBottom, ColorLeft;

    /// <summary>
    /// For a table: the sides whose outer border differs along the side (bit 0 top, 1 right, 2 bottom, 3 left). Its box draws nothing on them;
    /// the outer cells draw their own outer halves instead. Zero for other boxes.
    /// </summary>
    public byte Segmented;

    /// <summary>For a cell: how far its own border reaches outside its box on each side the table segmented, in px (CSS2 §17.6.2: half of the border centred on the grid line).</summary>
    public float OuterTop, OuterRight, OuterBottom, OuterLeft;

    /// <summary>
    /// For a cell whose borders are not the same all the way along its sides and into its corners: the rectangles it paints, as a range of
    /// the tree's pieces. No pieces (a count of 0) means the four sides above describe what it paints.
    /// </summary>
    public int PieceStart, PieceCount;

    /// <summary>The size of the cell's border box the pieces were computed for; a slice of the cell, of another size, draws its four sides instead.</summary>
    public float PiecesWidth, PiecesHeight;
}

/// <summary>
/// Part of a collapsed border (CSS2 §17.6.2) that one cell paints: a rectangle relative to the cell's border box, which may reach outside it,
/// in the color and style that won there. <see cref="Side"/> (0 top, 1 right, 2 bottom, 3 left) is the side of a box it is shaded as.
/// </summary>
internal struct TableBorderPiece
{
    public float X, Y, Width, Height;
    public ColorValue Color;
    public BorderStyleKind Style;
    public byte Side;
}

public sealed partial class FragmentTree
{
    private int[] _tbIndex = [];
    private TableBorderPaint[] _tb = new TableBorderPaint[4];
    private int _tbCount;
    private TableBorderPiece[] _tbPieces = [];
    private int _tbPieceCount;

    private void ClearTableBorders()
    {
        if (_tbCount > 0)
        {
            Array.Fill(_tbIndex, -1);
            _tbCount = 0;
            _tbPieceCount = 0;
        }
    }

    // A fragment index is reused after Truncate (a discarded trial layout) and is only meaningful for the fragment written last.
    // Winners recorded for the old occupant of the slot must not be painted for the new one: they would replace the new box's own
    // borders and radii (CSS2 §17.6.2 applies to table cells and the table only).
    private void DropTableBorders(int fragment)
    {
        if (_tbCount > 0 && fragment < _tbIndex.Length)
        {
            _tbIndex[fragment] = -1;
        }
    }

    private void CopyTableBorders(FragmentTree source, int s, int d)
    {
        if (source._tbCount > 0 && s < source._tbIndex.Length && source._tbIndex[s] >= 0)
        {
            TableBorderPaint paint = source._tb[source._tbIndex[s]];
            ReadOnlySpan<TableBorderPiece> pieces = source.TableBorderPieces(in paint);
            paint.PieceStart = paint.PieceCount = 0;
            SetTableBorders(d, in paint);
            SetTableBorderPieces(d, pieces);
        }
    }

    internal ReadOnlySpan<TableBorderPiece> TableBorderPieces(in TableBorderPaint paint) => _tbPieces.AsSpan(paint.PieceStart, paint.PieceCount);

    /// <summary>Gives a fragment that has collapsed borders recorded the rectangles it paints for them.</summary>
    internal void SetTableBorderPieces(int fragment, ReadOnlySpan<TableBorderPiece> pieces)
    {
        ref TableBorderPaint p = ref _tb[_tbIndex[fragment]];
        if (pieces.IsEmpty)
        {
            p.PieceStart = p.PieceCount = 0;
            return;
        }

        if (pieces.Length > p.PieceCount)
        {
            if (_tbPieceCount + pieces.Length > _tbPieces.Length)
            {
                Array.Resize(ref _tbPieces, Math.Max(_tbPieceCount + pieces.Length, Math.Max(64, _tbPieces.Length * 2)));
            }

            p.PieceStart = _tbPieceCount;
            _tbPieceCount += pieces.Length;
        }

        p.PieceCount = pieces.Length;
        pieces.CopyTo(_tbPieces.AsSpan(p.PieceStart));
    }

    /// <summary>Records the collapsed-border winners that fragment <paramref name="fragment"/> paints instead of its own style's borders.</summary>
    internal void SetTableBorders(int fragment, in TableBorderPaint paint)
    {
        if (fragment >= _tbIndex.Length)
        {
            int old = _tbIndex.Length;
            Array.Resize(ref _tbIndex, Math.Max(fragment + 1, Math.Max(64, old * 2)));
            Array.Fill(_tbIndex, -1, old, _tbIndex.Length - old);
        }

        int slot = _tbIndex[fragment];
        if (slot < 0)
        {
            if (_tbCount == _tb.Length)
            {
                Array.Resize(ref _tb, _tbCount * 2);
            }

            slot = _tbCount++;
            _tbIndex[fragment] = slot;
        }

        _tb[slot] = paint;
    }

    private bool SameTableBorders(FragmentTree other, int fragment) => SameTableBorders(other, fragment, fragment);

    private bool SameTableBorders(FragmentTree other, int theirs, int fragment)
    {
        bool has = TryGetTableBorders(fragment, out TableBorderPaint a);
        if (has != other.TryGetTableBorders(theirs, out TableBorderPaint b))
        {
            return false;
        }

        if (has && a.PieceCount != b.PieceCount)
        {
            return false;
        }

        if (has)
        {
            ReadOnlySpan<TableBorderPiece> pa = TableBorderPieces(in a), pb = other.TableBorderPieces(in b);
            for (int i = 0; i < pa.Length; i++)
            {
                if (pa[i].X != pb[i].X || pa[i].Y != pb[i].Y || pa[i].Width != pb[i].Width || pa[i].Height != pb[i].Height
                    || pa[i].Style != pb[i].Style || pa[i].Side != pb[i].Side || !pa[i].Color.Equals(pb[i].Color))
                {
                    return false;
                }
            }
        }

        return !has || (a.StyleTop == b.StyleTop && a.StyleRight == b.StyleRight && a.StyleBottom == b.StyleBottom && a.StyleLeft == b.StyleLeft
            && a.ColorTop.Equals(b.ColorTop) && a.ColorRight.Equals(b.ColorRight) && a.ColorBottom.Equals(b.ColorBottom) && a.ColorLeft.Equals(b.ColorLeft)
            && a.Segmented == b.Segmented && a.OuterTop == b.OuterTop && a.OuterRight == b.OuterRight && a.OuterBottom == b.OuterBottom && a.OuterLeft == b.OuterLeft
            && a.PiecesWidth == b.PiecesWidth && a.PiecesHeight == b.PiecesHeight);
    }

    // Whether every collapsed border of either tree is the same border on the fragment it is paired with: a painted list can then be carried over.
    // Fragment by fragment, as a tree laid out in part keeps the borders of the fragments it gave up.
    private bool SameMappedTableBorders(FragmentTree old, int[] map, int n)
    {
        if (_tbCount == 0 && old._tbCount == 0)
        {
            return true;
        }

        for (int i = 0; i < n; i++)
        {
            if (map[i] >= 0 ? !SameTableBorders(old, map[i], i) : TryGetTableBorders(i, out _))
            {
                return false;
            }
        }

        for (int o = 0; o < old._count; o++)
        {
            if (_pairSeen[o] != _pairSeenStamp && !old.IsDead(o) && old.TryGetTableBorders(o, out _))
            {
                return false;
            }
        }

        return true;
    }

    internal bool TryGetTableBorders(int fragment, out TableBorderPaint paint)
    {
        if (_tbCount > 0 && fragment < _tbIndex.Length && _tbIndex[fragment] >= 0)
        {
            paint = _tb[_tbIndex[fragment]];
            return true;
        }

        paint = default;
        return false;
    }
}

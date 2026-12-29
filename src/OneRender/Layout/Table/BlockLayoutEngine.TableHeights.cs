using OneRender.Style;

namespace OneRender.Layout;

public sealed partial class BlockLayoutEngine
{
    // Row heights beyond what the content asks for (CSS Tables 3 §3.10). The specification leaves the shares open in places; those
    // follow what browsers do and what the css-tables tests record.

    private double RowPercent(int box)
    {
        Length h = _boxes.Make(box).Values.Height;
        return h.Kind == LengthKind.Percent ? h.Value : double.NaN;
    }

    // Cells that span rows raise the rows they cover when they are taller than them (CSS2 §17.5.3). A cell inside another's rows
    // goes first, then the one that ends first, and of two over the same rows the taller.
    private static void SpreadRowSpans(TableLevel L)
    {
        // Looked up for every row of every spanning cell, so worked out once.
        for (int r = 0; r < L.RowCount; r++)
        {
            ref TableRow row = ref L.Rows[r];
            row.OnlySpans = row.CellCount > 0;
            for (int k = 0; row.OnlySpans && k < row.CellCount; k++)
            {
                row.OnlySpans = L.Cells[row.FirstCell + k].RowSpan > 1;
            }
        }

        int count = 0;
        for (int i = 0; i < L.CellCount; i++)
        {
            ref TableCell cell = ref L.Cells[i];
            if (cell.Skip || cell.Frag < 0 || cell.RowSpan == 1)
            {
                continue;
            }

            if (count == L.Spans.Length)
            {
                Array.Resize(ref L.Spans, count * 2);
            }

            L.Spans[count++] = (cell.Row + cell.RowSpan, -cell.Row, -cell.Height, i);
        }

        Array.Sort(L.Spans, 0, count);
        for (int s = 0; s < count; s++)
        {
            ref TableCell cell = ref L.Cells[L.Spans[s].Cell];
            int end = cell.Row + cell.RowSpan;
            int n = 0, lastRow = -1, lastOrigin = -1;
            double sum = 0, open = 0;
            for (int r = cell.Row; r < end; r++)
            {
                ref TableRow row = ref L.Rows[r];
                if (row.Collapsed)
                {
                    continue;
                }

                n++;
                sum += row.Height;
                open += row.SpecifiedHeight ? 0 : row.Height;
                lastRow = r;
                if (row.CellCount > 0 && r > cell.Row)
                {
                    lastOrigin = r;
                }
            }

            double need = cell.Height - (sum + (L.SpacingV * Math.Max(0, n - 1)));
            if (n == 0 || need <= 0)
            {
                continue;
            }

            // An empty row past the first where only cells that span rows begin has content nothing has sized yet: such rows share
            // the shortfall evenly before any other.
            int unsized = 0;
            for (int r = cell.Row + 1; sum > 0 && r < end; r++)
            {
                unsized += IsUnsizedRow(L, r) ? 1 : 0;
            }

            if (unsized > 0)
            {
                double share = need / unsized;
                for (int r = cell.Row + 1; r < end; r++)
                {
                    if (IsUnsizedRow(L, r))
                    {
                        L.Rows[r].Height += share;
                    }
                }

                continue;
            }

            if (sum <= 0)
            {
                // Every spanned row is empty: the last one past the first that has a cell of its own takes it all, else the last.
                L.Rows[lastOrigin >= 0 ? lastOrigin : lastRow].Height += need;
                continue;
            }

            // Rows with no height of their own grow before the others, each in proportion to what it has, so an empty row stays empty.
            for (int r = cell.Row; r < end; r++)
            {
                ref TableRow row = ref L.Rows[r];
                if (!row.Collapsed && (open <= 0 || !row.SpecifiedHeight))
                {
                    row.Height += need * row.Height / (open > 0 ? open : sum);
                }
            }
        }
    }

    private static bool IsUnsizedRow(TableLevel L, int r)
    {
        ref TableRow row = ref L.Rows[r];
        return row.OnlySpans && !row.Collapsed && row.Height <= 0 && !row.SpecifiedHeight;
    }

    // A row group's height is a minimum for its rows together (CSS Tables 3 §3.10); a percentage row inside it resolves against it.
    private void SizeRowGroups(TableLevel L)
    {
        for (int r = 0; r < L.RowCount; r++)
        {
            L.Rows[r].PercentResolved = false;
        }

        for (int g = 0; g < L.GroupCount; g++)
        {
            ref TableGroup grp = ref L.Groups[g];
            if (double.IsNaN(grp.Spec) || grp.RowCount == 0)
            {
                continue;
            }

            int from = grp.FirstRow, to = from + grp.RowCount;
            double between = L.SpacingV * (grp.RowCount - 1);
            double extra = grp.Spec - between - RowsHeight(L, from, to);
            if (extra > 0)
            {
                extra -= GrowPercentRows(L, from, to, extra, grp.Spec - between);
                ShareRowHeight(L, from, to, extra, false);
            }

            // Percentages resolved against the group do not count against the table's own height.
            for (int r = from; r < to; r++)
            {
                L.Rows[r].PercentResolved = false;
            }
        }
    }

    // A table's height (or min-height) is a minimum for the grid: percentage groups and rows are filled first, the rest goes to
    // the rows that have no height of their own.
    private void GrowRowsToHeight(TableLevel L, double extra, double basis)
    {
        if (!double.IsNaN(basis))
        {
            double want = 0, percent = 0;
            for (int g = 0; g < L.GroupCount; g++)
            {
                want += GroupShortfall(L, g, basis, ref percent);
            }

            if (want > 0)
            {
                double scale = Math.Min(1, extra / want);
                percent = 0;
                for (int g = 0; g < L.GroupCount; g++)
                {
                    double add = GroupShortfall(L, g, basis, ref percent) * scale;
                    if (add > 0)
                    {
                        ShareRowHeight(L, L.Groups[g].FirstRow, L.Groups[g].FirstRow + L.Groups[g].RowCount, add, false);
                        extra -= add;
                    }

                    if (!double.IsNaN(L.Groups[g].Percent))
                    {
                        for (int r = L.Groups[g].FirstRow; r < L.Groups[g].FirstRow + L.Groups[g].RowCount; r++)
                        {
                            L.Rows[r].PercentResolved = true;
                        }
                    }
                }
            }

            extra -= GrowPercentRows(L, 0, L.RowCount, extra, basis);
        }

        ShareRowHeight(L, 0, L.RowCount, extra, true);
    }

    private static double GroupShortfall(TableLevel L, int g, double basis, ref double percent)
    {
        ref TableGroup grp = ref L.Groups[g];
        if (double.IsNaN(grp.Percent) || grp.RowCount == 0)
        {
            return 0;
        }

        // Percentages past 100% in total are cut off in order.
        double p = Math.Max(0, Math.Min(grp.Percent, 100 - percent));
        percent += p;
        double have = RowsHeight(L, grp.FirstRow, grp.FirstRow + grp.RowCount) + (L.SpacingV * (grp.RowCount - 1));
        return Math.Max(0, (p * basis / 100) - have);
    }

    private static double RowsHeight(TableLevel L, int from, int to)
    {
        double sum = 0;
        for (int r = from; r < to; r++)
        {
            sum += L.Rows[r].Collapsed ? 0 : L.Rows[r].Height;
        }

        return sum;
    }

    // Takes percentage rows toward their share of the basis, all by the same fraction when the extra does not reach; returns what was used.
    private static double GrowPercentRows(TableLevel L, int from, int to, double extra, double basis)
    {
        double want = 0, percent = 0;
        for (int r = from; r < to; r++)
        {
            ref TableRow row = ref L.Rows[r];
            if (row.Collapsed || double.IsNaN(row.Percent))
            {
                continue;
            }

            double p = Math.Max(0, Math.Min(row.Percent, 100 - percent));
            percent += p;
            row.PercentResolved = true;
            want += Math.Max(0, (p * basis / 100) - row.Height);
        }

        if (want <= 0 || extra <= 0)
        {
            return 0;
        }

        double scale = Math.Min(1, extra / want);
        percent = 0;
        for (int r = from; r < to; r++)
        {
            ref TableRow row = ref L.Rows[r];
            if (row.Collapsed || double.IsNaN(row.Percent))
            {
                continue;
            }

            double p = Math.Max(0, Math.Min(row.Percent, 100 - percent));
            percent += p;
            row.Height += Math.Max(0, (p * basis / 100) - row.Height) * scale;
        }

        return want * scale;
    }

    // Which rows take extra height first: body rows with no height, then those with a length (their own or their group's), then
    // resolved percentages; header and footer rows only when there is no body row.
    private int RowGrowthRank(TableLevel L, int r, bool anyBody)
    {
        ref TableRow row = ref L.Rows[r];
        if (anyBody && IsHeaderFooterRow(L, r))
        {
            return 3;
        }

        if (row.PercentResolved)
        {
            return 2;
        }

        return row.SpecifiedHeight || (row.Group >= 0 && !double.IsNaN(L.Groups[row.Group].Spec)) ? 1 : 0;
    }

    // The extra goes to the best-ranked rows in proportion to their heights, evenly when they are all empty.
    private void ShareRowHeight(TableLevel L, int from, int to, double extra, bool wholeTable)
    {
        if (extra <= 0)
        {
            return;
        }

        bool anyBody = false;
        for (int r = from; wholeTable && !anyBody && r < to; r++)
        {
            anyBody = !L.Rows[r].Collapsed && !IsHeaderFooterRow(L, r);
        }

        int best = int.MaxValue, count = 0;
        double heights = 0;
        for (int r = from; r < to; r++)
        {
            if (L.Rows[r].Collapsed)
            {
                continue;
            }

            // Inside one group only the rows' own heights set them apart.
            int rank = wholeTable ? RowGrowthRank(L, r, anyBody) : L.Rows[r].SpecifiedHeight || L.Rows[r].PercentResolved ? 1 : 0;
            if (rank < best)
            {
                best = rank;
                count = 0;
                heights = 0;
            }

            if (rank == best)
            {
                count++;
                heights += L.Rows[r].Height;
            }
        }

        for (int r = from; r < to; r++)
        {
            if (L.Rows[r].Collapsed)
            {
                continue;
            }

            int rank = wholeTable ? RowGrowthRank(L, r, anyBody) : L.Rows[r].SpecifiedHeight || L.Rows[r].PercentResolved ? 1 : 0;
            if (rank == best)
            {
                L.Rows[r].Height += heights > 0 ? extra * L.Rows[r].Height / heights : extra / count;
            }
        }
    }

    // The group that takes the height of a table without rows.
    private int BodyGroup(TableLevel L)
    {
        for (int g = 0; g < L.GroupCount; g++)
        {
            if (_boxes.Make(L.Groups[g].Box).Context == Tree.FormattingContext.TableRowGroup)
            {
                return g;
            }
        }

        return 0;
    }

    private static double RowlessGroupHeight(TableLevel L)
    {
        double h = 0;
        for (int g = 0; g < L.GroupCount; g++)
        {
            h = double.IsNaN(L.Groups[g].Spec) ? h : Math.Max(h, L.Groups[g].Spec);
        }

        return h;
    }
}

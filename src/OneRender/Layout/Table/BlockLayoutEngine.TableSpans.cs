namespace OneRender.Layout;

public sealed partial class BlockLayoutEngine
{
    // Cells that span columns (CSS Tables 3 §3.8.3 and §3.9.3.2). Shorter spans go first and, of one length, earlier ones; each sees
    // the columns as the ones before it left them, which is what browsers do with spans that overlap.
    private static void SpreadColumnSpans(TableLevel L)
    {
        int count = 0;
        for (int i = 0; i < L.CellCount; i++)
        {
            ref TableCell cell = ref L.Cells[i];
            if (cell.Skip || cell.ColSpan == 1)
            {
                continue;
            }

            if (count == L.Spans.Length)
            {
                Array.Resize(ref L.Spans, count * 2);
            }

            L.Spans[count++] = (cell.ColSpan, cell.Col, 0, i);
        }

        if (count == 0)
        {
            return;
        }

        for (int j = 0; j < L.ColumnCount; j++)
        {
            ref TableColumn col = ref L.Columns[j];
            col.Max = Math.Max(col.Max, col.Min);
            col.NatMax = col.Max;
        }

        Array.Sort(L.Spans, 0, count);
        for (int s = 0; s < count; s++)
        {
            SpreadSpan(L, in L.Cells[L.Spans[s].Cell]);
        }
    }

    private static void SpreadSpan(TableLevel L, in TableCell cell)
    {
        int c0 = cell.Col, c1 = cell.Col + cell.ColSpan;
        double sumMin = 0, sumMax = 0, percent = 0, shareMax = 0;
        int open = 0, tracks = 0;
        for (int j = c0; j < c1; j++)
        {
            ref TableColumn col = ref L.Columns[j];
            if (col.Merged)
            {
                continue;
            }

            tracks++;
            sumMin += col.Min;
            sumMax += col.Max;
            if (col.Percent > 0)
            {
                percent += col.Percent;
            }
            else
            {
                open++;
                shareMax += col.NatMax;
            }
        }

        double inner = L.SpacingH * Math.Max(0, tracks - 1);
        if (cell.Percent > percent)
        {
            for (int j = c0; j < c1; j++)
            {
                ref TableColumn col = ref L.Columns[j];
                if (!(col.Percent > 0) && !col.Merged)
                {
                    col.Percent = (cell.Percent - percent) * (shareMax > 0 ? col.NatMax / shareMax : 1.0 / open);
                }
            }
        }

        double exMin = cell.Min - sumMin - inner;
        if (exMin > 0)
        {
            // Up to the columns' max-content widths the shortfall follows the room each has left.
            double within = Math.Min(exMin, Math.Max(0, sumMax - sumMin));
            for (int j = c0; j < c1; j++)
            {
                ref TableColumn col = ref L.Columns[j];
                col.Min += sumMax > sumMin ? within * (col.Max - col.Min) / (sumMax - sumMin) : 0;
            }

            if (exMin > within)
            {
                RaiseMinimums(L, c0, c1, cell.Min - inner);
            }

            sumMax = 0;
            for (int j = c0; j < c1; j++)
            {
                ref TableColumn col = ref L.Columns[j];
                col.Max = Math.Max(col.Max, col.Min);
                sumMax += col.Max;
            }
        }

        double percentNow = 0;
        for (int j = c0; j < c1; j++)
        {
            percentNow += L.Columns[j].Percent > 0 ? L.Columns[j].Percent : 0;
        }

        double exMax = cell.Max - sumMax - inner;
        if (exMax <= 0)
        {
            return;
        }

        ExcessGroup group = GroupForExcess(L, c0, c1, false);
        // Columns with a width of their own keep it whatever a spanning cell without one would like: percentage columns beside them take
        // the excess, and with none of those nobody does.
        if (group.Constrained && double.IsNaN(cell.Fixed))
        {
            for (int j = c0; j < c1; j++)
            {
                ref TableColumn col = ref L.Columns[j];
                col.Max += col.Percent > 0 ? exMax * col.Percent / percentNow : 0;
            }

            return;
        }

        for (int j = c0; j < c1; j++)
        {
            ref TableColumn col = ref L.Columns[j];
            col.Max += group.Share(in col, col.Max, sumMax, exMax);
        }
    }

    // Past the max-content widths a percentage column takes its percentage of the cell; the others share the rest.
    private static void RaiseMinimums(TableLevel L, int c0, int c1, double target)
    {
        double others = 0;
        int plain = 0;
        for (int j = c0; j < c1; j++)
        {
            ref TableColumn col = ref L.Columns[j];
            plain += col.Percent > 0 ? 0 : 1;
        }

        for (int j = c0; j < c1; j++)
        {
            ref TableColumn col = ref L.Columns[j];
            if (col.Percent > 0 && plain > 0)
            {
                col.Min = Math.Max(col.Min, Math.Min(col.Percent, 100) * target / 100);
                target -= col.Min;
            }
            else
            {
                others += col.Min;
            }
        }

        if (target <= others)
        {
            return;
        }

        ExcessGroup group = GroupForExcess(L, c0, c1, plain > 0);
        double excess = target - others;
        for (int j = c0; j < c1; j++)
        {
            ref TableColumn col = ref L.Columns[j];
            if (plain == 0 || !(col.Percent > 0))
            {
                col.Min += group.Share(in col, col.Min, others, excess);
            }
        }
    }

    // The columns of a range that excess width goes to, and by what measure (CSS Tables 3 §3.9.3.2): auto columns with content,
    // else empty auto columns, else columns with a width, else percentage columns in proportion to their percentages, else all alike.
    private readonly struct ExcessGroup(int rank, double weight, int count)
    {
        public bool Constrained => rank == 2;

        public static int Rank(in TableColumn col) =>
            col.Percent > 0 ? 3 : !col.HasFixed ? (col.Max > 0 ? 0 : 1) : col.Max > 0 ? 2 : 4;

        public static double Weight(in TableColumn col) => Rank(in col) switch { 0 or 2 => col.Max, 3 => col.Percent, _ => 1 };

        // What one column, now `value` of a range summing to `sum`, gains from the excess. Percentage columns end up in proportion to
        // their percentages rather than gaining in proportion.
        public double Share(in TableColumn col, double value, double sum, double excess) =>
            col.Merged ? 0
            : rank == 4 ? excess / count
            : Rank(in col) != rank ? 0
            : rank == 3 ? Math.Max(0, ((sum + excess) * col.Percent / weight) - value)
            : excess * Weight(in col) / weight;
    }

    private static ExcessGroup GroupForExcess(TableLevel L, int c0, int c1, bool skipPercent)
    {
        int best = 4, count = 0;
        double weight = 0;
        for (int j = c0; j < c1; j++)
        {
            ref TableColumn col = ref L.Columns[j];
            if (col.Merged || (skipPercent && col.Percent > 0))
            {
                continue;
            }

            int rank = ExcessGroup.Rank(in col);
            if (rank < best)
            {
                best = rank;
                weight = 0;
            }

            if (rank == best)
            {
                weight += ExcessGroup.Weight(in col);
            }

            count++;
        }

        return new ExcessGroup(best, weight, count);
    }

    // Fixed layout: a first-row cell that spans columns gives those without a width of their own what its width leaves over the others.
    private static void SplitFixedSpans(TableLevel L, double avail)
    {
        for (int i = 0; i < L.CellCount && L.Cells[i].Row == 0; i++)
        {
            ref TableCell cell = ref L.Cells[i];
            if (cell.ColSpan == 1 || (double.IsNaN(cell.Fixed) && double.IsNaN(cell.Percent)))
            {
                continue;
            }

            // A length covers the spacing between its columns; a percentage is shared out whole.
            double left = double.IsNaN(cell.Fixed) ? cell.Percent * avail / 100 : cell.Fixed - (L.SpacingH * (cell.ColSpan - 1));
            int open = 0;
            for (int j = cell.Col; j < cell.Col + cell.ColSpan; j++)
            {
                ref TableColumn col = ref L.Columns[j];
                if (col.HasFixed)
                {
                    left -= col.Fixed;
                }
                else if (!double.IsNaN(col.Percent))
                {
                    left -= col.Percent * avail / 100;
                }
                else if (!col.Collapsed)
                {
                    open++;
                }
            }

            for (int j = cell.Col; open > 0 && left > 0 && j < cell.Col + cell.ColSpan; j++)
            {
                ref TableColumn col = ref L.Columns[j];
                if (!col.HasFixed && double.IsNaN(col.Percent) && !col.Collapsed)
                {
                    col.Fixed = left / open;
                    col.HasFixed = true;
                }
            }
        }
    }
}

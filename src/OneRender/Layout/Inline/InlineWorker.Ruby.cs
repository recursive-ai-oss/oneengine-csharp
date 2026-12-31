using OneFont;
using OneRender.Style;
using OneRender.Tree;
using OneRender.Text;

namespace OneRender.Layout;

// Where a ruby column is cut: before character Src of its Leaf-th text box, in tree order. Start is the column's own start; End its end.
internal readonly record struct RubyPoint(int Leaf, int Src)
{
    public static RubyPoint Start => default;

    public static RubyPoint End => new(int.MaxValue, 0);
}

// What the line around a ruby column tells the column's own layout: where its tab stops count from (CSS Text 3 section 4.2) and, for a
// column that breaks with the line (CSS Ruby 1 section 3.4), which part of each base and annotation this fragment holds.
internal sealed class RubyColumnContext
{
    public int Column = -1;
    public double TabOrigin;
    public readonly List<(int Cell, RubyPoint From, RubyPoint To)> Windows = [];

    // When not negative, the cell whose break opportunities are wanted.
    public int CollectCell = -1;
    public readonly List<RubyPoint> Found = [];
}

internal interface IRubyColumnHost
{
    RubyColumnContext? RubyColumn { get; }

    // Lays out and measures the column's boxes under the context until the matching Leave; what was measured of them before is dropped.
    void EnterRubyColumn(RubyColumnContext context);

    void LeaveRubyColumn();
}

internal sealed partial class InlineWorker
{
    // A column with a base or annotation longer than this is not broken: each line measures what is left of it, and each cut searches the
    // annotations.
    private const int MaxBrokenRubyText = 4096;

    private sealed class RubyCellCut
    {
        public int Cell;
        public readonly List<RubyPoint> Points = []; // Points[k - 1] is where the k-th cut of the column falls in this cell
    }

    private sealed class RubyPlan
    {
        public Elem Full;
        public bool Tabs;
        public bool Breakable;
        public List<RubyCellCut>? Cuts; // null until a line needs them
        public int CutCount;
        public bool Part; // the element now holds a fragment of the column, not the whole of it
    }

    private readonly Dictionary<int, RubyPlan?> _rubyPlans = []; // by element index
    private RubyColumnContext? _rubyCell; // the context, when the container is a cell of its column
    private readonly List<int> _rubyLeaves = []; // the text boxes of a ruby cell, in the order they are collected
    private int _rubyAt, _rubyFrom; // the last ruby column the line being scanned reached, and the cut it starts at
    private double _rubyBefore;     // the line's width before that column

    private IRubyColumnHost? RubyHost => _host as IRubyColumnHost;

    private void ResetRuby()
    {
        _rubyPlans.Clear();
        _rubyCell = null;
        if (RubyHost?.RubyColumn is { } context)
        {
            int row = _boxes.ParentOf(_container.Index);
            if (row >= 0 && _boxes.ParentOf(row) == context.Column)
            {
                _rubyCell = context;
            }
        }

        _tabOrigin = _rubyCell?.TabOrigin ?? 0;
    }

    private double AmbientTabOrigin => _rubyCell?.TabOrigin ?? 0;

    // Narrows the next text box of a ruby cell to the part this fragment of its column holds. False when none of it does.
    private bool RubyWindow(int box, out int from, out int to)
    {
        from = 0;
        to = -1;
        if (_rubyCell is not { } context)
        {
            return true;
        }

        int leaf = _rubyLeaves.Count;
        _rubyLeaves.Add(box);
        foreach ((int cell, RubyPoint start, RubyPoint end) in context.Windows)
        {
            if (cell != _container.Index)
            {
                continue;
            }

            if (leaf < start.Leaf || leaf > end.Leaf || (leaf == end.Leaf && end.Src == 0))
            {
                return false;
            }

            from = leaf == start.Leaf ? start.Src : 0;
            to = leaf == end.Leaf ? end.Src : -1;
        }

        return true;
    }

    // The break opportunities this cell found, as places in its text boxes.
    private void CollectRubyCuts()
    {
        _rubyPlans.Clear(); // the elements are new
        if (_rubyCell is not { } context || context.CollectCell != _container.Index)
        {
            return;
        }

        context.Found.Clear();
        int leaf = 0, box = -1;
        for (int r = 0; r < _rawN; r++)
        {
            ref readonly Elem e = ref _raw[r];
            if (e.Kind is not (EK.Text or EK.Tab))
            {
                continue;
            }

            if (e.Box != box)
            {
                box = e.Box;
                leaf = _rubyLeaves.IndexOf(box);
            }

            for (int p = e.Start; p < e.Start + e.Len; p++)
            {
                if (leaf >= 0 && p > 0 && _opp[p] != OppNone && _src[p] >= 0)
                {
                    context.Found.Add(new RubyPoint(leaf, _src[p]));
                }
            }
        }
    }

    private bool RubyHasTabs(int column)
    {
        bool tabs = false, plain = true;
        if (RubyHost is not null && _container.Values.Frame == FlowFrame.HorizontalTb)
        {
            for (Box row = _boxes.Make(column).FirstChild; !row.IsNull; row = row.NextSibling)
            {
                for (Box cell = row.FirstChild; !cell.IsNull; cell = cell.NextSibling)
                {
                    ScanRubyCell(cell, ref tabs, ref plain);
                }
            }
        }

        return tabs;
    }

    private RubyPlan? PlanOf(int e)
    {
        if (_rubyPlans.TryGetValue(e, out RubyPlan? known))
        {
            return known;
        }

        RubyPlan? plan = null;
        int box = _el[e].Box;
        if (RubyHost is not null && ((BoxTraits)_boxes.Make(box).Flags & BoxTraits.RubyColumn) != 0 && _container.Values.Frame == FlowFrame.HorizontalTb)
        {
            bool tabs = false, plain = true;
            int rows = 0, baseText = 0, longest = 0;
            for (Box row = _boxes.Make(box).FirstChild; !row.IsNull; row = row.NextSibling)
            {
                rows++;
                Box cell = row.FirstChild;
                if (cell.IsNull || !cell.NextSibling.IsNull)
                {
                    plain = false; // an annotation that spans bases keeps them together
                }

                for (; !cell.IsNull; cell = cell.NextSibling)
                {
                    int length = ScanRubyCell(cell, ref tabs, ref plain);
                    longest = Math.Max(longest, length);
                    if ((row.Flags & BoxTraits.RubyBaseRow) != 0)
                    {
                        baseText = length;
                    }
                }
            }

            bool breakable = plain && rows > 0 && baseText > 1 && longest <= MaxBrokenRubyText;
            if (tabs || breakable)
            {
                plan = new RubyPlan { Full = _el[e], Tabs = tabs, Breakable = breakable };
            }
        }

        _rubyPlans[e] = plan;
        return plan;
    }

    // The length of a cell's text; notes preserved tabs, and anything but text in inline boxes.
    private int ScanRubyCell(Box cell, ref bool tabs, ref bool plain)
    {
        int length = 0, seen = 0;
        Box b = cell.FirstChild;
        while (!b.IsNull)
        {
            if ((++seen & 255) == 0)
            {
                _ct.ThrowIfCancellationRequested();
            }

            if (b.Kind == BoxKind.Text)
            {
                length += b.Text.Length;
                tabs |= b.Values.WhiteSpaceCollapse is WhiteSpaceCollapseKind.Preserve or WhiteSpaceCollapseKind.BreakSpaces && b.Text.Contains('\t');
            }
            else if (b.Kind != BoxKind.Inline || (b.Flags & BoxTraits.OutOfFlow) != 0)
            {
                plain = false;
            }

            if (!b.FirstChild.IsNull)
            {
                b = b.FirstChild;
                continue;
            }

            while (!b.IsNull && b.NextSibling.IsNull)
            {
                b = b.Parent.Index == cell.Index ? default : b.Parent;
            }

            b = b.IsNull ? b : b.NextSibling;
        }

        return length;
    }

    private static void CellText(Box cell, System.Text.StringBuilder text, List<int> starts)
    {
        Box b = cell.FirstChild;
        while (!b.IsNull)
        {
            if (b.Kind == BoxKind.Text)
            {
                starts.Add(text.Length);
                text.Append(b.Text);
            }

            if (!b.FirstChild.IsNull)
            {
                b = b.FirstChild;
                continue;
            }

            while (!b.IsNull && b.NextSibling.IsNull)
            {
                b = b.Parent.Index == cell.Index ? default : b.Parent;
            }

            b = b.IsNull ? b : b.NextSibling;
        }
    }

    // CSS Ruby 1 section 3.4.2: the bases break where their text allows, and each annotation at the opportunity nearest the same share of its
    // own text. An annotation's `white-space: nowrap`, which the default style sheet sets, does not forbid the break (as browsers do not).
    private void FindRubyCuts(RubyPlan plan, int column)
    {
        var cuts = new List<RubyCellCut>();
        plan.Cuts = cuts;
        plan.CutCount = 0;
        Box baseCell = default;
        var notes = new List<Box>();
        for (Box row = _boxes.Make(column).FirstChild; !row.IsNull; row = row.NextSibling)
        {
            if ((row.Flags & BoxTraits.RubyBaseRow) != 0)
            {
                baseCell = row.FirstChild;
            }
            else
            {
                notes.Add(row.FirstChild);
            }
        }

        if (baseCell.IsNull)
        {
            return;
        }

        var context = new RubyColumnContext { Column = column, CollectCell = baseCell.Index };
        RubyHost!.EnterRubyColumn(context);
        try
        {
            _host!.GetAtomicContribution(_boxes.Make(column), out _, out _);
        }
        finally
        {
            RubyHost!.LeaveRubyColumn();
        }

        if (context.Found.Count == 0)
        {
            return;
        }

        var text = new System.Text.StringBuilder();
        var starts = new List<int>();
        CellText(baseCell, text, starts);
        int baseLength = text.Length;
        var baseOffsets = new List<int>(context.Found.Count);
        foreach (RubyPoint p in context.Found)
        {
            baseOffsets.Add(p.Leaf < starts.Count ? starts[p.Leaf] + p.Src : baseLength);
        }

        var noteText = new (byte[] Breaks, List<int> Starts)[notes.Count];
        for (int n = 0; n < notes.Count; n++)
        {
            text.Clear();
            var at = new List<int>();
            CellText(notes[n], text, at);
            var breaks = new byte[text.Length + 1];
            ref readonly ComputedValues noteStyle = ref notes[n].Values;
            if (noteStyle.WordBreak == WordBreakKind.BreakAll || noteStyle.LineBreak == LineBreakKind.Anywhere)
            {
                TextSegmentation.FillGraphemeStarts(text.ToString(), breaks);
            }
            else
            {
                TextSegmentation.FillLineBreakOpportunities(text.ToString(), breaks, DictionaryBreaks);
            }

            noteText[n] = (breaks, at);
        }

        var baseCut = new RubyCellCut { Cell = baseCell.Index };
        cuts.Add(baseCut);
        foreach (Box note in notes)
        {
            cuts.Add(new RubyCellCut { Cell = note.Index });
        }

        var last = new int[notes.Count];
        var next = new int[notes.Count];
        for (int k = 0; k < context.Found.Count; k++)
        {
            bool all = true;
            for (int n = 0; n < notes.Count && all; n++)
            {
                (byte[] breaks, _) = noteText[n];
                int length = breaks.Length - 1;
                if (length == 0)
                {
                    next[n] = 0;
                    continue;
                }

                int want = (int)Math.Round((double)baseOffsets[k] * length / baseLength, MidpointRounding.AwayFromZero);
                int found = -1;
                for (int step = 0; step < length && found < 0; step++)
                {
                    int low = want - step, high = want + step;
                    found = low > last[n] && low < length && breaks[low] != OppNone ? low : high > last[n] && high < length && breaks[high] != OppNone ? high : -1;
                }

                next[n] = found;
                all = found >= 0;
            }

            if (!all)
            {
                continue;
            }

            baseCut.Points.Add(context.Found[k]);
            for (int n = 0; n < notes.Count; n++)
            {
                List<int> at = noteText[n].Starts;
                int leaf = 0;
                while (leaf + 1 < at.Count && at[leaf + 1] <= next[n])
                {
                    leaf++;
                }

                cuts[n + 1].Points.Add(at.Count == 0 ? RubyPoint.End : new RubyPoint(leaf, next[n] - at[leaf]));
                last[n] = next[n];
            }

            plan.CutCount++;
        }
    }

    // The context for the fragment of a column between two cuts (0 is its start or, as the end, its end), with tab stops counted from origin.
    private static RubyColumnContext PartContext(RubyPlan plan, int column, int from, int to, double origin)
    {
        var context = new RubyColumnContext { Column = column, TabOrigin = plan.Tabs ? origin : 0 };
        if ((from > 0 || to > 0) && plan.Cuts is { } cuts)
        {
            foreach (RubyCellCut cut in cuts)
            {
                context.Windows.Add((cut.Cell, from > 0 ? cut.Points[from - 1] : RubyPoint.Start, to > 0 ? cut.Points[to - 1] : RubyPoint.End));
            }
        }

        return context;
    }

    // The width the fragment of a column takes in the line when it does not wrap inside.
    private double RubyPartWidth(RubyPlan plan, int column, int from, int to, double origin)
    {
        RubyColumnContext context = PartContext(plan, column, from, to, origin);
        Box box = _boxes.Make(column);
        double max;
        RubyHost!.EnterRubyColumn(context);
        try
        {
            _host!.GetAtomicContribution(box, out _, out max);
        }
        finally
        {
            RubyHost!.LeaveRubyColumn();
        }

        Elem full = plan.Full;
        RubyOverhang(in full, box, max, out double left, out double right);
        return max - (from > 0 ? 0 : left) - (to > 0 ? 0 : right);
    }

    // The width the column that starts at cut `from` adds to the line being scanned, which is `before` wide from the block's start edge.
    private double RubyScanWidth(RubyPlan? plan, int e, int from, double before) =>
        plan is null || (!plan.Tabs && from == 0) ? double.NaN : RubyPartWidth(plan, _el[e].Box, from, 0, before);

    // The last cut after `from` that leaves a fragment no wider than room.
    private bool TrySplitRuby(int e, int from, double room, double origin, out int cut, out double width)
    {
        cut = 0;
        width = 0;
        RubyPlan? plan = PlanOf(e);
        if (plan is null || !plan.Breakable || !(room > 0) || V(_el[e].Box).TextWrapMode != TextWrapModeKind.Wrap)
        {
            return false;
        }

        if (plan.Cuts is null)
        {
            FindRubyCuts(plan, _el[e].Box);
        }

        // Galloping then halving, so that a line costs what fits on it rather than what is left of the base.
        int low = from, high = plan.CutCount + 1;
        for (int step = 1; low + step < high; step *= 2)
        {
            int k = low + step;
            double w = RubyPartWidth(plan, _el[e].Box, from, k, origin);
            if (w > room + Eps)
            {
                high = k;
                break;
            }

            (low, cut, width) = (k, k, w);
        }

        while (high - low > 1)
        {
            int k = low + ((high - low) / 2);
            double w = RubyPartWidth(plan, _el[e].Box, from, k, origin);
            if (w > room + Eps)
            {
                high = k;
            }
            else
            {
                (low, cut, width) = (k, k, w);
            }
        }

        return cut > from;
    }

    // Scans one line, then moves its end into the last ruby column it reached when the column, or what may not be broken from it, did not fit.
    private void ScanLine(int e0, int c0, double avail, double indent)
    {
        _rubyAt = -1;
        ScanLineItems(e0, c0, avail, indent);
        if (_measureWhich != 0 || _rubyAt < 0)
        {
            return;
        }

        int at = _rubyAt, from = _rubyFrom;
        bool before = !_endForced && (_endE < at || (_endE == at && _endC <= from));
        bool over = _lineW > avail + Eps && _endE > at;
        if ((before || over) && TrySplitRuby(at, from, avail - _rubyBefore, _rubyBefore + _tabOrigin, out int cut, out double width))
        {
            SetEnd(at, cut, false, false, _rubyBefore + width);
        }
    }

    // Lays out the fragment of a column that the line holds, in place of what the element held.
    private void LayoutRubyPart(int e, int from, int to, double origin)
    {
        // Most columns are laid out whole, once: nothing is planned for them.
        if (from == 0 && to == 0 && !_rubyPlans.ContainsKey(e) && !RubyHasTabs(_el[e].Box))
        {
            return;
        }

        RubyPlan? plan = PlanOf(e);
        if (plan is null || (!plan.Tabs && !plan.Part && from == 0 && to == 0))
        {
            return;
        }

        ref Elem el = ref _el[e];
        if (el.Frag >= 0 && el.Frag != int.MaxValue && _out.ParentOf(el.Frag) == _parent.Index)
        {
            _out.Discard(_out.Make(el.Frag));
        }

        plan.Part = from > 0 || to > 0;
        el = plan.Full;
        _rubyCutLeft = from > 0;
        _rubyCutRight = to > 0;
        RubyHost!.EnterRubyColumn(PartContext(plan, el.Box, from, to, origin));
        try
        {
            PrepareAtomic(ref el);
        }
        finally
        {
            RubyHost!.LeaveRubyColumn();
            _rubyCutLeft = _rubyCutRight = false;
        }
    }

    private bool _rubyCutLeft, _rubyCutRight; // the fragment being laid out ends at a line's edge on that side
}

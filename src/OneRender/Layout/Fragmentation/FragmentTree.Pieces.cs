namespace OneRender.Layout;

// Fragmentation rewrites a laid-out subtree into fragmentainers: it moves fragments between parents and splits a box into one
// piece per fragmentainer. These operations stay internal; the fragment tree's public surface is read-only for them.
public sealed partial class FragmentTree
{
    /// <summary>Appends a fragmentainer fragment (a column) as the last child of <paramref name="parent"/>.</summary>
    internal int AddColumnFragment(int parent, Rect rect, int index)
    {
        int i = Append(FragmentKind.Column, new Fragment(this, parent), -1, rect);
        _f[i].Fragmentainer = index;
        return i;
    }

    /// <summary>Removes all children of <paramref name="parent"/> from its list and returns the first one (their sibling links stay, so the caller can walk them).</summary>
    internal int DetachChildren(int parent)
    {
        _copyShifted = true;
        int first = _f[parent].First;
        _f[parent].First = -1;
        _f[parent].Last = -1;
        return first;
    }

    /// <summary>Cuts <paramref name="parent"/>'s children after <paramref name="child"/> off its list and returns the first of them (their sibling links stay), or -1.</summary>
    internal int TruncateAfter(int parent, int child)
    {
        _copyShifted = true;
        int tail = _f[child].Next;
        _f[child].Next = -1;
        _f[parent].Last = child;
        return tail;
    }

    /// <summary>Unlinks <paramref name="child"/>, which must be the last child of <paramref name="parent"/>.</summary>
    internal void RemoveLastChild(int parent, int child)
    {
        _copyShifted = true;
        int prev = -1;
        for (int c = _f[parent].First; c >= 0 && c != child; c = _f[c].Next)
        {
            prev = c;
        }

        if (prev < 0)
        {
            _f[parent].First = -1;
            _f[parent].Last = -1;
        }
        else
        {
            _f[prev].Next = -1;
            _f[parent].Last = prev;
        }

        _f[child].Next = -1;
    }

    /// <summary>Links the detached fragment <paramref name="child"/> into the parent of <paramref name="after"/>, right after it.</summary>
    internal void InsertAfter(int after, int child)
    {
        _copyShifted = true;
        int parent = _f[after].Parent;
        _f[child].Parent = parent;
        _f[child].Next = _f[after].Next;
        _f[after].Next = child;
        if (parent >= 0 && _f[parent].Last == after)
        {
            _f[parent].Last = child;
        }
    }

    /// <summary>Unlinks <paramref name="child"/> from <paramref name="parent"/>'s list; <paramref name="prev"/> is the sibling before it, or -1.</summary>
    internal void UnlinkChild(int parent, int prev, int child)
    {
        _copyShifted = true;
        int next = _f[child].Next;
        if (prev < 0)
        {
            _f[parent].First = next;
        }
        else
        {
            _f[prev].Next = next;
        }

        if (_f[parent].Last == child)
        {
            _f[parent].Last = prev;
        }
    }

    /// <summary>Appends an existing fragment (detached, or a fresh piece) as the last child of <paramref name="parent"/>.</summary>
    internal void AppendChild(int parent, int child)
    {
        _copyShifted = true;
        _f[child].Parent = parent;
        _f[child].Next = -1;
        if (_f[parent].Last >= 0)
        {
            _f[_f[parent].Last].Next = child;
        }
        else
        {
            _f[parent].First = child;
        }

        _f[parent].Last = child;
    }

    /// <summary>
    /// Creates the next piece of a box fragment: a copy of <paramref name="source"/> without children, linked into the box's piece
    /// chain right after <paramref name="previous"/>. The new fragment is not yet attached to a parent.
    /// </summary>
    internal int NewPiece(int source, int previous, Rect rect)
    {
        _copyShifted = true;
        if (_count == _f.Length)
        {
            Grow();
        }

        int i = _count++;
        DropTableBorders(i);
        if (TryGetTableBorders(source, out TableBorderPaint sourceBorders))
        {
            // CSS Tables 3 §2: every piece of a collapsed-border table or cell draws the borders that won on its sides.
            // The rectangles of an uneven border are those of the whole cell: a slice of a cell draws its four sides instead.
            ReadOnlySpan<TableBorderPiece> parts = Math.Abs(rect.Height - _f[source].H) < 0.01 && Math.Abs(rect.Width - _f[source].W) < 0.01
                ? TableBorderPieces(in sourceBorders) : default;
            sourceBorders.PieceStart = sourceBorders.PieceCount = 0;
            SetTableBorders(i, in sourceBorders);
            SetTableBorderPieces(i, parts);
        }

        DropGapRules(i);
        _f[i].Kind = _f[source].Kind;
        _f[i].Traits = _f[source].Traits;
        _f[i].AnchorBox = _f[source].AnchorBox;
        _f[i].AnchorAxes = _f[source].AnchorAxes;
        _f[i].Box = _f[source].Box;
        _f[i].Parent = -1;
        _f[i].First = -1;
        _f[i].Last = -1;
        _f[i].Next = -1;
        _f[i].TextStart = _f[source].TextStart;
        _f[i].TextLength = _f[source].TextLength;
        _f[i].Run = _f[source].Run;
        _f[i].Fragmentainer = 0;
        _f[i].X = rect.X;
        _f[i].Y = rect.Y;
        _f[i].W = rect.Width;
        _f[i].H = rect.Height;
        _f[i].Baseline = _f[source].Baseline;
        _f[i].Ex = 0;
        _f[i].Ox = 0;
        PutBorder(i, BorderOf(source));
        PutPadding(i, PaddingOf(source));
        int b = _f[source].Box;
        _nextOfBox[i] = _nextOfBox[previous];
        _nextOfBox[previous] = i;
        if (b >= 0 && _boxLast[b] == previous)
        {
            _boxLast[b] = i;
        }

        return i;
    }

    /// <summary>
    /// Copies the subtree of <paramref name="src"/> as the last child of <paramref name="parent"/>, with the root of the copy at
    /// <paramref name="rect"/>. Box fragments of the copy join their box's chain of pieces; every fragment of the copy is marked
    /// <see cref="FragmentTraits.Repeated"/>. Glyph runs are shared. With <paramref name="containedBy"/> set, boxes positioned against a box outside
    /// that one are left out: they belong to the page or column their containing block puts them on.
    /// </summary>
    internal int CloneSubtree(int src, int parent, Rect rect, int containedBy = -1)
    {
        _copyShifted = true;
        int root = CopyOne(src);
        _f[root].X = rect.X;
        _f[root].Y = rect.Y;
        PutSize(root, rect.Width, rect.Height);
        AppendChild(parent, root);
        var stack = new Stack<(int Src, int Dst, int Next)>();
        stack.Push((src, root, _f[src].First));
        while (stack.Count > 0)
        {
            (int s, int d, int next) = stack.Pop();
            if (next < 0)
            {
                continue;
            }

            stack.Push((s, d, _f[next].Next));
            if (containedBy >= 0 && (FragmentKind)_f[next].Kind == FragmentKind.Box && Boxes.Make(_f[next].Box).IsPositionedOutside(Boxes.Make(containedBy)))
            {
                continue;
            }

            int copy = CopyOne(next);
            AppendChild(d, copy);
            stack.Push((next, copy, _f[next].First));
        }

        return root;
    }

    private int CopyOne(int source)
    {
        if (_count == _f.Length)
        {
            Grow();
        }

        int i = _count++;
        DropTableBorders(i);
        DropGapRules(i);
        _src[i] = -1;
        _f[i].Kind = _f[source].Kind;
        _f[i].Traits = (byte)(_f[source].Traits | (byte)FragmentTraits.Repeated);
        _f[i].AnchorBox = _f[source].AnchorBox;
        _f[i].AnchorAxes = _f[source].AnchorAxes;
        _f[i].Box = _f[source].Box;
        _f[i].Parent = -1;
        _f[i].First = -1;
        _f[i].Last = -1;
        _f[i].Next = -1;
        _f[i].Prev = -1;
        _nextOfBox[i] = -1;
        _f[i].TextStart = _f[source].TextStart;
        _f[i].TextLength = _f[source].TextLength;
        _f[i].Run = _f[source].Run;
        _f[i].Fragmentainer = _f[source].Fragmentainer;
        _f[i].X = _f[source].X;
        _f[i].Y = _f[source].Y;
        _f[i].W = _f[source].W;
        _f[i].H = _f[source].H;
        _f[i].Baseline = _f[source].Baseline;
        CopyEdges(this, source, i);
        int b = _f[source].Box;
        if ((FragmentKind)_f[source].Kind == FragmentKind.Box && b >= 0 && b < _boxLast.Length && _boxLast[b] >= 0)
        {
            _nextOfBox[_boxLast[b]] = i;
            _boxLast[b] = i;
        }

        return i;
    }

    internal void SetFragmentainer(int i, int index)
    {
        _copyShifted = true;
        _f[i].Fragmentainer = index;
    }

    internal void SetRaw(int i, Rect rect, Insets border, Insets padding)
    {
        _copyShifted = true;
        _f[i].X = rect.X;
        _f[i].Y = rect.Y;
        PutSize(i, rect.Width, rect.Height);
        PutBorder(i, border);
        PutPadding(i, padding);
    }

    internal void SetOverflowRaw(int i, Rect overflow)
    {
        _copyShifted = true;
        PutOverflow(i, overflow);
    }

    internal void SetKindFlag(int i, FragmentTraits traits)
    {
        _copyShifted = true;
        _f[i].Traits = (byte)traits;
    }
}

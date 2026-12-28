namespace OneRender.Layout;

public sealed partial class FragmentTree
{
    // Most fragments (text runs, lines, plain inline boxes) have no border, no padding, scrollable overflow equal to their own size and no
    // recorded containing block. Those values are not stored per fragment: a fragment whose values differ from them gets a slot in a
    // compact table, and one without a slot reads the defaults. Overflow has a table of its own because boxes that are not otherwise special
    // still need it once their size changes: the default overflow is the size the fragment has now, so a size change on a fragment without an
    // overflow slot first gives it a slot holding the overflow it had.
    private struct EdgeData
    {
        public Insets Border;
        public Insets Padding;
        public Rect ContainingRect;
    }

    private static readonly Rect NoContainingRect = new(0, 0, -1, -1);

    private EdgeData[] _ed = new EdgeData[16];
    private int _edCount;
    private Rect[] _ov = new Rect[16];
    private int _ovCount;

    private ref EdgeData SlotOf(int i)
    {
        int s = _f[i].Ex;
        if (s == 0)
        {
            if (_edCount == _ed.Length)
            {
                Array.Resize(ref _ed, _edCount * 2);
            }

            _ed[_edCount] = new EdgeData { ContainingRect = NoContainingRect };
            s = ++_edCount;
            _f[i].Ex = s;
        }

        return ref _ed[s - 1];
    }

    private ref Rect OverflowSlotOf(int i)
    {
        int s = _f[i].Ox;
        if (s == 0)
        {
            if (_ovCount == _ov.Length)
            {
                Array.Resize(ref _ov, _ovCount * 2);
            }

            _ov[_ovCount] = new Rect(0, 0, _f[i].W, _f[i].H);
            s = ++_ovCount;
            _f[i].Ox = s;
        }

        return ref _ov[s - 1];
    }

    internal Insets BorderOf(int i) => _f[i].Ex == 0 ? default : _ed[_f[i].Ex - 1].Border;

    internal Insets PaddingOf(int i) => _f[i].Ex == 0 ? default : _ed[_f[i].Ex - 1].Padding;

    internal Rect OverflowOf(int i) => _f[i].Ox == 0 ? new Rect(0, 0, _f[i].W, _f[i].H) : _ov[_f[i].Ox - 1];

    /// <summary>The containing block of an absolutely positioned box (its grid area, transformed ancestor or padding box), in the coordinates of the box's parent fragment; a negative width when none was recorded.</summary>
    internal Rect ContainingRectOf(int i) => _f[i].Ex == 0 ? NoContainingRect : _ed[_f[i].Ex - 1].ContainingRect;

    private void PutBorder(int i, Insets v)
    {
        if (_f[i].Ex == 0 && v.Equals(default(Insets)))
        {
            return;
        }

        SlotOf(i).Border = v;
    }

    private void PutPadding(int i, Insets v)
    {
        if (_f[i].Ex == 0 && v.Equals(default(Insets)))
        {
            return;
        }

        SlotOf(i).Padding = v;
    }

    private void PutOverflow(int i, Rect v)
    {
        if (_f[i].Ox == 0 && v.Equals(new Rect(0, 0, _f[i].W, _f[i].H)))
        {
            return;
        }

        OverflowSlotOf(i) = v;
    }

    private void PutContainingRect(int i, Rect v)
    {
        if (_f[i].Ex == 0 && v.Equals(NoContainingRect))
        {
            return;
        }

        SlotOf(i).ContainingRect = v;
    }

    // Changes the size of a fragment; one that has no overflow slot keeps the overflow it had.
    private void PutSize(int i, double w, double h)
    {
        if (_f[i].Ox == 0 && (_f[i].W != w || _f[i].H != h))
        {
            OverflowSlotOf(i);
        }

        _f[i].W = w;
        _f[i].H = h;
    }

    // Gives fragment d (of this tree) the edges of fragment s (of source, which may be this tree).
    private void CopyEdges(FragmentTree source, int s, int d)
    {
        int slot = source._f[s].Ex;
        if (slot == 0)
        {
            _f[d].Ex = 0;
        }
        else
        {
            if (_edCount == _ed.Length)
            {
                Array.Resize(ref _ed, _edCount * 2);
            }

            // Read before the table can move: the source may be this tree.
            EdgeData data = source._ed[slot - 1];
            _ed[_edCount] = data;
            _f[d].Ex = ++_edCount;
        }

        int ovSlot = source._f[s].Ox;
        if (ovSlot == 0)
        {
            _f[d].Ox = 0;
            return;
        }

        if (_ovCount == _ov.Length)
        {
            Array.Resize(ref _ov, _ovCount * 2);
        }

        Rect rect = source._ov[ovSlot - 1];
        _ov[_ovCount] = rect;
        _f[d].Ox = ++_ovCount;
    }
}

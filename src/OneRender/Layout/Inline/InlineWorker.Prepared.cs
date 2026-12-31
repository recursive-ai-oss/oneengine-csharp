using OneRender.Text;
using OneRender.Tree;

namespace OneRender.Layout;

// One layout places the same paragraph many times: flex and grid measure before they place, and scrollbars repeat the whole pass; and a later
// layout mostly finds the paragraphs as they were. What collecting and preparing a paragraph gives follows from the box tree and the fonts alone
// when it holds only text and inline boxes with absolute edges, so it is kept until the paragraph's box is marked dirty (see InlineLayoutEngine).
// Placing the lines of such a paragraph only reads it (what line breaking and emitting write belongs to atomic inlines, floats and first lines,
// none of which it has), so the worker borrows the kept arrays.
internal sealed partial class InlineWorker
{
    // Set by Collect when the paragraph holds something the block layout places (an atomic inline, a float, a positioned box) or an edge
    // that depends on the room given.
    private bool _widthBound;

    // The worker's own arrays while it borrows a kept paragraph's.
    private PreparedParagraph? _own;
    private bool _borrowing;

    internal Dictionary<int, PreparedParagraph>? Prepared { get; set; }

    // Where the fragments of kept paragraphs' lines are copied to; set with Prepared.
    internal FragmentTree? Lines { get; set; }

    // The number of the layout running, and the engine that says what is worth keeping.
    internal int Serial { get; set; }

    internal InlineLayoutEngine? Owner { get; set; }

    // A paragraph laid out more than this often in one layout at other widths or places keeps no further copy of its lines.
    private const int MaxCopies = 3;

    // The lines of a kept paragraph follow from its width and the place of its content box when no float is beside it and no line limit
    // or balancing applies. The same request again, as when flex or grid places what it measured, copies the fragments of the last time.
    private InlineLayoutResult LayoutKept(in InlineLayoutRequest request)
    {
        if (Prepared is null || Lines is null || !request.NoFloats || request.HasLineLimit || request.NoBalance || request.PastClampPoint || request.ClampAtNextLine
            || !Prepared.TryGetValue(_container.Index, out PreparedParagraph? p) || !Holds(p) || _out.FirstChildOf(_parent.Index) >= 0)
        {
            return LayoutLines(in request);
        }

        // What comes before the box says whether its first line is the block's first (text-indent).
        bool laterBlock = ContinuesABlock();
        if (p.Copy >= 0 && p.Width == request.AvailableWidth && p.DefiniteHeight.Equals(ContainerDefiniteHeight()) && p.Left == request.ContentLeft && p.Top == request.ContentTop
            && p.LaterBlock == laterBlock)
        {
            _out.CopyDescendantsAnew(Lines, p.Copy, _parent.Index);
            return p.Result;
        }

        InlineLayoutResult result = LayoutLines(in request);
        if (p.Serial != Serial)
        {
            p.Serial = Serial;
            p.Copies = 0;
        }

        if (p.Copies < MaxCopies)
        {
            p.Copies++;
            // A tree has one root: the copies hang off the first.
            Fragment root = Lines.CountInternal == 0 ? Lines.AddBox(default, _container, default) : new Fragment(Lines, 0);
            p.Copy = Lines.AddBox(root, _container, default).Index;
            Lines.CopyDescendants(_out, _parent.Index, p.Copy);
            p.Width = request.AvailableWidth;
            p.DefiniteHeight = ContainerDefiniteHeight();
            p.Left = request.ContentLeft;
            p.Top = request.ContentTop;
            p.LaterBlock = laterBlock;
            p.Result = result;
        }

        return result;
    }

    // Whether the paragraph was kept from the box as it is now.
    private bool Holds(PreparedParagraph p) => p.Edits == _boxes.StyleEdits && p.Stamp == _boxes.DirtyStampOf(_container.Index);

    private bool TryLoadPrepared()
    {
        if (Prepared is null || _rubyCell is not null)
        {
            return false;
        }

        if ((!Prepared.TryGetValue(_container.Index, out PreparedParagraph? p) || !Holds(p))
            && (!Owner!.TryGetForThisLayout(_container.Index, out p) || !Holds(p)))
        {
            return false;
        }

        _own ??= new PreparedParagraph();
        _own.T = _t;
        _own.Src = _src;
        _own.Cf = _cf;
        _own.Asp = _asp;
        _own.Tr = _tr;
        _own.Lv = _lv;
        _own.Opp = _opp;
        _own.Soft = _soft;
        _own.Gs = _gs;
        _own.ParaRtl = _paraRtl;
        _own.El = _el;
        _own.Shaped = _shaped;
        _borrowing = true;

        _n = p.Chars;
        _t = p.T;
        _src = p.Src;
        _cf = p.Cf;
        _asp = p.Asp;
        _tr = p.Tr;
        _hasTrim = p.HasTrim;
        _trimStartAt = -1;
        _lv = p.Lv;
        _opp = p.Opp;
        _soft = p.Soft;
        _gs = p.Gs;
        _paraRtl = p.ParaRtl;
        _el = p.El;
        _shaped = p.Shaped;
        _rawN = p.Raws;
        _elN = p.Elems;
        _paraLevel = p.ParaLevel;
        _bdepth[_container.Index] = 0;
        for (int i = 0; i < p.Opens; i++)
        {
            _bdepth[p.Boxes[i]] = p.Depths[i];
        }

        return true;
    }

    private void ReturnBorrowed()
    {
        if (!_borrowing)
        {
            return;
        }

        _borrowing = false;
        PreparedParagraph own = _own!;
        _t = own.T;
        _src = own.Src;
        _cf = own.Cf;
        _asp = own.Asp;
        _tr = own.Tr;
        _lv = own.Lv;
        _opp = own.Opp;
        _soft = own.Soft;
        _gs = own.Gs;
        _paraRtl = own.ParaRtl;
        _el = own.El;
        _shaped = own.Shaped;
    }

    // A paragraph that was just measured is about to be laid out in the same pass, so it is kept that long at least: preparing it again (line
    // breaking, graphemes, shaping) costs far more than the copy.
    private void SavePrepared(bool measured = false)
    {
        if (Prepared is null || _rubyCell is not null)
        {
            return;
        }

        if (_widthBound || _shyBox.Count != 0 || _wstN != 0 || _hasMarkerEnd || _boxes.TwinOf(_container.Index) >= 0)
        {
            Prepared.Remove(_container.Index);
            return;
        }

        bool keep = Owner!.WorthKeeping(_boxes, _container.Index, _boxes.DirtyStampOf(_container.Index));
        if (!keep && !measured)
        {
            return;
        }

        int open = 0;
        for (int i = 0; i < _rawN; i++)
        {
            open += _raw[i].Kind == EK.Open ? 1 : 0;
        }

        // A paragraph that changed takes over the arrays of its last version where they fit, so that one changing over and over allocates little.
        PreparedParagraph? p;
        if (!keep)
        {
            p = Owner.ForThisLayout(_container.Index);
        }
        else if (!Prepared.TryGetValue(_container.Index, out p))
        {
            Prepared[_container.Index] = p = new PreparedParagraph();
        }

        p.Edits = _boxes.StyleEdits;
        p.Stamp = _boxes.DirtyStampOf(_container.Index);
        p.Copy = -1;
        p.Chars = _n;
        Keep(ref p.T, _t.AsSpan(0, _n));
        Keep(ref p.Src, _src.AsSpan(0, _n));
        Keep(ref p.Cf, _cf.AsSpan(0, _n));
        Keep(ref p.Asp, _asp.AsSpan(0, _n));
        p.HasTrim = _hasTrim;
        Keep(ref p.Tr, _hasTrim ? _tr.AsSpan(0, _n) : []);
        Keep(ref p.Lv, _lv.AsSpan(0, _n));
        Keep(ref p.Opp, _opp.AsSpan(0, _n + 1));
        Keep(ref p.Soft, _soft.AsSpan(0, _n + 1));
        Keep(ref p.Gs, _gs.AsSpan(0, _n + 1));
        // Only a plaintext paragraph reads these.
        Keep(ref p.ParaRtl, _container.Values.UnicodeBidi == Style.UnicodeBidiKind.Plaintext ? _paraRtl.AsSpan(0, Math.Min(_n, _paraRtl.Length)) : []);
        Keep(ref p.El, _el.AsSpan(0, _elN));
        Keep(ref p.Shaped, _shaped.AsSpan(0, _elN));
        p.Raws = _rawN;
        p.Elems = _elN;
        p.ParaLevel = _paraLevel;
        p.Opens = open;
        if (p.Boxes.Length < open)
        {
            p.Boxes = new int[open];
            p.Depths = new int[open];
        }

        for (int i = 0, k = 0; i < _rawN; i++)
        {
            if (_raw[i].Kind == EK.Open)
            {
                p.Boxes[k] = _raw[i].Box;
                p.Depths[k++] = _bdepth[_raw[i].Box];
            }
        }
    }

    private static void Keep<T>(ref T[] kept, ReadOnlySpan<T> now)
    {
        if (kept.Length < now.Length || kept.Length > (2 * now.Length) + 16)
        {
            kept = now.ToArray();
        }
        else
        {
            now.CopyTo(kept);
        }
    }

    internal sealed class PreparedParagraph
    {
        public int Edits, Stamp, Serial, Chars, Raws, Elems, Opens, ParaLevel;
        public bool HasTrim, LaterBlock;

        // The lines of one request and what it returned.
        public int Copy = -1, Copies;
        public double Width, Left, Top;
        public double DefiniteHeight; // relative offsets in percent are part of the copied lines
        public InlineLayoutResult Result;
        public char[] T = [];
        public int[] Src = [], Boxes = [], Depths = [];
        public float[] Asp = [];
        public byte[] Tr = [], Cf = [], Lv = [], Opp = [], Soft = [], Gs = [];
        public bool[] ParaRtl = [];
        public Elem[] El = [];
        public ShapedText?[] Shaped = [];
    }
}

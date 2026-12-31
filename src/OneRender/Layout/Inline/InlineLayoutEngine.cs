using System.Diagnostics.CodeAnalysis;
using System.Threading;
using OneRender.Tree;

namespace OneRender.Layout;

/// <summary>
/// CSS inline layout: the engine behind <see cref="IInlineLayout"/> that the block layout uses for every block container whose
/// children are inline-level. It follows CSS Text 3 (white space, line breaking, alignment, spacing), CSS2 §10.8 and CSS Inline 3
/// (line box height, baselines, <c>vertical-align</c>), and CSS Writing Modes 3 with UAX #9 for bidirectional text.
/// See "Inline layout" in <c>docs/architecture.md</c> for the algorithm and its limits.
/// </summary>
/// <remarks>
/// One instance serves one thread at a time. Block layout re-enters it while an atomic inline (an inline-block, for example) is laid
/// out inside a line, so the paragraph state lives in workers kept per nesting level and reused; laying out an unchanged tree again
/// allocates nothing once the workers and the font service's caches are warm.
/// </remarks>
public sealed class InlineLayoutEngine : IInlineLayout, IAtomicInlineHostAware
{
    // The block layout nests atomic inlines to at most 32 levels; one more worker per level plus one for the measuring pass.
    private const int MaxDepth = 40;

    private readonly InlineWorker?[] _workers = new InlineWorker?[MaxDepth];
    private IAtomicInlineHost? _host;
    private int _depth;

    // Whether the content last measured had no atomic inline and no float: its widths asked nothing of the block layout.
    internal bool MeasuredTextOnly { get; private set; }

    /// <summary>Creates an inline layout. Pass it to <see cref="BlockLayoutEngine"/>, which supplies the atomic-inline services.</summary>
    public InlineLayoutEngine()
    {
    }

    // Frees the workers' per-box tables and the kept paragraphs; the next inline layout makes them again. Between layouts only.
    internal void ReleaseWorkers()
    {
        Array.Clear(_workers);
        _passKept.Clear();
        _passPool.Clear();
        Forget();
    }

    private Dictionary<int, InlineWorker.PreparedParagraph>? _prepared;
    private FragmentTree? _lines;
    private bool _keepPrepared;

    // What the kept paragraphs were prepared from.
    private BoxTree? _keptBoxes;
    private IFontProvider? _keptFonts;
    private int _keptEpoch, _keptFontVersion;

    // How many fragments the kept lines had after the first layout that kept them or the last time they were gathered again, and a number for the
    // layout running.
    private int _linesBase, _serial;

    // A later layout of a tree keeps a paragraph only once an earlier one has prepared it as it is now, so that a page changing from layout to layout
    // keeps, and allocates, nothing for what changes. By box: the dirty stamp and the layout that first prepared it.
    private (int Stamp, int Serial)[] _seen = [];
    private int _firstSerial;

    // Paragraphs measured in the layout running that are not worth keeping past it: the layout that follows the measure reads them. Their
    // objects and arrays are used again by the next layout, so that a page that changes all the time allocates nothing for them.
    private readonly Dictionary<int, InlineWorker.PreparedParagraph> _passKept = [];
    private readonly List<InlineWorker.PreparedParagraph> _passPool = [];

    internal InlineWorker.PreparedParagraph ForThisLayout(int box)
    {
        if (!_passKept.TryGetValue(box, out InlineWorker.PreparedParagraph? p))
        {
            if (_passKept.Count == _passPool.Count)
            {
                _passPool.Add(new InlineWorker.PreparedParagraph());
            }

            _passKept[box] = p = _passPool[_passKept.Count];
        }

        return p;
    }

    internal bool TryGetForThisLayout(int box, [NotNullWhen(true)] out InlineWorker.PreparedParagraph? p) => _passKept.TryGetValue(box, out p);

    internal bool WorthKeeping(BoxTree boxes, int box, int stamp)
    {
        if (_serial == _firstSerial)
        {
            return true;
        }

        if (box >= _seen.Length)
        {
            Array.Resize(ref _seen, Math.Max(boxes.Count, box + 1) * 2);
        }

        ref (int Stamp, int Serial) seen = ref _seen[box];
        if (seen.Serial > _firstSerial && seen.Stamp == stamp)
        {
            return seen.Serial != _serial;
        }

        seen = (stamp, _serial);
        return false;
    }

    // Off only for the test that compares the two.
    internal static bool ReusePreparedParagraphs { get => !t_reusePreparedParagraphsOff; set => t_reusePreparedParagraphsOff = !value; }

    [System.ThreadStatic]
    private static bool t_reusePreparedParagraphsOff;

    // Between these two the box tree does not change: paragraphs prepared once are placed from what was kept. With fonts, what is kept holds for later
    // layouts of the same tree with the same faces, for each paragraph whose box was not marked dirty since; without, for this layout only.
    internal void BeginLayout(BoxTree boxes, IFontProvider? fonts)
    {
        _keepPrepared = ReusePreparedParagraphs;
        _serial++;
        _passKept.Clear();
        int version = fonts?.Catalog.Version ?? 0;
        // A box in a vertical writing mode is laid out through a view of its style that only lasts for the layout.
        if (!_keepPrepared || fonts is null || !ReferenceEquals(_keptBoxes, boxes) || _keptEpoch != boxes.Epoch || !ReferenceEquals(_keptFonts, fonts) || _keptFontVersion != version
            || boxes.Styled.Styles.HasVertical)
        {
            Forget();
        }
        else if (_lines is not null && _lines.Count > (2 * _linesBase) + 4096)
        {
            GatherLines(boxes);
        }

        if (_keptBoxes is null)
        {
            _firstSerial = _serial;
        }

        _keptBoxes = boxes;
        _keptFonts = fonts;
        _keptEpoch = boxes.Epoch;
        _keptFontVersion = version;
    }

    internal void EndLayout()
    {
        _keepPrepared = false;
        foreach (InlineWorker? worker in _workers)
        {
            if (worker is not null)
            {
                worker.Prepared = null;
                worker.Lines = null;
                worker.Owner = null;
            }
        }

        if (_keptFonts is null)
        {
            Forget();
        }
        else if (_linesBase == 0 && _lines is not null)
        {
            _linesBase = _lines.Count;
        }
    }

    // Lines of paragraphs that changed or were placed at other widths stay behind in the tree: the ones still in use move to a new one, and
    // paragraphs whose boxes changed, or left the tree, are dropped.
    private void GatherLines(BoxTree boxes)
    {
        var gathered = new FragmentTree(boxes);
        Fragment root = default;
        foreach ((int box, InlineWorker.PreparedParagraph p) in _prepared!)
        {
            if (p.Stamp != boxes.DirtyStampOf(box))
            {
                _prepared.Remove(box);
            }
            else if (p.Copy >= 0)
            {
                if (root.IsNull)
                {
                    root = gathered.AddBox(default, boxes.Make(box), default);
                }

                int at = gathered.AddBox(root, boxes.Make(box), default).Index;
                gathered.CopyDescendants(_lines!, p.Copy, at);
                p.Copy = at;
            }
        }

        _lines = gathered;
        _linesBase = gathered.Count;
    }

    // As the block layout does (BlockLayoutEngine.AcceptFontVersion): the caller marks every box that can show the change of faces, so what is kept
    // for the other boxes holds.
    internal void AcceptFontVersion(int before, int now)
    {
        if (_keptFontVersion == before)
        {
            _keptFontVersion = now;
        }
    }

    private void Forget()
    {
        _prepared = null;
        _lines = null;
        _linesBase = 0;
        _keptBoxes = null;
        _keptFonts = null;
    }

    private InlineWorker Worker(BoxTree? boxes)
    {
        InlineWorker worker = _workers[_depth] ??= new InlineWorker();
        worker.Prepared = _keepPrepared ? _prepared ??= [] : null;
        worker.Serial = _serial;
        worker.Owner = this;
        worker.Lines = _keepPrepared && boxes is not null ? (_lines?.Boxes == boxes ? _lines : _lines = new FragmentTree(boxes)) : null;
        return worker;
    }

    /// <inheritdoc />
    public void SetHost(IAtomicInlineHost host)
    {
        ArgumentNullException.ThrowIfNull(host);
        _host = host;
    }

    /// <inheritdoc />
    public InlineLayoutResult Layout(in InlineLayoutRequest request, FragmentTree output, Fragment parent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(output);
        if (_depth >= MaxDepth)
        {
            return new InlineLayoutResult(0, 0, double.NaN, double.NaN);
        }

        InlineWorker worker = Worker(request.Container.Tree);
        _depth++;
        try
        {
            return worker.Layout(in request, output, parent, _host, cancellationToken);
        }
        finally
        {
            _depth--;
        }
    }

    /// <inheritdoc />
    public void Measure(Box container, IFontProvider fonts, out double minContent, out double maxContent)
    {
        minContent = 0;
        maxContent = 0;
        MeasuredTextOnly = false;
        if (container.IsNull || fonts is null || _depth >= MaxDepth)
        {
            return;
        }

        InlineWorker worker = Worker(container.Tree);
        _depth++;
        try
        {
            worker.Measure(container, fonts, _host, out minContent, out maxContent);
            MeasuredTextOnly = worker.TextOnly;
        }
        finally
        {
            _depth--;
        }
    }
}

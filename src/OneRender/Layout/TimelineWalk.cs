using OneRender.Style;
using OneRender.Tree;

namespace OneRender.Layout;

/// <summary>
/// What progress timelines read along a fragment's ancestors: the scroll container that holds it, its place in that container's content and
/// the sticky box that moves it. Each fragment is worked out once a frame from its parent's answer, so a frame costs as much as there are
/// boxes, however deep they nest and however many timelines follow them.
/// </summary>
internal sealed class TimelineWalk
{
    /// <summary>
    /// The nesting depth, added over all sticky subjects, that one frame searches. A sticky subject's ranges are found by moving it many
    /// times, each as costly as it is deep; the timelines past the limit are inactive.
    /// </summary>
    internal const int StickyBudget = 20_000;

    internal readonly record struct Step(int Scroller, double X, double Y, int Sticky, int InsetsOf, int Depth);

    private FragmentTree? _tree;
    private int _version;
    private int _stamp = 1;
    private int[] _marks = [];
    private Step[] _steps = [];
    private readonly List<int> _path = [];
    private readonly Dictionary<int, int> _inlines = new();
    private readonly List<int> _inlinePath = [];
    private int _viewportSource;
    private int _stickyLeft = StickyBudget;

    /// <summary>Starts a frame: everything is read again.</summary>
    public void Restart()
    {
        _tree = null;
        _stickyLeft = StickyBudget;
    }

    /// <summary>Takes the depth of one sticky search off the frame's limit; false when the limit is used up.</summary>
    public bool TrySticky(int depth)
    {
        if (depth > _stickyLeft)
        {
            return false;
        }

        _stickyLeft -= depth;
        return true;
    }

    /// <summary>The box whose overflow the viewport takes.</summary>
    public int ViewportSource(FragmentTree tree)
    {
        Keep(tree);
        return _viewportSource;
    }

    public Step Of(Fragment fragment, FragmentTree tree)
    {
        Keep(tree);
        _path.Clear();
        for (Fragment up = fragment; _marks[up.Index] != _stamp; up = HolderOf(up))
        {
            _path.Add(up.Index);
            if (up.Index == 0 || up.Parent.IsNull)
            {
                break;
            }
        }

        for (int i = _path.Count - 1; i >= 0; i--)
        {
            int at = _path[i];
            _steps[at] = Read(tree.Make(at));
            _marks[at] = _stamp;
        }

        return _steps[fragment.Index];
    }

    private void Keep(FragmentTree tree)
    {
        if (ReferenceEquals(_tree, tree) && _version == tree.Version)
        {
            return;
        }

        _tree = tree;
        _version = tree.Version;
        _inlines.Clear();
        if (_marks.Length < tree.Count)
        {
            int size = Math.Max(tree.Count, _marks.Length * 2);
            _marks = new int[size];
            _steps = new Step[size];
        }

        if (++_stamp == int.MaxValue)
        {
            Array.Clear(_marks);
            _stamp = 1;
        }

        ViewportOverflow.Resolve(tree.Boxes, out _, out _, out _viewportSource);
    }

    // The box a fragment scrolls with: its containing block where it is out of flow, which leaves the scroll containers between them
    // behind (CSS Position 3 section 2.1), else its parent.
    private Fragment HolderOf(Fragment f)
    {
        Fragment p = f.Parent;
        if (f.Index == 0 || p.IsNull || f.Kind != FragmentKind.Box || f.Box.Values.Position is not (PositionKind.Absolute or PositionKind.Fixed))
        {
            return p;
        }

        int holder = AnchorScroll.ContainingBlockOf(_tree!, f.Index, f.Box.Values.Position);
        // A box the initial containing block holds is taken to scroll with the document.
        return _tree!.Make(holder < 0 ? 0 : holder);
    }

    private Step Read(Fragment f)
    {
        var box = f.BorderBox;
        double x = box.X, y = box.Y;
        Fragment p = f.Parent;
        if (f.Index == 0 || p.IsNull)
        {
            return new Step(-1, x, y, -1, -1, 1);
        }

        // Positions are against the parent: the boxes passed over on the way to the holder add theirs.
        for (Fragment holder = HolderOf(f); p.Index != holder.Index && !p.Parent.IsNull; p = p.Parent)
        {
            x += p.BorderBox.X;
            y += p.BorderBox.Y;
        }

        Step above = _steps[p.Index];
        (int sticky, int insetsOf) = StickyAt(f);
        if (p.Index != 0 && p.Kind == FragmentKind.Box && ScrollsItsContent(p.Box, _viewportSource))
        {
            return new Step(p.Index, x, y, sticky, insetsOf, above.Depth + 1);
        }

        if (sticky < 0)
        {
            (sticky, insetsOf) = (above.Sticky, above.InsetsOf);
        }

        return new Step(above.Scroller, x + above.X, y + above.Y, sticky, insetsOf, above.Depth + 1);
    }

    // Whether a box scrolls: the viewport takes the overflow of the root or body (CSS Overflow 3 section 3.3).
    internal static bool ScrollsItsContent(Box box, int viewportSource)
    {
        if (box.IsNull || box.Index == viewportSource || box.Kind == BoxKind.Inline)
        {
            return false;
        }

        ref readonly ComputedValues v = ref box.Values;
        return v.OverflowX is not (OverflowKind.Visible or OverflowKind.Clip) || v.OverflowY is not (OverflowKind.Visible or OverflowKind.Clip);
    }

    // The sticky box this fragment is, or that the inline boxes around it are: the fragment and the styled node with the insets.
    private (int Fragment, int InsetsOf) StickyAt(Fragment f)
    {
        if (f.Kind != FragmentKind.Box)
        {
            return (-1, -1);
        }

        if (f.Box.Values.Position == PositionKind.Sticky)
        {
            return (f.Index, -1);
        }

        BoxTree boxes = _tree!.Boxes;
        int node = boxes.NodeIndexOf(f.Box.Index);
        int around = node < 0 ? -1 : StickyInline(boxes.Styled, boxes.Styled.ParentOf(node));
        return around < 0 ? (-1, -1) : (f.Index, around);
    }

    // The nearest sticky one of a node and the nodes around it, as far as they are inline.
    private int StickyInline(StyledTree styled, int node)
    {
        int found = -1;
        _inlinePath.Clear();
        for (int n = node; n >= 0 && styled.Styles[styled.StyleOf(n)].Display == DisplayType.Inline; n = styled.ParentOf(n))
        {
            if (_inlines.TryGetValue(n, out int known))
            {
                found = known;
                break;
            }

            _inlinePath.Add(n);
            if (styled.Styles[styled.StyleOf(n)].Position == PositionKind.Sticky)
            {
                found = n;
                break;
            }
        }

        foreach (int n in _inlinePath)
        {
            _inlines[n] = found;
        }

        return found;
    }
}

using OneRender.Layout;
using OneRender.Style;
using OneRender.Tree;
using RecursiveAI.OneHtml;

namespace OneRender.Interaction;

// CSS Contain 2 §4.3: which content-visibility: auto elements are relevant to the user. One is when it is near the viewport, holds the focused
// element or selected content, or is or holds an element in the top layer; the others skip their contents. Proximity is judged when an element is
// first seen and then once a frame (the HTML rendering steps); selection, the top layer and focus gained take effect with the change that made
// them, focus lost at the next frame.
public sealed partial class InteractivePage
{
    // The margin around the viewport within which a box counts as near it, as a share of the viewport on each side (§4.3 suggests 50%).
    private const double ProximityMargin = 0.5;

    private readonly record struct RelevanceStamp(
        FragmentTree? Fragments, int Layout, int Scrolled, Node Focus, Node Anchor, int AnchorOffset, Node Extent, int ExtentOffset)
    {
        // Compared before every query, so written out: the generated one goes through a comparer for each field.
        public bool Equals(RelevanceStamp o) =>
            Layout == o.Layout && Scrolled == o.Scrolled && ReferenceEquals(Fragments, o.Fragments) && AnchorOffset == o.AnchorOffset
                && ExtentOffset == o.ExtentOffset && Focus == o.Focus && Anchor == o.Anchor && Extent == o.Extent;

        public override int GetHashCode() => System.HashCode.Combine(Layout, Scrolled, AnchorOffset, ExtentOffset);
    }

    private RelevanceStamp _relevanceSeen, _proximitySeen;
    private bool _settlingRelevance;
    private readonly List<int> _autoBoxes = [];
    private readonly HashSet<int> _autoNodes = [];
    private readonly Dictionary<int, Relevance> _reasons = [];
    private readonly List<int> _relevanceChanged = [];
    private readonly Dictionary<string, int> _anchorUsers = new(System.StringComparer.Ordinal);
    private readonly List<int> _anchorNamed = [];
    private ContentVisibilityAutoStateChangeEvent? _relevanceEvent;

    private RelevanceStamp StampRelevance() => new(
        _page.Fragments, _page.Fragments.Version, _page.Scroll.Version, _focused, _selAnchor, _selAnchorOffset, _selFocus, _selFocusOffset);

    // Brings the relevance of auto elements up to date and lays the page out again when one started or stopped skipping. With nothing moved since
    // the last time, or no such element on the page, it allocates nothing.
    private InputOutcome SettleRelevance(bool frame, CancellationToken ct)
    {
        // No style has ever been content-visibility: auto and nothing is remembered of one: there is nothing to judge.
        if (_disposed || _settlingRelevance || (!_page.Styled.Styles.HasAutoVisibility && !_page.Scroll.Remembered.HasRelevance))
        {
            return InputOutcome.None;
        }

        RelevanceStamp at = StampRelevance();
        if (at == (frame ? _proximitySeen : _relevanceSeen))
        {
            return InputOutcome.None;
        }

        _settlingRelevance = true;
        try
        {
            bool changed = UpdateRelevance(frame, ct);
            _relevanceSeen = StampRelevance();
            if (frame)
            {
                _proximitySeen = _relevanceSeen;
            }

            return changed ? InputOutcome.Relaid : InputOutcome.None;
        }
        finally
        {
            _settlingRelevance = false;
        }
    }

    private bool UpdateRelevance(bool frame, CancellationToken ct)
    {
        BoxTree boxes = _page.Boxes;
        RememberedSizes kept = _page.Scroll.Remembered;
        _autoBoxes.Clear();
        _autoNodes.Clear();
        _reasons.Clear();
        for (int i = 0; i < boxes.Count; i++)
        {
            Box box = boxes.Make(i);
            ref readonly ComputedValues v = ref box.Values;
            if (v.ContentVisibility != ContentVisibilityKind.Auto && v.TopLayerOrder == 0)
            {
                continue;
            }

            StyledNode node = box.Node;
            if (node.IsNull || box.IsAnonymous || boxes.PrincipalBox(node).Index != i)
            {
                continue;
            }

            if (v.TopLayerOrder != 0)
            {
                AddReason(node, Relevance.TopLayer);
            }

            int element = boxes.Styled.SourceIndexOf(node.Index);
            if (element >= 0 && v.ContentVisibility == ContentVisibilityKind.Auto
                // A replaced element is display: inline too and is contained all the same (CSS Containment 2 §4).
                && (v.ContainmentApplies || box.Kind == BoxKind.Replaced || node.Replaced == ReplacedKind.Svg))
            {
                _autoBoxes.Add(i);
                _autoNodes.Add(element);
            }
        }

        kept.KeepRelevance(_autoNodes);
        if (_autoBoxes.Count == 0)
        {
            return false;
        }

        if (!_focused.IsNull)
        {
            StyledNode focused = _page.Styled.FindBySource(_focused.Index);
            if (!focused.IsNull)
            {
                AddReason(focused, Relevance.Focused);
            }
        }

        AddSelectionReasons();
        AddAnchorReasons();
        LayoutQueries queries = _queries;
        Rect view = queries.ViewportRect();
        double dx = view.Width * ProximityMargin, dy = view.Height * ProximityMargin;
        var near = new Rect(view.X - dx, view.Y - dy, view.Width + 2 * dx, view.Height + 2 * dy);
        _relevanceChanged.Clear();
        foreach (int i in _autoBoxes)
        {
            Box box = boxes.Make(i);
            StyledNode node = box.Node;
            int element = boxes.Styled.SourceIndexOf(node.Index);
            bool determined = kept.TryGetRelevance(element, out Relevance old);
            Relevance next = _reasons.GetValueOrDefault(element);
            if (frame || !determined)
            {
                Rect r = queries.GetBoundingClientRect(node);
                if (r.X <= near.Right && r.Right >= near.X && r.Y <= near.Bottom && r.Bottom >= near.Y)
                {
                    next |= Relevance.Near;
                }
            }
            else
            {
                next |= old & (Relevance.Near | Relevance.Focused);
            }

            // A skipped element's descendants are no target anchor elements, so a reference to one made while it skips does not wake it.
            if (determined && old == Relevance.None)
            {
                next &= ~Relevance.Anchoring;
            }

            kept.SetRelevance(element, next);
            bool skipped = next == Relevance.None;
            if (!determined || skipped != (old == Relevance.None))
            {
                kept.QueueStateChange(element, skipped);
            }

            if (skipped != box.Values.AutoSkipped)
            {
                _relevanceChanged.Add(node.Index);
            }
        }

        if (_relevanceChanged.Count == 0)
        {
            return false;
        }

        if (!_page.TryRestyleRelevance(_relevanceChanged, _motionNow, ct))
        {
            _page = Rebuilt(_page, CurrentView(), "content-visibility relevance", ct);
            _queries = new LayoutQueries(_page, _hits = NewHitTester(_page), this);
        }
        else
        {
            _hits.Invalidate();
        }

        return true;
    }

    // The element and everything it is inside of, in the flat tree. What an element already has was given to those around it too.
    private void AddReason(StyledNode node, Relevance reason)
    {
        for (StyledNode a = node; !a.IsNull; a = a.Parent)
        {
            int source = _page.Styled.SourceIndexOf(a.Index);
            if (source < 0)
            {
                continue;
            }

            _reasons.TryGetValue(source, out Relevance had);
            if ((had & reason) != 0)
            {
                return;
            }

            _reasons[source] = had | reason;
        }
    }

    // Anchor Positioning 1, anchor relevance: an element that holds an anchor which a positioned box outside it refers to does not skip, so
    // the box keeps what it is anchored to.
    private void AddAnchorReasons()
    {
        BoxTree boxes = _page.Boxes;
        _anchorUsers.Clear();
        _anchorNamed.Clear();
        for (int i = 0; i < boxes.Count; i++)
        {
            Box box = boxes.Make(i);
            AnchorStyle? anchoring = box.Values.AnchorData;
            if (anchoring is null || box.Node.IsNull)
            {
                continue;
            }

            if (anchoring.Names is not null)
            {
                _anchorNamed.Add(i);
            }

            if (box.Values.Position is PositionKind.Absolute or PositionKind.Fixed)
            {
                if (anchoring.AnchorKind == 3 && anchoring.AnchorName is { } name)
                {
                    _anchorUsers.TryAdd(name, i);
                }

                if (anchoring.Exprs is { } exprs)
                {
                    foreach (AnchorExpr? expr in exprs)
                    {
                        AddAnchorUses(expr, i, depth: 0);
                    }
                }
            }
        }

        if (_anchorUsers.Count == 0)
        {
            return;
        }

        foreach (int i in _anchorNamed)
        {
            Box box = boxes.Make(i);
            foreach (string name in box.Values.AnchorData!.Names!)
            {
                if (!_anchorUsers.TryGetValue(name, out int user))
                {
                    continue;
                }

                // Only what the anchor is inside and the box that uses it is not: a box never keeps its own surroundings from skipping.
                for (StyledNode a = box.Node; !a.IsNull && !IsAncestorOrSelf(a, boxes.Make(user).Node); a = a.Parent)
                {
                    int source = _page.Styled.SourceIndexOf(a.Index);
                    if (source >= 0)
                    {
                        _reasons[source] = _reasons.GetValueOrDefault(source) | Relevance.Anchoring;
                    }
                }
            }
        }
    }

    private static bool IsAncestorOrSelf(StyledNode ancestor, StyledNode node)
    {
        for (StyledNode n = node; !n.IsNull; n = n.Parent)
        {
            if (n.Index == ancestor.Index)
            {
                return true;
            }
        }

        return false;
    }

    // The walk is bounded by AnchorExpr.MaxNodes; the depth guard matches the evaluator's.
    private void AddAnchorUses(AnchorExpr? expr, int user, int depth)
    {
        if (expr is null || depth > 64)
        {
            return;
        }

        if (expr.Name is { } name)
        {
            _anchorUsers.TryAdd(name, user);
        }

        foreach (AnchorExpr arg in expr.Args)
        {
            AddAnchorUses(arg, user, depth + 1);
        }

        AddAnchorUses(expr.Fallback, user, depth + 1);
    }

    private void AddSelected(int source)
    {
        _reasons.TryGetValue(source, out Relevance had);
        _reasons[source] = had | Relevance.Selected;
    }

    // An element is selected in part when a boundary of the selection is inside it, or when it lies between the two. One walk from the start
    // of the selection to its end finds the second kind.
    private void AddSelectionReasons()
    {
        if (_selAnchor.IsNull || !ReferenceEquals(_selAnchor.Document, _page.Document))
        {
            return;
        }

        bool backward = ComparePoints(_selFocus, _selFocusOffset, _selAnchor, _selAnchorOffset) < 0;
        (Node start, int startOffset) = backward ? (_selFocus, _selFocusOffset) : (_selAnchor, _selAnchorOffset);
        (Node end, int endOffset) = backward ? (_selAnchor, _selAnchorOffset) : (_selFocus, _selFocusOffset);
        for (Node n = start; !n.IsNull; n = n.Parent)
        {
            AddSelected(n.Index);
        }

        for (Node n = end; !n.IsNull; n = n.Parent)
        {
            AddSelected(n.Index);
        }

        if (start.Equals(end) && startOffset == endOffset)
        {
            return;
        }

        Node first = start.IsElement ? ChildOrAfter(start, startOffset) : start;
        Node past = end.IsElement ? ChildOrAfter(end, endOffset) : After(end);
        for (Node n = first; !n.IsNull && !n.Equals(past); n = n.FirstChild.IsNull ? After(n) : n.FirstChild)
        {
            AddSelected(n.Index);
        }
    }

    private static Node ChildOrAfter(Node parent, int offset)
    {
        Node c = parent.FirstChild;
        for (int i = 0; i < offset && !c.IsNull; i++)
        {
            c = c.NextSibling;
        }

        return c.IsNull ? After(parent) : c;
    }

    // The node that follows a whole subtree in tree order.
    private static Node After(Node node)
    {
        for (Node n = node; !n.IsNull; n = n.Parent)
        {
            if (!n.NextSibling.IsNull)
            {
                return n.NextSibling;
            }
        }

        return default;
    }

    // Scrolling something into view needs the skipped auto elements around it laid out first: they count as near until the next frame looks.
    private void RevealSkipped(Node element)
    {
        RememberedSizes kept = _page.Scroll.Remembered;
        StyledNode s = _page.Styled.FindBySource(element.Index);
        _relevanceChanged.Clear();
        for (StyledNode a = s.IsNull ? default : s.Parent; !a.IsNull; a = a.Parent)
        {
            if (a.Values.AutoSkipped)
            {
                int source = _page.Styled.SourceIndexOf(a.Index);
                kept.SetRelevance(source, Relevance.Near);
                kept.QueueStateChange(source, false);
                _relevanceChanged.Add(a.Index);
            }
        }

        if (_relevanceChanged.Count == 0)
        {
            return;
        }

        if (!_page.TryRestyleRelevance(_relevanceChanged, _motionNow, default))
        {
            _page = Rebuilt(_page, CurrentView(), "content-visibility relevance", default);
            _queries = new LayoutQueries(_page, _hits = NewHitTester(_page), this);
        }
        else
        {
            _hits.Invalidate();
        }

        _carriedOutcome |= InputOutcome.Relaid;
    }

    // Whether the element is inside content-visibility: hidden, which nothing scrolls to.
    private bool IsInHiddenContents(Node element)
    {
        StyledNode s = _page.Styled.FindBySource(element.Index);
        for (StyledNode a = s.IsNull ? default : s.Parent; !a.IsNull; a = a.Parent)
        {
            if (a.Values.SkipsContents)
            {
                return true;
            }
        }

        return false;
    }

    private void DispatchRelevanceEvents()
    {
        RememberedSizes kept = _page.Scroll.Remembered;
        // Only what is waiting now: what a listener changes is told at the next frame.
        for (int n = kept.PendingStateChanges; n > 0 && kept.TryTakeStateChange(out int source, out bool skipped); n--)
        {
            Node target = _page.Document.GetNode(source);
            if (target.IsNull)
            {
                continue;
            }

            ContentVisibilityAutoStateChangeEvent e = _relevanceEvent is { IsDispatching: false } free ? free : new ContentVisibilityAutoStateChangeEvent();
            _relevanceEvent ??= e;
            e.Reset(ContentVisibilityAutoStateChangeEvent.TypeName, false, false, _lastTime);
            e.Skipped = skipped;
            _events.Dispatch(e, TargetOf(target));
        }
    }
}

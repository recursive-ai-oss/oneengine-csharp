using OneRender.Layout;
using OneRender.Style;
using OneRender.Tree;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Css;

namespace OneRender.Interaction;

// What activating or focusing a scroll marker does (CSS Overflow 5 sections 3.1.6, 3.1.8 and 3.1.9). A pressed marker has the focus, held by
// its container. In tabs mode arrow keys move between the markers of its group and the focus follows the current marker; in links mode
// sequential navigation goes on from the marker's element.
public sealed partial class InteractivePage
{
    private bool IsTabsMode(Node container)
    {
        StyledNode sn = container.IsNull ? default : _page.Styled.FindBySource(container.Index);
        return !sn.IsNull && (sn.Values.Ext.ScrollMarkerGroup & 4) != 0;
    }

    // The marker under a point, with its element, the container of its group and its key.
    private bool TryPressedMarker(in PointerInput p, out Node owner, out Node container, out long key)
    {
        owner = container = default;
        key = -1;
        StyledTree st = _page.Styled;
        if (ScrollPartAt(p.X, p.Y) is not (var part and >= 0) || (StyledNodeKind)st.KindOf(part) != StyledNodeKind.ScrollMarker)
        {
            return false;
        }

        int ownerSource = st.PartOwnerOf(part), groupOwner = st.PartOwnerOf(st.ParentOf(part));
        if (ownerSource < 0 || groupOwner < 0)
        {
            return false;
        }

        owner = _page.Document.GetNode(ownerSource);
        container = _page.Document.GetNode(groupOwner);
        key = PartKey(part);
        return true;
    }

    // The container is focused already; the focus is on this marker of it.
    private void FocusMarker(long key, bool visible)
    {
        if (_focused.IsNull || (_focusPart == key && _focusVisible == visible))
        {
            return;
        }

        _focusPart = key;
        _focusVisible = visible;
        _controlsVersion = -1;
        MarkDirty();
    }

    private void MarkerActivated(long key, Node container, Node owner, bool tabs, bool byArrowKey)
    {
        container = Renode(container);
        owner = Renode(owner);
        if (tabs || _pressedMarker == key)
        {
            bool visible = byArrowKey || (_focusPart == key && _focusVisible);
            SetFocus(container, byArrowKey ? FocusReason.Keyboard : FocusReason.PointingDevice, scroll: false);
            FocusMarker(key, visible);
            _pressedMarker = tabs ? -1 : key;
            return;
        }

        // The root's marker does not take the focus. A marker the keyboard activates keeps it, as in the reference browser.
        if (_focusPart < 0)
        {
            _navigationStart = _scrollStart = Renode(owner);
        }
    }

    // The key of a links-mode marker that has the focus from a press, or -1. Tab goes on from its element, not to the group's next stop.
    private long _pressedMarker = -1;

    // Sequential navigation from a pressed links-mode marker starts at its element, or at the first element of its column, and can stop there
    // (CSS Overflow 5 section 3.1.9).
    private bool TryPressedMarkerTab(bool forward, CancellationToken cancellationToken, out InputOutcome outcome)
    {
        outcome = InputOutcome.None;
        if (_pressedMarker < 0 || _pressedMarker != _focusPart || FocusedPartNode() is not (var part and >= 0))
        {
            return false;
        }

        StyledTree st = _page.Styled;
        int owner = st.PartOwnerOf(part), column = st.ColumnIndexOf(part);
        _pressedMarker = -1;
        if (owner < 0)
        {
            return false;
        }

        Node start = _page.Document.GetNode(owner);
        if (column >= 0)
        {
            start = FirstElementInColumn(start, column);
        }

        // Forwards from the node before it in tree order, so that the element itself is the first candidate.
        outcome = MoveFocusFrom(forward ? Before(start) : start, forward, cancellationToken);
        return true;
    }

    private static Node Before(Node node)
    {
        Node previous = node.PreviousSibling;
        if (previous.IsNull)
        {
            return node.Parent;
        }

        while (!previous.LastChild.IsNull)
        {
            previous = previous.LastChild;
        }

        return previous;
    }

    // The first element of a multicol container, in tree order, whose box starts in the column; else the first that starts in a later one.
    private Node FirstElementInColumn(Node multicol, int column)
    {
        List<Fragment> columns = _page.ColumnFragmentsOf(multicol.Index);
        StyledNode sn = _page.Styled.FindBySource(multicol.Index);
        if (column >= columns.Count || sn.IsNull)
        {
            return multicol;
        }

        ComputedValues v = sn.Values;
        bool vertical = v.WritingMode != WritingModeKind.HorizontalTb, rtl = v.Direction == DirectionKind.Rtl;
        var ports = new Rect[columns.Count];
        for (int i = 0; i < ports.Length; i++)
        {
            ports[i] = _hits.ToViewport(columns[i], _hits.AbsoluteBox(columns[i].Index));
        }

        Span<Rect> first = stackalloc Rect[1];
        Node later = default;
        for (Node n = After(multicol, multicol); !n.IsNull; n = After(n, multicol))
        {
            if (!n.IsElement || _queries.GetClientRects(n, first) == 0)
            {
                continue;
            }

            // Just inside the corner the box starts at.
            double x = rtl && !vertical ? first[0].Right - 0.5 : first[0].X + 0.5;
            double y = rtl && vertical ? first[0].Bottom - 0.5 : first[0].Y + 0.5;
            int at = Array.FindIndex(ports, p => x >= p.X && x < p.Right && y >= p.Y && y < p.Bottom);
            if (at == column)
            {
                return n;
            }

            if (later.IsNull && at > column)
            {
                later = n;
            }
        }

        return later.IsNull ? multicol : later;
    }

    private static Node After(Node node, Node root)
    {
        if (!node.FirstChild.IsNull)
        {
            return node.FirstChild;
        }

        for (; !node.IsNull && !node.Equals(root); node = node.Parent)
        {
            if (!node.NextSibling.IsNull)
            {
                return node.NextSibling;
            }
        }

        return default;
    }

    // The marker of each group last brought into the group's view, by the group's key.
    private Dictionary<long, long>? _shownMarkers;

    // CSS Overflow 5 section 3.1.8: a marker group that scrolls is scrolled to show its current marker when another becomes current, aligned
    // as the marker's scroll-snap-align says, else by the least distance.
    private bool ShowCurrentMarkers()
    {
        if (_appliedCurrent.Length == 0 && _page.Scroll.Columns.Current.Count == 0)
        {
            return false;
        }

        bool moved = false;
        StyledTree st = _page.Styled;
        foreach ((int part, int _) in st.ScrollParts)
        {
            if (part >= st.Count || st.IsFreeSlot(part) || (StyledNodeKind)st.KindOf(part) != StyledNodeKind.ScrollMarkerGroup)
            {
                continue;
            }

            if (TabStopMarker(part) is not (var marker and >= 0))
            {
                continue;
            }

            long group = PartKey(part), key = PartKey(marker);
            _shownMarkers ??= [];
            if (_shownMarkers.TryGetValue(group, out long shown) && shown == key)
            {
                continue;
            }

            Fragment frame = _page.Fragments.FragmentOf(_page.Boxes.PrincipalBox(st.Make(part)));
            Fragment item = _page.Fragments.FragmentOf(_page.Boxes.PrincipalBox(st.Make(marker)));
            if (frame.IsNull || item.IsNull)
            {
                continue;
            }

            _shownMarkers[group] = key;
            moved |= _hits.IsScrollContainer(frame.Index) && ShowMarker(frame.Index, item, st.Make(marker).Values, _page.Document.GetNode(st.PartOwnerOf(part)));
        }

        return moved;
    }

    private bool ShowMarker(int frame, Fragment item, in ComputedValues marker, Node owner)
    {
        Rect to = _hits.ToViewport(item, _hits.AbsoluteBox(item.Index));
        Rect port = _queries.ScrollportOf(frame);
        BoxScrollState(false, frame, out double x, out double y, out _);
        ScrollLogicalPosition alongX = ScrollLogicalPosition.Nearest, alongY = ScrollLogicalPosition.Nearest;
        bool vertical = marker.WritingMode != WritingModeKind.HorizontalTb;
        alongX = FromAlign(vertical ? marker.ScrollSnapAlignBlock : marker.ScrollSnapAlignInline, alongX);
        alongY = FromAlign(vertical ? marker.ScrollSnapAlignInline : marker.ScrollSnapAlignBlock, alongY);
        double left = x + AlignDelta(to.X, to.Right, port.X, port.Right, alongX), top = y + AlignDelta(to.Y, to.Bottom, port.Y, port.Bottom, alongY);
        ScrollBoxTo(false, frame, left, top, true, true, ScrollBehavior.Instant, snap: true, out _, out _);
        BoxScrollState(false, frame, out double nowX, out double nowY, out _);
        if (nowX == x && nowY == y)
        {
            return false;
        }

        // The group's scroll events are its element's, and come a rendering update after those of the scroll that made the marker current.
        if (DeferScrollEvents && !owner.IsNull && _pendingScroll.Count <= MaxPendingScrollEvents - 2)
        {
            _pendingScroll.Add(new PendingScrollEvent(owner, ScrollEventKind.Scroll, _scrollBatch + 1));
            _pendingScroll.Add(new PendingScrollEvent(owner, ScrollEventKind.ScrollEnd, _scrollBatch + 1));
        }

        return true;
    }

    // The marker of a group that Tab stops at in tabs mode: the current one, else the first.
    private int TabStopMarker(int group)
    {
        StyledTree st = _page.Styled;
        int first = -1;
        for (int m = st.FirstChildOf(group); m >= 0; m = st.NextSiblingOf(m))
        {
            if ((StyledNodeKind)st.KindOf(m) != StyledNodeKind.ScrollMarker)
            {
                continue;
            }

            if (st.ColumnIndexOf(m) is var column and >= 0 ? _page.Scroll.Columns.CurrentOf(st.PartOwnerOf(m)) == column : Array.IndexOf(_appliedCurrent, st.PartOwnerOf(m)) >= 0)
            {
                return m;
            }

            first = first < 0 ? m : first;
        }

        return first;
    }

    // CSS Overflow 5 section 3.1.8: when the focus was on the group's current marker and another becomes current, the focus goes with it.
    private void MoveFocusToCurrentMarker(int group, int target)
    {
        if (FocusedPartNode() is not (var focused and >= 0) || (StyledNodeKind)_page.Styled.KindOf(focused) != StyledNodeKind.ScrollMarker)
        {
            return;
        }

        StyledTree st = _page.Styled;
        int was = st.PartOwnerOf(focused);
        if (st.ParentOf(focused) != group || st.ColumnIndexOf(focused) >= 0 || was == target || Array.IndexOf(_appliedCurrent, was) < 0)
        {
            return;
        }

        for (int m = st.FirstChildOf(group); m >= 0; m = st.NextSiblingOf(m))
        {
            if ((StyledNodeKind)st.KindOf(m) == StyledNodeKind.ScrollMarker && st.ColumnIndexOf(m) < 0 && st.PartOwnerOf(m) == target)
            {
                if (_pressedMarker == _focusPart)
                {
                    _pressedMarker = PartKey(m);
                }

                _focusPart = PartKey(m);
                MarkDirty();
                return;
            }
        }
    }

    // An arrow key on a focused marker in tabs mode moves to the next or previous marker of the group, around its ends, and activates it. Which
    // arrows go forward follows the container's writing mode and direction, as the names of the scroll buttons do.
    private bool TryMarkerArrow(string key, out InputOutcome outcome)
    {
        outcome = InputOutcome.None;
        PseudoElementKind arrow;
        switch (key)
        {
            case "ArrowUp":
                arrow = PseudoElementKind.ScrollButtonUp;
                break;
            case "ArrowDown":
                arrow = PseudoElementKind.ScrollButtonDown;
                break;
            case "ArrowLeft":
                arrow = PseudoElementKind.ScrollButtonLeft;
                break;
            case "ArrowRight":
                arrow = PseudoElementKind.ScrollButtonRight;
                break;
            default:
                return false;
        }

        StyledTree st = _page.Styled;
        if (FocusedPartNode() is not (var part and >= 0) || (StyledNodeKind)st.KindOf(part) != StyledNodeKind.ScrollMarker || !IsTabsMode(_focused))
        {
            return false;
        }

        bool forward = arrow == PhysicalDirection(_focused, PseudoElementKind.ScrollButtonInlineEnd)
            || arrow == PhysicalDirection(_focused, PseudoElementKind.ScrollButtonBlockEnd);
        var markers = new List<int>();
        for (int m = st.FirstChildOf(st.ParentOf(part)); m >= 0; m = st.NextSiblingOf(m))
        {
            if ((StyledNodeKind)st.KindOf(m) == StyledNodeKind.ScrollMarker)
            {
                markers.Add(m);
            }
        }

        int at = markers.IndexOf(part);
        int next = markers[(at + (forward ? 1 : markers.Count - 1)) % markers.Count];
        outcome = InputOutcome.FocusChanged;
        if (ActivateScrollPart(next, byArrowKey: true))
        {
            outcome |= InputOutcome.Scrolled;
        }

        return true;
    }
}

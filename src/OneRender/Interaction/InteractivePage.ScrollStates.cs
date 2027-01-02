using System.Collections.Generic;
using System.Threading;
using OneRender.Layout;
using OneRender.Style;
using OneRender.Tree;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;

namespace OneRender.Interaction;

// CSS Conditional 5 section 6.3: what scroll-state() queries ask of a container. The state is a snapshot taken at each rendering update, so a
// style flush between two updates answers from the last one.
public sealed partial class InteractivePage
{
    // The direction of the last relative scroll of each scrolling box, by the element's lasting key (0 is the viewport).
    private readonly Dictionary<ulong, ContainerScroll> _scrolled = [];

    // The containers a snapshot has covered.
    private readonly HashSet<ulong> _snapshotted = [];

    // A container no snapshot has seen takes its state at the first layout that has it, so a script that asks before the next rendering
    // update is answered for the page as it stands.
    private void SnapshotNewScrollContainers(CancellationToken ct)
    {
        if (_page.ScrollStateContainerCount == 0 || _page.Styled.SourceDocument is not { } document)
        {
            return;
        }

        for (int k = 0; k < _page.MeasuredContainerCount; k++)
        {
            int node = _page.MeasuredContainer(k).Node;
            if (_page.Styled.Styles[_page.Styled.StyleOf(node)].Ext.ScrollStateContainer
                && !_snapshotted.Contains(ElementKey(document.GetNode(_page.Styled.SourceIndexOf(node)))))
            {
                UpdateScrollStates(ct);
                return;
            }
        }
    }

    private void NoteRelativeScroll(int fragment, double dx, double dy)
    {
        if ((dx == 0 && dy == 0) || !_page.MayHaveContainers || ScrollerKey(fragment) is not { } key)
        {
            return;
        }

        // Each axis keeps its own last direction: a scroll along the other one leaves it as it was (CSS Conditional 5 section 6.3.3).
        ContainerScroll state = _scrolled.GetValueOrDefault(key);
        if (dx != 0)
        {
            state = (state & ~(ContainerScroll.ScrolledRight | ContainerScroll.ScrolledLeft)) | (dx > 0 ? ContainerScroll.ScrolledRight : ContainerScroll.ScrolledLeft);
        }

        if (dy != 0)
        {
            state = (state & ~(ContainerScroll.ScrolledBottom | ContainerScroll.ScrolledTop)) | (dy > 0 ? ContainerScroll.ScrolledBottom : ContainerScroll.ScrolledTop);
        }

        _scrolled[key] = state;
    }

    private ulong? ScrollerKey(int fragment)
    {
        if (fragment < 0)
        {
            return 0;
        }

        Node node = NodeOfFragment(fragment);
        return node.IsNull ? null : ElementKey(node);
    }

    private ulong ElementKey(Node node) => _mutable is not null && ReferenceEquals(_snap!.Document, node.Document) ? _snap.ToMutable(node).Key : (ulong)node.Index + 1;

    // Takes the snapshot and styles the page again when a state changed. A page without scroll-state containers does nothing, and an
    // unchanged snapshot allocates nothing.
    private InputOutcome UpdateScrollStates(CancellationToken ct)
    {
        if (_page.ScrollStateContainerCount == 0)
        {
            return InputOutcome.None;
        }

        bool changed = false;
        for (int k = 0; k < _page.MeasuredContainerCount; k++)
        {
            (int node, ContainerScroll state) = _page.MeasuredContainer(k);
            if (_page.Styled.Styles[_page.Styled.StyleOf(node)].Ext.ScrollStateContainer && _page.Styled.SourceDocument is { } document)
            {
                _snapshotted.Add(ElementKey(document.GetNode(_page.Styled.SourceIndexOf(node))));
                changed |= ScrollStateOf(node) != state;
            }
        }

        if (!changed)
        {
            return InputOutcome.None;
        }

        var fresh = new Dictionary<int, ContainerScroll>(_page.ScrollStateContainerCount);
        for (int k = 0; k < _page.MeasuredContainerCount; k++)
        {
            int node = _page.MeasuredContainer(k).Node;
            if (_page.Styled.Styles[_page.Styled.StyleOf(node)].Ext.ScrollStateContainer)
            {
                fresh[_page.Styled.SourceIndexOf(node)] = ScrollStateOf(node);
            }
        }

        HtmlPage page = _page;
        page.FreshScrollStates = fresh;
        try
        {
            SettleContainers(ct);
        }
        finally
        {
            page.FreshScrollStates = null;
        }

        _visualEvents++;
        return InputOutcome.Relaid;
    }

    private ContainerScroll ScrollStateOf(int styledNode)
    {
        Box box = _page.Boxes.PrincipalBox(_page.Styled.Make(styledNode));
        Fragment f = box.IsNull ? default : _page.Fragments.FragmentOf(box);
        if (f.IsNull)
        {
            return ContainerScroll.None;
        }

        Node node = NodeOfFragment(f.Index);
        if (node.IsNull)
        {
            return ContainerScroll.None;
        }

        // The root element stands for the viewport.
        bool viewport = node.Equals(_page.Document.DocumentElement);
        ContainerScroll state = ContainerScroll.None;
        if (viewport || _hits.IsScrollContainer(f.Index))
        {
            OverflowKind overflowX, overflowY;
            if (viewport)
            {
                ViewportOverflow.Resolve(_page.Boxes, out overflowX, out overflowY, out _);
            }
            else
            {
                overflowX = box.Values.OverflowX;
                overflowY = box.Values.OverflowY;
            }

            BoxScrollState(viewport, f.Index, out double x, out double y, out ScrollRange r);
            if (overflowX != OverflowKind.Hidden)
            {
                state |= (x > r.MinX + 0.5 ? ContainerScroll.ScrollableLeft : 0) | (x < r.MaxX - 0.5 ? ContainerScroll.ScrollableRight : 0);
            }

            if (overflowY != OverflowKind.Hidden)
            {
                state |= (y > r.MinY + 0.5 ? ContainerScroll.ScrollableTop : 0) | (y < r.MaxY - 0.5 ? ContainerScroll.ScrollableBottom : 0);
            }

            state |= _scrolled.GetValueOrDefault(viewport ? 0 : ElementKey(node));
        }

        _hits.OwnStickyShiftOf(f.Index, out double dx, out double dy);
        state |= (dx > 0.01 ? ContainerScroll.StuckLeft : dx < -0.01 ? ContainerScroll.StuckRight : 0)
            | (dy > 0.01 ? ContainerScroll.StuckTop : dy < -0.01 ? ContainerScroll.StuckBottom : 0);
        return state | SnappedStateOf(f.Index, node);
    }

    // Snapped is what scrollsnapchanging last said of the box's scroll container (CSS Scroll Snap 2 section 5.1).
    private ContainerScroll SnappedStateOf(int fragment, Node node)
    {
        if (_mutable is null || !MayHaveSnapContainers)
        {
            return ContainerScroll.None;
        }

        int s = _hits.ContainingOf(fragment);
        while (s >= 0 && !_hits.IsScrollContainer(s))
        {
            s = _hits.ContainingOf(s);
        }

        bool viewport = s < 0;
        if (!SnapKeyOf(viewport, s, out MutableNode scroller) || !Snaps(viewport, s))
        {
            return ContainerScroll.None;
        }

        MutableNode block, inline;
        if (_snapTargets.TryGetValue(scroller.IsNull ? 0 : scroller.Key, out SnapTargets known))
        {
            block = known.ChangingBlock;
            inline = known.ChangingInline;
        }
        else
        {
            BoxScrollState(viewport, s, out double x, out double y, out _);
            SnapTargetsAt(viewport, s, scroller, x, y, out block, out inline, out _);
        }

        MutableNode self = _snap!.ToMutable(node);
        bool vertical = ScrollBoxValues(viewport, s).WritingMode != WritingModeKind.HorizontalTb;
        ContainerScroll state = ContainerScroll.None;
        if (block == self)
        {
            state |= vertical ? ContainerScroll.SnappedX : ContainerScroll.SnappedY;
        }

        if (inline == self)
        {
            state |= vertical ? ContainerScroll.SnappedY : ContainerScroll.SnappedX;
        }

        return state;
    }
}

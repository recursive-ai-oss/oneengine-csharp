using System.Collections.Generic;
using System.Threading;
using OneRender.Layout;

namespace OneRender.Interaction;

public sealed partial class InteractivePage
{
    private int _anchorScrollSeen;

    // By box: how far its anchor had moved when it was last laid out for a scroll. A remembered offset (§3.3) is what the fragment holds,
    // so it does not say where the anchor showed at that layout.
    private Dictionary<int, (double X, double Y)>? _anchorScrollAt;

    // A scroll laid anchored boxes out again, so anchored() queries may answer otherwise at the next frame.
    private bool _anchoredQueriesStale;

    // Not part of SyncAnchorScroll, which also runs inside layout queries, where the page must not be built again.
    private InputOutcome SettleMovedAnchors(CancellationToken ct)
    {
        if (!_anchoredQueriesStale || _flushing || _disposed)
        {
            return InputOutcome.None;
        }

        _anchoredQueriesStale = false;
        int restyles = ContainerRestyleCount;
        SettleContainers(ct);
        return ContainerRestyleCount == restyles ? InputOutcome.None : InputOutcome.Relaid;
    }

    // CSS Anchor Positioning 1 §3.5: painting follows the default anchor's scrolling by translating the box, but the position area, the
    // fallback choice and position-visibility depend on where the anchor shows too, so a box whose anchor has moved is laid out again at
    // the next flush. Nothing is done unless a scroll position changed and a box follows an anchor.
    internal InputOutcome SyncAnchorScroll(CancellationToken ct = default) =>
        _page.Scroll.Version == _anchorScrollSeen || _flushing || _disposed ? InputOutcome.None : FollowAnchorScroll(ct);

    // A method of its own, so that asking before every query does not pay for setting up what following an anchor needs.
    private InputOutcome FollowAnchorScroll(CancellationToken ct)
    {
        HtmlPage page = _page;
        ScrollState scroll = page.Scroll;
        _anchorScrollSeen = scroll.Version;
        FragmentTree tree = page.Fragments;
        if (page.Updater is not { } updater || !tree.AnyScrollShift)
        {
            return InputOutcome.None;
        }

        bool moved = false;
        ViewportOverflow.Resolve(page.Boxes, out _, out _, out int vpSource);
        for (int f = 0; f < tree.Count; f++)
        {
            int box = tree.ScrollShiftBoxOf(f);
            int anchor = box < 0 || (FragmentKind)tree.KindOf(f) != FragmentKind.Box ? -1 : tree.FirstFragmentOfBox(box);
            if (anchor < 0)
            {
                continue;
            }

            Style.PositionKind position = page.Boxes.Make(tree.BoxOf(f)).Values.Position;
            int containing = AnchorScroll.ContainingBlockOf(tree, f, position);
            AnchorScroll.Of(tree, scroll, anchor, containing, position == Style.PositionKind.Fixed && containing < 0, vpSource, _options.ViewportWidth, _options.ViewportHeight, out double x, out double y);
            int moving = tree.BoxOf(f);
            (double X, double Y) was = _anchorScrollAt is not null && _anchorScrollAt.TryGetValue(moving, out (double, double) at) ? at : tree.ScrollShiftUsedOf(f);

            // A box position-visibility hides may show again with the anchor back where an earlier layout had it.
            if (x != was.X || y != was.Y || tree.IsHiddenByPosition(f))
            {
                (_anchorScrollAt ??= [])[moving] = (x, y);
                page.Boxes.MarkDirty(tree.BoxOf(f));
                moved = true;
            }
        }

        if (!moved)
        {
            return InputOutcome.None;
        }

        updater.LayoutAll(ct);
        _hits.RebuildAfterSplice();
        _generation++;
        _anchoredQueriesStale |= page.MayHaveContainers;
        return InputOutcome.Relaid;
    }
}

using OneRender.Animation;
using OneRender.Layout;
using OneRender.Style;
using OneRender.Tree;

namespace OneRender;

// What scroll and view progress timelines read of the layout (Scroll-driven Animations 1 sections 2 and 3). Positions are layout positions:
// transforms do not move a timeline.
public sealed partial class HtmlPage : ITimelineGeometry
{
    private Box TimelineBoxOf(int node) => node < 0 || node >= Styled.Count ? default : Boxes.PrincipalBox(Styled.Make(node));

    // Whether a box scrolls: the viewport takes the overflow of the root or body (CSS Overflow 3 section 3.3).
    private static bool ScrollsItsContent(Box box, int viewportSource)
    {
        if (box.IsNull || box.Index == viewportSource || box.Kind == BoxKind.Inline)
        {
            return false;
        }

        ref readonly ComputedValues v = ref box.Values;
        return v.OverflowX is not (OverflowKind.Visible or OverflowKind.Clip) || v.OverflowY is not (OverflowKind.Visible or OverflowKind.Clip);
    }

    // The fragment of the nearest ancestor that scrolls, or the null handle for the viewport.
    private static Fragment ScrollerFragmentOf(Fragment f, int viewportSource)
    {
        for (Fragment up = f.Parent; !up.IsNull && up.Index != 0; up = up.Parent)
        {
            if (up.Kind == FragmentKind.Box && ScrollsItsContent(up.Box, viewportSource))
            {
                return up;
            }
        }

        return default;
    }

    // The key a display list commit gives the scroller of a styled node; null when the node does not scroll.
    internal long? ScrollFrameKeyOf(int node)
    {
        Box box = TimelineBoxOf(node);
        Fragment f = box.IsNull ? default : Fragments.FragmentOf(box);
        if (f.IsNull)
        {
            return null;
        }

        if (f.Index == 0)
        {
            return 0;
        }

        ViewportOverflow.Resolve(Boxes, out _, out _, out int source);
        int of = Boxes.NodeIndexOf(box.Index);
        return ScrollsItsContent(box, source) ? Painting.Painter.ScrollerKey(viewport: false, of, Styled.GenerationOf(of)) : null;
    }

    int ITimelineGeometry.ScrollerOf(int node)
    {
        Box box = TimelineBoxOf(node);
        Fragment f = box.IsNull ? default : Fragments.FragmentOf(box);
        if (f.IsNull)
        {
            return -2;
        }

        ViewportOverflow.Resolve(Boxes, out _, out _, out int source);
        Fragment scroller = ScrollerFragmentOf(f, source);
        return scroller.IsNull ? -1 : Boxes.NodeIndexOf(scroller.Box.Index);
    }

    // The scroll range, position and scrollport of a container along one axis, turned so that distances run from the scroll origin.
    private readonly record struct ScrollAlong(double Distance, double Length, double Port, bool Horizontal, bool Reversed);

    private bool TryReadScroll(Fragment scroller, TimelineAxisKind axis, out ScrollAlong along)
    {
        along = default;
        ScrollRange range;
        double x, y, width, height;
        ref readonly ComputedValues v = ref (scroller.IsNull ? ref Fragments.Make(0).Box.Values : ref scroller.Box.Values);
        bool horizontalWriting = v.WritingMode == WritingModeKind.HorizontalTb;
        bool horizontal = axis == TimelineAxisKind.X || (axis == TimelineAxisKind.Inline && horizontalWriting) || (axis == TimelineAxisKind.Block && !horizontalWriting);
        if (scroller.IsNull)
        {
            range = ScrollState.GetViewportRange(Fragments, Options.ViewportWidth, Options.ViewportHeight);
            x = Scroll.ViewportX;
            y = Scroll.ViewportY;
            (double barWidth, double barHeight) = ScrollbarBits.ViewportSize(Boxes);
            byte bars = Boxes.ViewportBars;
            width = Options.ViewportWidth - ((bars & ScrollbarBits.Vertical) != 0 ? barWidth : 0);
            height = Options.ViewportHeight - ((bars & ScrollbarBits.Horizontal) != 0 ? barHeight : 0);
        }
        else
        {
            Box box = scroller.Box;
            range = ScrollState.GetRange(Fragments, box);
            (x, y) = Scroll.GetOffset(Fragments, box);
            ScrollbarBits.PhysicalGuttersOf(Boxes, box.Index, in v, out double left, out double right, out double bottom);
            width = scroller.BorderBox.Width - scroller.Border.Horizontal - left - right;
            height = scroller.BorderBox.Height - scroller.Border.Vertical - bottom;
        }

        double min = horizontal ? range.MinX : range.MinY, max = horizontal ? range.MaxX : range.MaxY;
        double at = Math.Clamp(horizontal ? x : y, min, max);
        bool reversed = min < 0;
        along = new ScrollAlong(reversed ? max - at : at - min, max - min, horizontal ? width : height, horizontal, reversed);
        return true;
    }

    bool ITimelineGeometry.TryMeasureScroll(int scroller, TimelineAxisKind axis, out double distance, out double length)
    {
        distance = length = 0;
        if (Fragments.Count == 0)
        {
            return false;
        }

        Fragment f = default;
        if (scroller >= 0)
        {
            Box box = TimelineBoxOf(scroller);
            ViewportOverflow.Resolve(Boxes, out _, out _, out int source);
            f = box.IsNull ? default : Fragments.FragmentOf(box);

            // The root element stands for the viewport.
            if (!f.IsNull && f.Index != 0 && !ScrollsItsContent(box, source))
            {
                return false;
            }

            if (f.IsNull)
            {
                return false;
            }

            if (f.Index == 0)
            {
                f = default;
            }
        }

        if (!TryReadScroll(f, axis, out ScrollAlong along))
        {
            return false;
        }

        distance = along.Distance;
        length = along.Length;
        return true;
    }

    bool ITimelineGeometry.TryMeasureView(int subject, TimelineAxisKind axis, Length insetStart, Length insetEnd, out ViewMeasure measure)
    {
        measure = default;
        Box box = TimelineBoxOf(subject);
        Fragment f = box.IsNull ? default : Fragments.FragmentOf(box);
        if (f.IsNull)
        {
            return false;
        }

        ViewportOverflow.Resolve(Boxes, out _, out _, out int source);
        Fragment scroller = ScrollerFragmentOf(f, source);
        if (!TryReadScroll(scroller, axis, out ScrollAlong along) || along.Length <= 0)
        {
            return false;
        }

        // The subject's place in the scroller's content, from the scrollport's corner before any scrolling.
        double position = 0;
        for (Fragment up = f; !up.IsNull && (scroller.IsNull || up.Index != scroller.Index); up = up.Parent)
        {
            position += along.Horizontal ? up.BorderBox.X : up.BorderBox.Y;
            if (up.Index == 0)
            {
                break;
            }
        }

        if (!scroller.IsNull)
        {
            ScrollbarBits.PhysicalGuttersOf(Boxes, scroller.Box.Index, in scroller.Box.Values, out double left, out _, out _);
            position -= along.Horizontal ? scroller.Border.Left + left : scroller.Border.Top;
        }

        double size = along.Horizontal ? f.BorderBox.Width : f.BorderBox.Height;
        if (along.Reversed)
        {
            position = along.Port - position - size;
        }

        // view-timeline-inset: auto is the scroll container's scroll-padding on that side (section 3.4.3).
        ref readonly ComputedValues v = ref (scroller.IsNull ? ref Fragments.Make(0).Box.Values : ref scroller.Box.Values);
        double startInset = Inset(insetStart, along.Horizontal ? (along.Reversed ? v.ScrollPaddingRight : v.ScrollPaddingLeft) : (along.Reversed ? v.ScrollPaddingBottom : v.ScrollPaddingTop), along.Port);
        double endInset = Inset(insetEnd, along.Horizontal ? (along.Reversed ? v.ScrollPaddingLeft : v.ScrollPaddingRight) : (along.Reversed ? v.ScrollPaddingTop : v.ScrollPaddingBottom), along.Port);
        double viewStart = startInset, viewEnd = along.Port - endInset;
        (int sticky, int insetsOf) = StickyAround(f, scroller);
        if (sticky < 0)
        {
            measure = new ViewMeasure(along.Distance, position - viewEnd, position + size - viewStart, position + size - viewEnd, position - viewStart);
            return true;
        }

        // Scroll-driven Animations 1 §3.2: a sticky box moves as the container scrolls, so each end of a range is the distance at which the
        // moved subject gets there. Its place on screen only falls as the distance grows, which makes each one a search.
        var moved = new StickySubject(sticky, insetsOf, source, along, scroller.IsNull ? ScrollState.GetViewportRange(Fragments, Options.ViewportWidth, Options.ViewportHeight) : ScrollState.GetRange(Fragments, scroller.Box), position);
        measure = new ViewMeasure(
            along.Distance,
            DistanceAt(in moved, viewEnd, last: true),
            DistanceAt(in moved, viewStart - size, last: false),
            DistanceAt(in moved, viewEnd - size, last: false),
            DistanceAt(in moved, viewStart, last: true));
        return true;
    }

    // The sticky box that moves the subject: the subject or a box around it inside its scroll container. For a block inside a sticky inline
    // box it is that block, moved by the inline box's insets.
    private (int Fragment, int InsetsOf) StickyAround(Fragment subject, Fragment scroller)
    {
        for (Fragment up = subject; !up.IsNull && up.Index != 0 && (scroller.IsNull || up.Index != scroller.Index); up = up.Parent)
        {
            if (up.Kind != FragmentKind.Box)
            {
                continue;
            }

            if (up.Box.Values.Position == PositionKind.Sticky)
            {
                return (up.Index, -1);
            }

            int node = Boxes.NodeIndexOf(up.Box.Index);
            for (int around = node < 0 ? -1 : Styled.ParentOf(node); around >= 0 && Styled.Styles[Styled.StyleOf(around)].Display == DisplayType.Inline; around = Styled.ParentOf(around))
            {
                if (Styled.Styles[Styled.StyleOf(around)].Position == PositionKind.Sticky)
                {
                    return (up.Index, around);
                }
            }
        }

        return (-1, -1);
    }

    private readonly record struct StickySubject(int Fragment, int InsetsOf, int ViewportSource, ScrollAlong Along, ScrollRange Range, double Position);

    // Where the subject's start edge is in the scrollport after scrolling a distance from the scroll origin.
    private double PlaceAt(in StickySubject subject, double distance)
    {
        ScrollAlong along = subject.Along;
        double min = along.Horizontal ? subject.Range.MinX : subject.Range.MinY, max = along.Horizontal ? subject.Range.MaxX : subject.Range.MaxY;
        double offset = along.Reversed ? max - distance : min + distance;
        AnchorScroll.StickyOffsetAt(Fragments, Scroll, subject.Fragment, subject.ViewportSource, Options.ViewportWidth, Options.ViewportHeight,
            along.Horizontal ? offset : double.NaN, along.Horizontal ? double.NaN : offset, subject.InsetsOf, out double dx, out double dy);
        double shift = along.Horizontal ? dx : dy;
        return subject.Position + (along.Reversed ? -shift : shift) - distance;
    }

    // The first distance at which the subject's start edge is at or before a place, or the last at which it is still at or after it.
    private double DistanceAt(in StickySubject subject, double place, bool last)
    {
        const double Far = 1e7, Slack = 1e-6;
        double low = subject.Position - place - Far, high = subject.Position - place + Far;
        for (int i = 0; i < 48; i++)
        {
            double middle = (low + high) / 2;
            double at = PlaceAt(in subject, middle);
            if (last ? at >= place - Slack : at > place + Slack)
            {
                low = middle;
            }
            else
            {
                high = middle;
            }
        }

        return Math.Round((low + high) / 2, 4);
    }

    private static double Inset(Length inset, Length padding, double port)
    {
        Length used = inset.Kind == LengthKind.Auto ? padding : inset;
        return used.Kind == LengthKind.Auto ? 0 : used.Resolve(port);
    }
}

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
        measure = new ViewMeasure(along.Distance, position - viewEnd, position + size - viewStart, position + size - viewEnd, position - viewStart);
        return true;
    }

    private static double Inset(Length inset, Length padding, double port)
    {
        Length used = inset.Kind == LengthKind.Auto ? padding : inset;
        return used.Kind == LengthKind.Auto ? 0 : used.Resolve(port);
    }
}

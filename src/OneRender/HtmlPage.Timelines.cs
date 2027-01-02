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

    // Where an element that an inline svg draws without a box of its own stands: the svg's fragment and the element's bounding box
    // (SVG 2, getBBox) from that fragment's border box. Given by the page that has the geometry.
    internal SvgSubjectLookup? SvgSubjects;

    internal delegate bool SvgSubjectLookup(int element, out Fragment svg, out Rect within);

    private TimelineWalk Walk => Scroll.TimelineWalk ??= new TimelineWalk();

    bool ITimelineGeometry.SamplesAtFrames => Options.HostRunsScripts;

    void ITimelineGeometry.BeginPass() => Walk.Restart();

    // The key a display list commit gives the scroller of a styled node; null when the node does not scroll.
    internal long? ScrollFrameKeyOf(int node)
    {
        Box box = TimelineBoxOf(node);
        Fragment f = box.IsNull ? default : Fragments.FragmentOf(box);
        if (f.IsNull)
        {
            return null;
        }

        f = ScrollingPartOf(f);
        box = f.Box;

        if (f.Index == 0)
        {
            return 0;
        }

        ViewportOverflow.Resolve(Boxes, out _, out _, out int source);
        int of = NodeOfScroller(f);
        return TimelineWalk.ScrollsItsContent(box, source) ? Painting.Painter.ScrollerKey(viewport: false, of, Styled.GenerationOf(of)) : null;
    }

    TimelineAxisKind ITimelineGeometry.PhysicalAxis(int node, TimelineAxisKind axis)
    {
        Box box = TimelineBoxOf(node);
        Fragment f = box.IsNull ? default : Fragments.FragmentOf(box);
        return PhysicalAxisIn(f.IsNull ? -1 : Walk.Of(f, Fragments).Scroller, axis);
    }

    TimelineAxisKind ITimelineGeometry.OwnAxis(int scroller, TimelineAxisKind axis)
    {
        Box box = scroller < 0 ? default : TimelineBoxOf(scroller);
        Fragment f = box.IsNull ? default : Fragments.FragmentOf(box);
        return PhysicalAxisIn(f.IsNull ? -1 : ScrollingPartOf(f).Index, axis);
    }

    private TimelineAxisKind PhysicalAxisIn(int scroller, TimelineAxisKind axis)
    {
        if (axis is TimelineAxisKind.X or TimelineAxisKind.Y)
        {
            return axis;
        }

        bool horizontalWriting = (scroller > 0 ? Fragments.Make(scroller).Box.Values.WritingMode : ViewportWritingMode()) == WritingModeKind.HorizontalTb;
        return (axis == TimelineAxisKind.Inline) == horizontalWriting ? TimelineAxisKind.X : TimelineAxisKind.Y;
    }

    // The viewport takes the body's writing mode, unless containment keeps it to the body (CSS Writing Modes 4 §8, CSS Contain 2).
    private WritingModeKind ViewportWritingMode()
    {
        ref readonly ComputedValues root = ref Boxes.Root.Values;
        return ViewportOverflow.Principal(Boxes, out ComputedValues principal)
            && ((root.Contain | principal.Contain) & ViewportOverflow.PropagationBlockers) == 0 ? principal.WritingMode : root.WritingMode;
    }

    // The fragment's place in the nearest scroll container that scrolls along the axis: one that clips it only holds its content still
    // there, so the place within it adds to its own place further out.
    private TimelineWalk.Step ScrollerStep(Fragment f, TimelineAxisKind axis, out TimelineAxisKind physical)
    {
        TimelineWalk walk = Walk;
        TimelineWalk.Step step = walk.Of(f, Fragments);
        physical = PhysicalAxisIn(step.Scroller, axis);
        while (step.Scroller >= 0)
        {
            Fragment scroller = Fragments.Make(step.Scroller);
            if (StickyPositioning.ScrollsAlong(in scroller.Box.Values, physical == TimelineAxisKind.Y))
            {
                break;
            }

            TimelineWalk.Step outer = walk.Of(scroller, Fragments);
            int sticky = step.Sticky, insetsOf = step.InsetsOf;
            if (sticky < 0)
            {
                (sticky, insetsOf) = (outer.Sticky, outer.InsetsOf);
            }

            step = new TimelineWalk.Step(outer.Scroller, step.X + outer.X, step.Y + outer.Y, sticky, insetsOf, step.Depth);
        }

        return step;
    }

    int ITimelineGeometry.ScrollerOf(int node, TimelineAxisKind axis)
    {
        Box box = TimelineBoxOf(node);
        Fragment f = box.IsNull ? default : Fragments.FragmentOf(box);
        if (f.IsNull)
        {
            return -2;
        }

        int scroller = ScrollerStep(f, axis, out _).Scroller;
        return scroller < 0 ? -1 : NodeOfScroller(Fragments.Make(scroller));
    }

    // A fieldset scrolls in the anonymous box around its content (HTML section 15.3.13), and scrolls as the element it is.
    private int NodeOfScroller(Fragment f) =>
        Boxes.NodeIndexOf(f.Box.Values.IsFieldsetContent && !f.Parent.IsNull ? f.Parent.Box.Index : f.Box.Index);

    private static Fragment ScrollingPartOf(Fragment f)
    {
        for (Fragment child = f.FirstChild; !child.IsNull; child = child.NextSibling)
        {
            if (child.Kind == FragmentKind.Box && child.Box.Values.IsFieldsetContent)
            {
                return child;
            }
        }

        return f;
    }

    // The scroll range, position and scrollport of a container along one axis, turned so that distances run from the scroll origin.
    private readonly record struct ScrollAlong(double Distance, double Length, double Port, bool Horizontal, bool Reversed);

    private bool TryReadScroll(Fragment scroller, TimelineAxisKind axis, out ScrollAlong along)
    {
        along = default;
        ScrollRange range;
        double x, y, width, height;
        ref readonly ComputedValues v = ref (scroller.IsNull ? ref Fragments.Make(0).Box.Values : ref scroller.Box.Values);
        bool horizontalWriting = (scroller.IsNull ? ViewportWritingMode() : v.WritingMode) == WritingModeKind.HorizontalTb;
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
            if (!f.IsNull)
            {
                f = ScrollingPartOf(f);
                box = f.Box;
            }

            // The root element stands for the viewport.
            if (!f.IsNull && f.Index != 0 && !TimelineWalk.ScrollsItsContent(box, source))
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
        double subjectX = 0, subjectY = 0, width, height;
        // A foreignObject has a box for its content, but stands where the svg draws it.
        if (subject >= 0 && subject < Styled.Count && Styled.Make(subject).SourceIndex is >= 0 and var drawn && SvgSubjects is { } svg
            && (f.IsNull || IsForeignObject(drawn)) && svg(drawn, out Fragment holder, out Rect within))
        {
            f = holder;
            (subjectX, subjectY, width, height) = (within.X, within.Y, within.Width, within.Height);
        }
        else if (!f.IsNull)
        {
            (width, height) = (f.BorderBox.Width, f.BorderBox.Height);
        }
        else
        {
            return false;
        }

        TimelineWalk walk = Walk;
        int source = walk.ViewportSource(Fragments);
        TimelineWalk.Step step = ScrollerStep(f, axis, out TimelineAxisKind physical);
        Fragment scroller = step.Scroller < 0 ? default : Fragments.Make(step.Scroller);
        // A scroll container with nothing to scroll leaves a view timeline its ranges: only a scroll timeline has none then.
        if (!TryReadScroll(scroller, physical, out ScrollAlong along))
        {
            return false;
        }

        // The subject's place in the scroller's content, from the scrollport's corner before any scrolling.
        double position = along.Horizontal ? step.X + subjectX : step.Y + subjectY;

        if (!scroller.IsNull)
        {
            ScrollbarBits.PhysicalGuttersOf(Boxes, scroller.Box.Index, in scroller.Box.Values, out double left, out _, out _);
            position -= along.Horizontal ? scroller.Border.Left + left : scroller.Border.Top;
        }

        double size = along.Horizontal ? width : height;
        if (along.Reversed)
        {
            position = along.Port - position - size;
        }

        // view-timeline-inset: auto is the scroll container's scroll-padding on that side (section 3.4.3).
        ref readonly ComputedValues v = ref (scroller.IsNull ? ref Fragments.Make(0).Box.Values : ref scroller.Box.Values);
        double startInset = Inset(insetStart, along.Horizontal ? (along.Reversed ? v.ScrollPaddingRight : v.ScrollPaddingLeft) : (along.Reversed ? v.ScrollPaddingBottom : v.ScrollPaddingTop), along.Port);
        double endInset = Inset(insetEnd, along.Horizontal ? (along.Reversed ? v.ScrollPaddingLeft : v.ScrollPaddingRight) : (along.Reversed ? v.ScrollPaddingTop : v.ScrollPaddingBottom), along.Port);
        double viewStart = startInset, viewEnd = along.Port - endInset;
        int sticky = step.Sticky, insetsOf = step.InsetsOf;
        if (sticky < 0)
        {
            measure = new ViewMeasure(along.Distance, position - viewEnd, position + size - viewStart, position + size - viewEnd, position - viewStart, along.Length);
            return true;
        }

        if (!walk.TrySticky(step.Depth))
        {
            return false;
        }

        // Scroll-driven Animations 1 §3.2: a sticky box moves as the container scrolls, so each end of a range is the distance at which the
        // moved subject gets there. Its place on screen only falls as the distance grows, which makes each one a search.
        var moved = new StickySubject(sticky, insetsOf, source, along, scroller.IsNull ? ScrollState.GetViewportRange(Fragments, Options.ViewportWidth, Options.ViewportHeight) : ScrollState.GetRange(Fragments, scroller.Box), position);
        double coverStart = DistanceAt(in moved, viewEnd, last: true);
        double coverEnd = DistanceAt(in moved, viewStart - size, last: false);
        double endsAligned = DistanceAt(in moved, viewEnd - size, last: false);
        double startsAligned = DistanceAt(in moved, viewStart, last: true);
        // A subject stuck at an edge of the view stays there over a stretch of distances, which would turn the ranges of a subject with no
        // size around: the cover range takes in the other two.
        measure = new ViewMeasure(
            along.Distance,
            Math.Min(coverStart, Math.Min(endsAligned, startsAligned)),
            Math.Max(coverEnd, Math.Max(endsAligned, startsAligned)),
            endsAligned,
            startsAligned,
            along.Length);
        return true;
    }

    private bool IsForeignObject(int element)
    {
        RecursiveAI.OneHtml.Node node = Styled.SourceDocument!.GetNode(element);
        return node.Namespace == RecursiveAI.OneHtml.ElementNamespace.Svg && node.LocalName.Equals("foreignObject", StringComparison.Ordinal);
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

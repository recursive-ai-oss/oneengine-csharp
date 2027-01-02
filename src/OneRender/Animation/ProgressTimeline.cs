using OneRender.Style;

namespace OneRender.Animation;

/// <summary>Where the boxes and scroll offsets that drive progress timelines are read (the last layout of the page).</summary>
internal interface ITimelineGeometry
{
    /// <summary>
    /// The physical axis, <see cref="TimelineAxisKind.X"/> or <see cref="TimelineAxisKind.Y"/>, that a timeline found from the node's box
    /// measures: a logical one is taken in the writing mode of the nearest scroll container around the box.
    /// </summary>
    TimelineAxisKind PhysicalAxis(int node, TimelineAxisKind axis);

    /// <summary>The physical axis a scroll container (a node, or -1 for the viewport) takes a logical one for, in its own writing mode.</summary>
    TimelineAxisKind OwnAxis(int scroller, TimelineAxisKind axis);

    /// <summary>
    /// The nearest scroll container around the node's box that scrolls along the axis: a node, -1 for the viewport, or -2 when the node has no
    /// box. A box that clips the axis and scrolls the other one is passed over (CSS Overflow 3, single-axis scroll containers).
    /// </summary>
    int ScrollerOf(int node, TimelineAxisKind axis);

    /// <summary>Whether the host runs scripts: a timeline a style sheet declares then reads nothing before a frame has sampled it.</summary>
    bool SamplesAtFrames { get; }

    /// <summary>Starts a frame's reading: what was remembered of the boxes is read again.</summary>
    void BeginPass();

    /// <summary>
    /// The scroll position of a container along an axis, as a distance from its scroll origin, and how far it can go. False when the node
    /// is no scroll container or has no box.
    /// </summary>
    bool TryMeasureScroll(int scroller, TimelineAxisKind axis, out double distance, out double length);

    /// <summary>The view progress of a subject box in its scroll container (Scroll-driven Animations 1 §3.2), in scroll distances.</summary>
    bool TryMeasureView(int subject, TimelineAxisKind axis, Length insetStart, Length insetEnd, out ViewMeasure measure);
}

/// <summary>
/// The scroll position and range of the view's container, and the four scroll distances that bound the named ranges of a view timeline: the subject's start edge at the view's end edge
/// (<see cref="CoverStart"/>), its end edge at the view's start edge (<see cref="CoverEnd"/>), and the two distances at which its end
/// edges, or its start edges, coincide.
/// </summary>
internal readonly record struct ViewMeasure(double Distance, double CoverStart, double CoverEnd, double EndsAligned, double StartsAligned, double Length);

/// <summary>Which of the two kinds of progress timeline one is.</summary>
internal enum ProgressTimelineKind : byte
{
    Scroll,
    View,
}

/// <summary>
/// A scroll progress timeline or a view progress timeline (Scroll-driven Animations 1 §2 and §3). Its time runs from 0 to 100, the percent
/// of its range that was passed; it is read once a frame.
/// </summary>
internal sealed class ProgressTimeline
{
    /// <summary>The viewport as <see cref="Key"/> of a scroll timeline.</summary>
    public const int ViewportKey = -1;

    /// <summary>A timeline with nothing to measure.</summary>
    public const int NoKey = int.MinValue;

    public ProgressTimelineKind Kind;

    /// <summary>The element key of the scroll container (<see cref="ViewportKey"/> for the viewport), or of the subject of a view timeline.</summary>
    public int Key = NoKey;

    public TimelineAxisKind Axis;

    /// <summary>The axis measured where an anonymous lookup fixed it; null to take <see cref="Axis"/> in the source's own writing mode.</summary>
    public TimelineAxisKind? Physical;
    public Length InsetStart = Length.Auto;
    public Length InsetEnd = Length.Auto;

    public bool Active;

    /// <summary>The time in percent of the whole timeline, below 0 and above 100 outside a view timeline's cover range; NaN while inactive.</summary>
    public double Current = double.NaN;

    public ViewMeasure View;

    /// <summary>The scroll distances at which the time is 0 and 100, while active.</summary>
    public double StartOffset = double.NaN;

    public double EndOffset = double.NaN;

    /// <summary>Whether the scroll container stands at the start of its scroll range, as far back as the timeline can read.</summary>
    public bool AtScrollStart;

    /// <summary>Whether the scroll container stands at the end of its scroll range, as far on as the timeline can read.</summary>
    public bool AtScrollEnd;

    /// <summary>The object scripts see it as, once one asked.</summary>
    public Interaction.PageTimeline? Handle;

    /// <summary>The pass that measured it last.</summary>
    public int Stamp;

    /// <summary>The last pass in which an animation used it.</summary>
    public int Seen;

    public double Time => Active ? Current : double.NaN;

    /// <summary>Leaves a timeline that will not be measured again, but that scripts may still hold, inactive for good.</summary>
    public void Detach()
    {
        Key = NoKey; // an edit would not move its index, which would come to name another element
        Active = false;
        Current = StartOffset = EndOffset = double.NaN;
        AtScrollStart = AtScrollEnd = false;
    }

    public void Measure(ITimelineGeometry geometry, int node, bool hasNode)
    {
        bool active = false;
        double current = double.NaN;
        StartOffset = EndOffset = double.NaN;
        AtScrollStart = AtScrollEnd = false;
        if (hasNode)
        {
            if (Kind == ProgressTimelineKind.Scroll)
            {
                if (geometry.TryMeasureScroll(node, Physical ?? Axis, out double distance, out double length) && length > 0)
                {
                    active = true;
                    current = Percent(distance, length);
                    StartOffset = 0;
                    EndOffset = length;
                    (AtScrollStart, AtScrollEnd) = Limits(distance, length);
                }
            }
            else if (geometry.TryMeasureView(node, Axis, InsetStart, InsetEnd, out ViewMeasure view) && view.CoverEnd > view.CoverStart && double.IsFinite(view.CoverEnd - view.CoverStart))
            {
                active = true;
                View = view;
                StartOffset = view.CoverStart;
                EndOffset = view.CoverEnd;
                (AtScrollStart, AtScrollEnd) = Limits(view.Distance, view.Length);
                current = Percent(view.Distance - view.CoverStart, view.CoverEnd - view.CoverStart);
            }
        }

        Active = active;
        Current = current;
    }

    private static (bool Start, bool End) Limits(double distance, double length) => (distance <= 1e-6, distance >= length - 1e-6);

    // Layout positions carry rounding noise, which must not move a time off the end of its range.
    private static double Percent(double part, double whole) => Math.Round(part / whole * 100, 7);

    /// <summary>
    /// The place on the timeline, in percent, of one end of an attachment range (§3.1 and CSS Animations 2). A timeline that is no view
    /// timeline has no named ranges: a named one is taken over its whole length.
    /// </summary>
    public double Resolve(in TimelineRangeEdge edge, bool start)
    {
        // Huge percentages overflow; a place that is no number is taken as the end of the timeline it was written for.
        double at = Place(in edge, start);
        return double.IsFinite(at) ? Math.Clamp(at, -MaxPlace, MaxPlace) : start ? 0 : 100;
    }

    private const double MaxPlace = 1e9;

    private double Place(in TimelineRangeEdge edge, bool start)
    {
        if (edge.Range == TimelineRangeName.Normal)
        {
            return start ? 0 : 100;
        }

        if (Kind == ProgressTimelineKind.Scroll && Active)
        {
            // Percentages and lengths alike are distances along the scroll range.
            return Percent(edge.Offset.Resolve(EndOffset - StartOffset), EndOffset - StartOffset);
        }

        if (!Active)
        {
            // Only a percentage says where it is before there is anything to measure.
            return edge.Offset.Kind == LengthKind.Percent ? edge.Offset.Resolve(100) : start ? 0 : 100;
        }

        ViewMeasure v = View;
        double length = v.CoverEnd - v.CoverStart;
        double containStart = Math.Min(v.EndsAligned, v.StartsAligned), containEnd = Math.Max(v.EndsAligned, v.StartsAligned);
        (double from, double to) = edge.Range switch
        {
            TimelineRangeName.Contain => (containStart, containEnd),
            TimelineRangeName.Entry => (v.CoverStart, containStart),
            TimelineRangeName.Exit => (containEnd, v.CoverEnd),
            TimelineRangeName.EntryCrossing => (v.CoverStart, v.EndsAligned),
            TimelineRangeName.ExitCrossing => (v.StartsAligned, v.CoverEnd),
            // The whole scroll range of the container the view belongs to.
            TimelineRangeName.Scroll => (0, v.Length),
            _ => (v.CoverStart, v.CoverEnd),
        };

        // A percentage is of the named range; a length is measured from its start.
        return Percent(from + edge.Offset.Resolve(to - from) - v.CoverStart, length);
    }
}

/// <summary>What ties one animation to a progress timeline: its attachment range and the timing it was given before the range scales it.</summary>
internal sealed class ProgressBinding
{
    /// <summary>The timeline; null for <c>animation-timeline: none</c> and for a name nothing declares.</summary>
    public ProgressTimeline? Timeline;

    /// <summary>What the style sheet names, for a CSS animation.</summary>
    public TimelineRef Named = TimelineRef.Auto;

    /// <summary>A script gave the animation its timeline: the style sheet's name no longer applies (CSS Animations 2 §2).</summary>
    public bool TimelineFromScript;

    public TimelineRangeEdge Start;
    public TimelineRangeEdge End;
    public double RangeStart;
    public double RangeEnd = 100;

    // A script's own range, which the style sheet no longer changes.
    public TimelineRangeEdge? ScriptStart;
    public TimelineRangeEdge? ScriptEnd;

    // The specified timing, in ms, which the range turns into percentages of the timeline.
    public double Delay;
    public double EndDelay;
    public double Duration;
    public bool DurationAuto;

    /// <summary>The start time follows the range until a script sets a time itself.</summary>
    public bool AutoAlign = true;

    public double Time => Timeline?.Time ?? double.NaN;

    /// <summary>
    /// Whether the boundary an animation of this playback rate stands on still counts as inside the effect (Web Animations 2, "at progress
    /// timeline boundary"): the scroll position is at an end of its range, and either the animation plays towards that end or the timeline
    /// reads 0% or 100% there. A view timeline's effect that ends at the other end, part of the way through the timeline, is over.
    /// </summary>
    public bool AtLimit(double rate) => Timeline is { Active: true } t && rate != 0 && (t.AtScrollStart || t.AtScrollEnd)
        && ((rate > 0 ? t.AtScrollEnd : t.AtScrollStart) || Math.Abs(t.Current) < 1e-6 || Math.Abs(t.Current - 100) < 1e-6);
}

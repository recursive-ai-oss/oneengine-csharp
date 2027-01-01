using OneRender.Animation;
using OneRender.Style;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Mutation;

namespace OneRender.Interaction;

// Scroll and view progress timelines made by script (Scroll-driven Animations 1 sections 2.3.4 and 3.4.6).
public sealed partial class InteractivePage
{
    private const int MaxScriptTimelines = 10_000;

    private readonly List<PageTimeline> _progressTimelines = [];
    private PageTimeline? _noTimeline;

    // What an animation with a timeline of none, or an unknown name, reports: a progress timeline that is never active.
    private PageTimeline NoTimeline => _noTimeline ??= new PageTimeline(this, new ProgressTimeline());

    /// <summary>Makes a scroll progress timeline (<c>new ScrollTimeline({source, axis})</c>).</summary>
    /// <param name="source">The scroll container; the document element stands for the viewport. An element that does not scroll, or the null node, makes an inactive timeline.</param>
    /// <param name="axis">The axis measured.</param>
    /// <returns>The timeline; its time is read from the current layout at once.</returns>
    /// <exception cref="ArgumentException">The source is not an element of this page.</exception>
    /// <exception cref="AnimationStateException">The page does not animate, or already holds 10,000 timelines.</exception>
    public PageTimeline CreateScrollTimeline(Node source, TimelineAxis axis = TimelineAxis.Block) =>
        CreateProgressTimeline(ProgressTimelineKind.Scroll, source, axis, Length.Auto, Length.Auto);

    /// <summary>Makes a view progress timeline (<c>new ViewTimeline({subject, axis, inset})</c>).</summary>
    /// <param name="subject">The element followed through its scroll container; the null node makes an inactive timeline.</param>
    /// <param name="axis">The axis measured.</param>
    /// <param name="inset">The insets of the view as <c>view-timeline-inset</c> writes them: one or two of <c>auto</c>, a length or a percentage.</param>
    /// <returns>The timeline; its time is read from the current layout at once.</returns>
    /// <exception cref="ArgumentException">The subject is not an element of this page, or the inset does not parse.</exception>
    /// <exception cref="AnimationStateException">The page does not animate, or already holds 10,000 timelines.</exception>
    public PageTimeline CreateViewTimeline(Node subject, TimelineAxis axis = TimelineAxis.Block, string? inset = null)
    {
        Length start = Length.Auto, end = Length.Auto;
        if (inset is not null && !StyleComputer.TryParseInset(inset, out start, out end))
        {
            throw new ArgumentException("The inset is not a value of view-timeline-inset.", nameof(inset));
        }

        return CreateProgressTimeline(ProgressTimelineKind.View, subject, axis, start, end);
    }

    private PageTimeline CreateProgressTimeline(ProgressTimelineKind kind, Node element, TimelineAxis axis, Length insetStart, Length insetEnd)
    {
        if (!element.IsNull && (!ReferenceEquals(element.Document, _page.Document) || !element.IsElement))
        {
            throw new ArgumentException("The element must be of this page.", nameof(element));
        }

        if (_progressTimelines.Count >= MaxScriptTimelines)
        {
            throw new AnimationStateException("The page holds the most timelines it takes.");
        }

        MutableNode kept = _mutable is null || element.IsNull ? default : _snap!.ToMutable(element);
        PrepareAnimationOperation();
        AnimationController motion = _page.Motion ?? throw new AnimationStateException("The page does not animate.");
        if (!kept.IsNull)
        {
            element = _snap!.ToNode(kept);
        }

        var progress = new ProgressTimeline { Kind = kind, Axis = (TimelineAxisKind)(byte)axis, InsetStart = insetStart, InsetEnd = insetEnd };
        progress.Key = TimelineKeyOf(kind, element);
        var timeline = new PageTimeline(this, progress) { MutableElement = kept };
        progress.Handle = timeline;
        _progressTimelines.Add(timeline);
        motion.ScriptTimelines.Add(progress);
        motion.Measure(progress);
        return timeline;
    }

    internal bool TryGetTimelineRange(PageTimeline timeline, string? range, out double start, out double end)
    {
        start = end = double.NaN;
        TimelineRangeName name = TimelineRangeName.Normal;
        if (range is not null && !AnimationController.TryRangeName(range, out name))
        {
            return false;
        }

        if (timeline.Progress is not { } p || _page.Motion is not { } motion)
        {
            return false;
        }

        PrepareAnimationOperation();
        RefreshTimelineKey(timeline);
        motion.Measure(p);
        if (!p.Active)
        {
            return false;
        }

        var from = new TimelineRangeEdge(name, Length.FromPercent(0));
        var to = new TimelineRangeEdge(name, Length.FromPercent(100));
        double length = p.EndOffset - p.StartOffset;
        start = name == TimelineRangeName.Normal ? p.StartOffset : p.StartOffset + (p.Resolve(in from, start: true) / 100 * length);
        end = name == TimelineRangeName.Normal ? p.EndOffset : p.StartOffset + (p.Resolve(in to, start: false) / 100 * length);
        return true;
    }

    // A host that drives an animation along a progress timeline itself keeps the keyframes written on timeline ranges in their places.
    internal void PlaceTimelineKeyframes(TimedAnimation core, PageTimeline? timeline, double rangeStart, double rangeEnd)
    {
        AttachForRanges(core);
        if (core is AnimationInstance { Ranged: not null, Progress: null } a && MotionOf(core) is { } motion
            && motion.PlaceRangeKeyframes(null, a, timeline?.Progress, rangeStart, rangeEnd))
        {
            AnimationChanged(a);
        }
    }

    // Keyframes on timeline ranges are placed on the tracks of an animation that has reached its element, so asking where they are
    // brings a new script animation there first.
    private void AttachForRanges(TimedAnimation core)
    {
        if (core is AnimationInstance { Waiting: true, ScriptFrames: { } frames }
            && Array.Exists(frames, static f => f.Range.Range != TimelineRangeName.Normal))
        {
            PrepareAnimationOperation();
            AttachWaitingBeforeStyleChange();
            if (core is AnimationInstance a)
            {
                MotionOf(core)?.ResolveRangeKeyframes(a);
            }
        }

        // Keyframes replaced since the last frame have no place yet.
        if (core is AnimationInstance { Ranged: { } plan, Progress: not null } placed && Array.Exists(plan.Offsets, double.IsNaN))
        {
            PrepareAnimationOperation();
            MotionOf(core)?.ResolveRangeKeyframes(placed);
        }
    }

    private int TimelineKeyOf(ProgressTimelineKind kind, Node element) =>
        element.IsNull ? ProgressTimeline.NoKey
        : kind == ProgressTimelineKind.Scroll && element.Index == _page.Document.DocumentElement.Index ? ProgressTimeline.ViewportKey : element.Index;

    // A mutable document numbers its nodes again when it is shown.
    private void RefreshTimelineKeys()
    {
        if (_mutable is null)
        {
            return;
        }

        foreach (PageTimeline t in _progressTimelines)
        {
            RefreshTimelineKey(t);
        }
    }

    private void RefreshTimelineKey(PageTimeline t)
    {
        if (_mutable is not null && !t.MutableElement.IsNull)
        {
            t.Progress!.Key = TimelineKeyOf(t.Progress.Kind, _snap!.ToNode(t.MutableElement));
        }
    }

    // The object of a timeline, made when a script first asks for the one a style sheet declared.
    private PageTimeline HandleOf(ProgressTimeline timeline) => timeline.Handle ??= new PageTimeline(this, timeline);

    private Node NodeOfElementKey(int key) => key == ProgressTimeline.NoKey ? default : key >= 0 ? _page.Document.GetNode(key) : AnimationKeys.IsPseudo(key) ? _page.Document.GetNode(AnimationKeys.ElementOf(key)) : default;

    internal Node SubjectOf(PageTimeline timeline) =>
        timeline.Progress is { Kind: ProgressTimelineKind.View } p ? NodeOfElementKey(p.Key) : default;

    internal long? SourceKeyOf(PageTimeline timeline)
    {
        // The source is what holds the box now, with pending style and layout changes applied.
        if (timeline.Progress is not null)
        {
            PrepareAnimationOperation();
        }

        if (timeline.Progress is not { } p || _page.Motion is not { } motion)
        {
            return null;
        }

        int key = p.Kind == ProgressTimelineKind.View ? motion.ScrollerKeyOfElement(p.Key, p.Axis) : p.Key;
        if (key == ProgressTimeline.ViewportKey)
        {
            return 0;
        }

        return key == ProgressTimeline.NoKey ? null : _page.ScrollFrameKeyOf(motion.StyledNodeOf(key));
    }

    internal Node SourceOf(PageTimeline timeline)
    {
        if (timeline.Progress is not { } p)
        {
            return default;
        }

        PrepareAnimationOperation();
        RefreshTimelineKeys();

        int key = p.Kind == ProgressTimelineKind.View ? _page.Motion?.ScrollerKeyOfElement(p.Key, p.Axis) ?? ProgressTimeline.NoKey : p.Key;
        return key == ProgressTimeline.ViewportKey ? _page.Document.DocumentElement : NodeOfElementKey(key);
    }

    private static ProgressBinding NewBinding(AnimationInstance a, ProgressTimeline? timeline)
    {
        var binding = new ProgressBinding { Timeline = timeline, TimelineFromScript = true, DurationAuto = a.DurationAuto };
        AnimationController.KeepTiming(a, binding);
        binding.ScriptStart = a.ScriptRangeStart;
        binding.ScriptEnd = a.ScriptRangeEnd;
        AnimationController.ResolveRange(binding);
        AnimationController.Normalize(a, binding);
        return binding;
    }

    // Web Animations 2, "set the timeline of an animation", where a progress timeline is on either side: the animation keeps how far
    // through its effect it is, or starts where its range does.
    private void SetProgressTimeline(AnimationInstance a, PageTimeline? timeline)
    {
        AnimationController motion = _page.Motion ?? throw new AnimationStateException("The page does not animate.");
        PlayStateKind state = a.PlayState;
        double through = a.EffectEnd == 0 && !double.IsNaN(a.CurrentTime) ? 0 : a.CurrentTime / a.EffectEnd;
        through = double.IsFinite(through) ? through : double.NaN;
        if (timeline is { IsProgressBased: false })
        {
            bool held = double.IsNaN(a.StartTime);
            motion.Unbind(a, a.Progress!, false);
            a.TimelineObject = ReferenceEquals(timeline, DocumentTimeline) ? null : timeline;
            a.TimelineOrigin = timeline.OriginTime;
            a.StartTime = a.HoldTime = double.NaN;
            if (!double.IsNaN(through))
            {
                double current = through * a.EffectEnd;
                if (!held)
                {
                    a.StartTime = a.TimelineTime - (a.Rate == 0 ? 0 : current / a.Rate);
                }

                if (held || a.Rate == 0)
                {
                    a.HoldTime = current;
                }
            }
            else if (a.Pending != PendingKind.None)
            {
                a.HoldTime = 0;
            }
            else if (state != PlayStateKind.Idle)
            {
                a.StartTime = a.TimelineTime;
            }
        }
        else
        {
            ProgressTimeline? progress = timeline is null || ReferenceEquals(timeline, _noTimeline) ? null : timeline.Progress;
            if (!double.IsNaN(a.PendingRate))
            {
                a.Rate = a.PendingRate;
                a.PendingRate = double.NaN;
            }

            bool wasProgress = a.Progress is not null;
            if (a.Progress is { } binding)
            {
                binding.Timeline = progress;
                binding.TimelineFromScript = true;
                AnimationController.ResolveRange(binding);
                AnimationController.Normalize(a, binding);
            }
            else
            {
                a.TimelineObject = null;
                a.TimelineOrigin = 0;
                a.Progress = NewBinding(a, progress);
            }

            a.Progress.AutoAlign = true;
            a.StartTime = a.HoldTime = double.NaN;
            if (timeline is not null && state is PlayStateKind.Running or PlayStateKind.Finished)
            {
                a.SchedulePlay();
            }
            else if (!double.IsNaN(through) && (state == PlayStateKind.Paused || (timeline is null && wasProgress)))
            {
                a.HoldTime = through * a.EffectEnd;
            }
            else if (timeline is null && state is PlayStateKind.Running or PlayStateKind.Finished)
            {
                // Off a document timeline with none to go to, a running animation has a start time and no current time.
                a.StartTime = a.Progress.RangeStart;
            }
        }

        a.UpdateFinishedState(false, false);
        AnimationChanged(a);
    }

    internal void ClearAnimationTimeline(TimedAnimation core)
    {
        if (core is not AnimationInstance a)
        {
            throw new ArgumentException("A transition keeps its timeline.", nameof(core));
        }

        PrepareAnimationOperation(a);
        SetProgressTimeline(a, null);
    }

    internal string RangeOf(TimedAnimation core, bool start)
    {
        PrepareAnimationOperation(core);
        TimelineRangeEdge edge = core.Progress is { } p ? (start ? p.ScriptStart ?? p.Start : p.ScriptEnd ?? p.End)
            : core is AnimationInstance a ? (start ? a.ScriptRangeStart : a.ScriptRangeEnd) ?? default : default;
        return ComputedValueText.RangeEdgeText(edge, start ? 0 : 100);
    }

    internal void SetRange(TimedAnimation core, string value, bool start)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (core is not AnimationInstance a || !StyleComputer.TryParseRangeEdge(value, start, out TimelineRangeEdge edge))
        {
            throw new ArgumentException("The value is not an animation range of this animation.", nameof(value));
        }

        PrepareAnimationOperation(a);
        if (start)
        {
            a.ScriptRangeStart = edge;
        }
        else
        {
            a.ScriptRangeEnd = edge;
        }

        if (a.Progress is { } binding)
        {
            binding.ScriptStart = a.ScriptRangeStart;
            binding.ScriptEnd = a.ScriptRangeEnd;
            AnimationController.UpdateRange(a, binding);
        }

        AnimationChanged(a);
    }
}

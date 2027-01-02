using OneRender.Style;
using OneRender.Tree;

namespace OneRender.Animation;

internal sealed partial class AnimationController
{
    // Named timelines and anonymous ones shared by the animations that name them alike.
    private readonly Dictionary<(ProgressTimelineKind, int, TimelineAxisKind, TimelineAxisKind?, Length, Length), ProgressTimeline> _timelines = new();
    // What a name means to a node, and the last node under a scope that declares it, kept while styles and the tree stay as they are.
    private readonly Dictionary<(int, string), ProgressTimeline?> _lookups = new();
    private readonly Dictionary<(int, string), int> _declarers = new();
    private readonly List<int> _walked = [];
    private (StyledTree? Tree, int Structure, int Styles) _lookupsFor;
    private int _timelinePass;
    private int _searched;

    // More elements than this searched for declarations, until styles or the tree change again, are not searched.
    private const int MaxTimelineSearch = 2_000_000;
    private const int MaxLookups = 200_000;

    /// <summary>The most timelines that style sheets get on one page.</summary>
    internal const int MaxTimelines = 10_000;

    private int _updatePass;
    private int _prunedPass;
    // What an animation gets past that number: a timeline that is never active.
    private ProgressTimeline? _overCap;

    /// <summary>The timelines scripts made, read with the others; the page keeps their keys up to date.</summary>
    internal List<ProgressTimeline> ScriptTimelines { get; } = [];

    /// <summary>Reads one timeline at once, as a script that just made it may ask for its time.</summary>
    internal void Measure(ProgressTimeline timeline)
    {
        if (ReferenceBoxes is ITimelineGeometry geometry && _tree is not null)
        {
            int node = timeline.Key == ProgressTimeline.ViewportKey ? -1 : NodeOfKey(timeline.Key);
            timeline.Measure(geometry, node, timeline.Key == ProgressTimeline.ViewportKey || node >= 0);
        }
    }

    /// <summary>The styled node of an element key, or a negative number.</summary>
    internal int StyledNodeOf(int key) => _tree is null ? -1 : NodeOfKey(key);

    /// <summary>The element key of the scroll container that holds an element's box and scrolls along the axis.</summary>
    internal int ScrollerKeyOfElement(int key, TimelineAxisKind axis)
    {
        int node = NodeOfKey(key);
        return node < 0 ? ProgressTimeline.NoKey : ScrollerKeyOf(node, axis);
    }

    /// <summary>The animations bound to a progress timeline, or bound to none by their style.</summary>
    internal int ProgressCount { get; private set; }

    // Whether only animations on progress timelines are live: they change when the page scrolls or lays out, not with the clock.
    private bool OnlyProgressLive()
    {
        foreach (ElementEffects e in _active)
        {
            if (e.Transitions.Count > 0)
            {
                return false;
            }

            foreach (AnimationInstance a in e.Animations)
            {
                if (a.Progress is null && a.Progressing)
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>
    /// Reads every progress timeline from the page's last layout and moves the attachment ranges with them. True when an animation's time or
    /// timing is not what it was.
    /// </summary>
    internal bool UpdateTimelines()
    {
        if (ProgressCount == 0 && TriggeredCount == 0 && _registry.Count == 0 && ScriptTimelines.Count == 0)
        {
            return false;
        }

        if (ReferenceBoxes is not ITimelineGeometry geometry || _tree is null)
        {
            return false;
        }

        _timelinePass++;
        geometry.BeginPass();

        bool changed = false;
        int bound = 0, triggered = 0;
        foreach (ProgressTimeline made in ScriptTimelines)
        {
            double before = made.Time;
            made.Stamp = _timelinePass;
            Measure(made);
            changed |= !before.Equals(made.Time);
        }

        foreach (KeyValuePair<int, ElementEffects> kv in _effects)
        {
            ElementEffects e = kv.Value;
            foreach (AnimationInstance a in e.Animations)
            {
                if (a.Progress is { } binding)
                {
                    bound++;
                    changed |= Refresh(geometry, e, a, binding);
                }

                if (a.Trigger is { Source: null } trigger)
                {
                    triggered++;
                    changed |= RefreshTrigger(geometry, e, a, trigger);
                }
            }
        }

        ProgressCount = bound;
        _updatePass = _timelinePass;
        foreach (ScriptTrigger trigger in _scriptTriggers)
        {
            triggered += trigger.Animations.Count;
        }

        TriggeredCount = triggered;
        changed |= UpdateScriptTriggers(geometry);

        // Script animations without an element keep their times all the same.
        for (int i = 0; i < _registry.Count; i++)
        {
            if (_registry[i] is AnimationInstance { IsScript: true, Attached: false, Progress: { } binding } a)
            {
                changed |= Refresh(geometry, null, a, binding);
            }
        }

        return changed;
    }

    // Progress animations that no frame has read yet: the host owes them one.
    private bool TimelinesUnread => _updatePass == 0 && ProgressCount > 0;

    // A script may ask for the timeline of an animation its own change has just started, before any frame has read it.
    internal void ResolveTimeline(AnimationInstance a)
    {
        if (a.Progress is not { Timeline: null, TimelineFromScript: false } binding || binding.Named.Kind == TimelineRefKind.None
            || ReferenceBoxes is not ITimelineGeometry geometry || _tree is null)
        {
            return;
        }

        if (a.Home is { } e && e.Animations.Contains(a))
        {
            _timelinePass++;
            Refresh(geometry, e, a, binding, read: !geometry.SamplesAtFrames);
        }
    }

    // Where a script asks about keyframes on ranges before any frame has read the animation's own timeline.
    internal void ResolveRangeKeyframes(AnimationInstance a)
    {
        if (a.Ranged is null || a.Progress is not { TimelineFromScript: true } binding || ReferenceBoxes is not ITimelineGeometry geometry || _tree is null)
        {
            return;
        }

        _timelinePass++;
        Refresh(geometry, null, a, binding);
    }

    // Once a pass for each timeline.
    private void Read(ITimelineGeometry geometry, ProgressTimeline timeline)
    {
        if (timeline.Stamp != _timelinePass)
        {
            timeline.Stamp = _timelinePass;
            int node = timeline.Key == ProgressTimeline.ViewportKey ? -1 : NodeOfKey(timeline.Key);
            timeline.Measure(geometry, node, timeline.Key == ProgressTimeline.ViewportKey || node >= 0);
        }
    }

    private bool Refresh(ITimelineGeometry geometry, ElementEffects? e, AnimationInstance a, ProgressBinding binding, bool read = true)
    {
        ProgressTimeline? timeline = binding.TimelineFromScript || e is null ? binding.Timeline : TimelineFor(e.Key, e.NodeIndex, in binding.Named);
        if (timeline is not null)
        {
            timeline.Seen = _timelinePass;
        }

        if (timeline is not null && read)
        {
            Read(geometry, timeline);
        }

        bool changed = !ReferenceEquals(binding.Timeline, timeline);
        binding.Timeline = timeline;
        TimelineRangeEdge from = binding.ScriptStart ?? binding.Start, to = binding.ScriptEnd ?? binding.End;
        double start = timeline?.Resolve(in from, start: true) ?? 0;
        double end = timeline?.Resolve(in to, start: false) ?? 100;
        changed |= !start.Equals(binding.RangeStart) || !end.Equals(binding.RangeEnd);
        binding.RangeStart = start;
        binding.RangeEnd = end;
        changed |= PlaceRangeKeyframes(e, a, timeline, start, end);
        Normalize(a, binding);
        Align(a, binding);
        double now = a.CurrentTime;
        if (!now.Equals(a.SampledTime))
        {
            // Web Animations 1 section 4.4.15: the timeline moving is what finishes an animation, or takes it back.
            changed = true;
            a.UpdateFinishedState(false, false);
            now = a.CurrentTime;
        }

        a.SampledTime = now;
        return changed;
    }

    /// <summary>Moves an animation's range after a script changed it, from the timeline as last read.</summary>
    internal static void UpdateRange(AnimationInstance a, ProgressBinding binding)
    {
        ResolveRange(binding);
        Normalize(a, binding);
        Align(a, binding);
    }

    // The attachment range on the timeline as last read.
    internal static void ResolveRange(ProgressBinding binding)
    {
        TimelineRangeEdge from = binding.ScriptStart ?? binding.Start, to = binding.ScriptEnd ?? binding.End;
        binding.RangeStart = binding.Timeline?.Resolve(in from, start: true) ?? 0;
        binding.RangeEnd = binding.Timeline?.Resolve(in to, start: false) ?? 100;
    }

    // Web Animations 2, "normalize specified timing": on a progress timeline the whole effect fills the attachment range.
    internal static void Normalize(AnimationInstance a, ProgressBinding binding)
    {
        double length = Math.Max(binding.RangeEnd - binding.RangeStart, 0);
        double iterations = a.Iterations;
        // An endless iteration has no proportion to the others, so it fills the range as an automatic one does.
        if (binding.DurationAuto || double.IsPositiveInfinity(binding.Duration))
        {
            a.Delay = 0;
            a.EndDelay = 0;
            a.Duration = iterations > 0 && !double.IsInfinity(iterations) ? length / iterations : 0;
            return;
        }

        double total = binding.Delay + EffectTiming.ActiveDuration(binding.Duration, iterations) + binding.EndDelay;
        double scale = total > 0 && !double.IsInfinity(total) ? length / total : 0;
        a.Delay = binding.Delay * scale;
        a.EndDelay = binding.EndDelay * scale;
        a.Duration = double.IsInfinity(total) ? 0 : binding.Duration * scale;
    }

    // Keeps the specified timing before a range scales the animation's own numbers.
    internal static void KeepTiming(AnimationInstance a, ProgressBinding binding)
    {
        binding.Delay = a.Delay;
        binding.EndDelay = a.EndDelay;
        binding.Duration = a.Duration;
    }

    // The start time of an animation that follows its range: the start of the range, or its end when it plays backwards.
    private static void Align(AnimationInstance a, ProgressBinding binding)
    {
        if (!binding.AutoAlign || double.IsNaN(a.StartTime) || double.IsNaN(binding.Time))
        {
            return;
        }

        a.StartTime = a.Rate >= 0 ? binding.RangeStart : binding.RangeEnd;
        if (a.Rate != 0)
        {
            a.HoldTime = double.NaN;
        }
    }

    private ProgressTimeline? TimelineFor(int element, int node, in TimelineRef named)
    {
        switch (named.Kind)
        {
            case TimelineRefKind.Scroll:
            {
                // The nearest scroll container is looked for along one physical axis, which is then the one measured; the root and the
                // element itself are measured in their own writing mode.
                TimelineAxisKind? physical = named.Scroller == TimelineScrollerKind.Nearest && ReferenceBoxes is ITimelineGeometry g
                    ? g.PhysicalAxis(node, named.Axis) : null;
                int key = named.Scroller switch
                {
                    TimelineScrollerKind.Root => ProgressTimeline.ViewportKey,
                    TimelineScrollerKind.Self => element,
                    _ => ScrollerKeyOf(node, named.Axis),
                };
                // Where the source would measure that axis by itself, it is left to: its writing mode may change while a script holds
                // the timeline.
                if (physical is { } fixedAxis && ReferenceBoxes is ITimelineGeometry own && key != ProgressTimeline.NoKey
                    && own.OwnAxis(key == ProgressTimeline.ViewportKey ? -1 : NodeOfKey(key), named.Axis) == fixedAxis)
                {
                    physical = null;
                }

                return SharedTimeline(ProgressTimelineKind.Scroll, key, named.Axis, Length.Auto, Length.Auto, physical);
            }

            case TimelineRefKind.View:
                return SharedTimeline(ProgressTimelineKind.View, element, named.Axis, named.InsetStart, named.InsetEnd);
            case TimelineRefKind.Name:
                return Lookup(node, named.Name!);
            default:
                return null;
        }
    }

    private int ScrollerKeyOf(int node, TimelineAxisKind axis)
    {
        int scroller = ReferenceBoxes is ITimelineGeometry g ? g.ScrollerOf(node, axis) : -2;
        return scroller == -1 ? ProgressTimeline.ViewportKey : scroller < 0 ? ProgressTimeline.NoKey : KeyOf(_tree!, scroller);
    }

    private ProgressTimeline SharedTimeline(ProgressTimelineKind kind, int key, TimelineAxisKind axis, Length insetStart, Length insetEnd, TimelineAxisKind? physical = null)
    {
        var at = (kind, key, axis, physical, insetStart, insetEnd);
        if (_timelines.TryGetValue(at, out ProgressTimeline? timeline))
        {
            return timeline;
        }

        if (_timelines.Count >= MaxTimelines && _prunedPass != _timelinePass)
        {
            PruneTimelines();
        }

        if (_timelines.Count >= MaxTimelines)
        {
            return _overCap ??= new ProgressTimeline();
        }

        timeline = new ProgressTimeline { Kind = kind, Key = key, Axis = axis, Physical = physical, InsetStart = insetStart, InsetEnd = insetEnd, Seen = _timelinePass };
        _timelines.Add(at, timeline);
        return timeline;
    }

    // Timelines no animation has used since before the last full reading make room.
    private void PruneTimelines()
    {
        _prunedPass = _timelinePass;
        bool removed = false;
        foreach (var kv in _timelines)
        {
            if (kv.Value.Seen < _updatePass)
            {
                kv.Value.Detach();
                removed |= _timelines.Remove(kv.Key);
            }
        }

        if (removed)
        {
            _lookups.Clear();
        }
    }

    // A timeline scripts may hold follows its element to its new index, as the effects do; those of elements that are gone are dropped.
    private void RemapTimelines(ReadOnlySpan<int> oldToNew)
    {
        var kept = new List<KeyValuePair<(ProgressTimelineKind Kind, int Key, TimelineAxisKind Axis, TimelineAxisKind? Physical, Length Start, Length End), ProgressTimeline>>(_timelines.Count);
        foreach (var kv in _timelines)
        {
            int key = kv.Key.Item2;
            int n = key == ProgressTimeline.ViewportKey || key == ProgressTimeline.NoKey ? key : AnimationKeys.Remap(key, oldToNew);
            if (n == -1 && key != -1)
            {
                kv.Value.Detach();
                continue;
            }

            kv.Value.Key = n;
            kept.Add(new((kv.Key.Item1, n, kv.Key.Item3, kv.Key.Item4, kv.Key.Item5, kv.Key.Item6), kv.Value));
        }

        _timelines.Clear();
        foreach (var kv in kept)
        {
            _timelines[kv.Key] = kv.Value;
        }

        _lookups.Clear();
        _declarers.Clear();
        _triggers.Clear();
        _triggerLookups.Clear();
        _triggerDeclarers.Clear();
        _lookupsFor = default;
    }

    private void ForgetStaleLookups()
    {
        var now = (_tree!, _tree!.StructureEpoch, _tree.TimelineEpoch);
        if (_lookupsFor != now)
        {
            _lookupsFor = now;
            _lookups.Clear();
            _declarers.Clear();
            _triggerLookups.Clear();
            _triggerDeclarers.Clear();
            _searched = 0;
        }
    }

    private TimelineStyle? TimelineStyleOf(int node) => _tree!.Styles[_tree.StyleOf(node)].Timelines;

    private bool Declares(int node, string name) =>
        IsAnimatable(_tree!.KindOf(node)) && TimelineStyleOf(node) is { } style
        && (Array.LastIndexOf(style.ScrollNames, name) >= 0 || Array.LastIndexOf(style.ViewNames, name) >= 0);

    // The timeline a node declares under the name: the later declaration wins, and a scroll timeline over a view timeline (§4.2).
    private ProgressTimeline? Declared(int node, string name)
    {
        if (!Declares(node, name))
        {
            return null;
        }

        TimelineStyle style = TimelineStyleOf(node)!;
        int i = Array.LastIndexOf(style.ScrollNames, name);
        if (i >= 0)
        {
            // A box the engine made for a part of an element, such as a file input's button, reports the element as its source.
            int source = _tree!.SourceIndexOf(node) < 0 && _tree.PseudoTargetOf(node) == Interaction.PseudoElementTarget.None ? _tree.ParentOf(node) : node;
            return SharedTimeline(ProgressTimelineKind.Scroll, KeyOf(_tree, source), style.ScrollAxes[i % style.ScrollAxes.Length], Length.Auto, Length.Auto);
        }

        i = Array.LastIndexOf(style.ViewNames, name);
        (Length start, Length end) = style.ViewInsets[i % style.ViewInsets.Length];
        return SharedTimeline(ProgressTimelineKind.View, KeyOf(_tree!, node), style.ViewAxes[i % style.ViewAxes.Length], start, end);
    }

    // Scroll-driven Animations 1 §4.2: the element's own declaration; else, where it scopes the name or is the root, the last one among its
    // descendants; else what its parent finds. Every node passed on the way up finds the same, so each is asked once.
    private ProgressTimeline? Lookup(int node, string name)
    {
        StyledTree tree = _tree!;
        ForgetStaleLookups();

        if (_lookups.TryGetValue((node, name), out ProgressTimeline? found))
        {
            return found;
        }

        _walked.Clear();
        for (int i = node; i >= 0 && _searched++ < MaxTimelineSearch; i = tree.ParentOf(i))
        {
            if (i != node && _lookups.TryGetValue((i, name), out found))
            {
                break;
            }

            _walked.Add(i);
            if (Declared(i, name) is { } own)
            {
                found = own;
                break;
            }

            if (tree.ParentOf(i) < 0 || TimelineStyleOf(i)?.Scopes(name) == true)
            {
                int last = LastDeclaredUnder(i, name);
                found = last < 0 ? null : Declared(last, name);
                break;
            }
        }

        _lookups[(node, name)] = found;
        for (int k = 1; k < _walked.Count && _lookups.Count < MaxLookups; k++)
        {
            _lookups[(_walked[k], name)] = found;
        }

        return found;
    }

    private int LastDeclaredUnder(int scope, string name)
    {
        if (_declarers.TryGetValue((scope, name), out int known))
        {
            return known;
        }

        StyledTree tree = _tree!;
        int found = -1;
        int i = tree.FirstChildOf(scope);
        while (i >= 0 && _searched++ < MaxTimelineSearch)
        {
            if (Declares(i, name))
            {
                found = i;
            }

            int next = tree.FirstChildOf(i);
            while (next < 0 && i != scope)
            {
                next = tree.NextSiblingOf(i);
                if (next < 0)
                {
                    i = tree.ParentOf(i);
                }
            }

            i = next;
        }

        _declarers[(scope, name)] = found;
        return found;
    }

    // Before the style writes an animation's timing again: back to the timing as written, and off the timeline where the style names none.
    private void LeaveTimelineTiming(AnimationInstance a, TimelineStyle? style, int index)
    {
        if (a.Progress is not { } binding)
        {
            return;
        }

        if (NamedTimeline(style, index).Kind == TimelineRefKind.Auto && !binding.TimelineFromScript)
        {
            Unbind(a, binding, timingWritten: false);
        }
        else
        {
            a.Delay = binding.Delay;
            a.EndDelay = binding.EndDelay;
            a.Duration = binding.Duration;
        }
    }

    private static TimelineRef NamedTimeline(TimelineStyle? style, int index) =>
        style is null ? TimelineRef.Auto : style.Timelines[index % style.Timelines.Length];

    // Gives a CSS animation the timeline and range its style names at this place of animation-name, or takes them away again.
    private void BindTimeline(AnimationInstance a, TimelineStyle? style, int index, bool durationAuto)
    {
        TimelineRef named = NamedTimeline(style, index);
        ProgressBinding? binding = a.Progress;
        if (binding is null ? named.Kind == TimelineRefKind.Auto || a.TimelineSetByScript : named.Kind == TimelineRefKind.Auto && !binding.TimelineFromScript)
        {
            return;
        }

        if (binding is null)
        {
            binding = new ProgressBinding { DurationAuto = durationAuto };
            KeepTiming(a, binding);
            binding.ScriptStart = a.ScriptRangeStart;
            binding.ScriptEnd = a.ScriptRangeEnd;
            a.Progress = binding;
            ProgressCount++;
            if (!double.IsNaN(a.StartTime))
            {
                a.StartTime = 0;
            }
        }
        else
        {
            binding.DurationAuto = durationAuto;
            KeepTiming(a, binding);

            // Another timeline gives the animation its time a frame later (Web Animations 2, "set the timeline of an animation").
            if (!binding.TimelineFromScript && !binding.Named.Equals(named) && a.CssRunning && a.PlayState == PlayStateKind.Running)
            {
                a.SchedulePlay();
            }
        }

        // A timeline and a range that a script set stay (CSS Animations 2 section 2).
        binding.Named = named;
        binding.Start = style is null ? default : style.RangeStart[index % style.RangeStart.Length];
        binding.End = style is null ? default : style.RangeEnd[index % style.RangeEnd.Length];
        Normalize(a, binding);
    }

    // Back on the document's clock: the animation keeps how far through it was.
    internal void Unbind(AnimationInstance a, ProgressBinding binding, bool timingWritten)
    {
        double fraction = a.CurrentTime / a.EffectEnd;
        a.Progress = null;
        PlaceRangeKeyframes(null, a, null, 0, 0);
        if (!timingWritten)
        {
            a.Delay = binding.Delay;
            a.EndDelay = binding.EndDelay;
            a.Duration = binding.Duration;
        }

        double current = double.IsFinite(fraction) ? fraction * a.EffectEnd : 0;
        if (!double.IsNaN(a.HoldTime))
        {
            a.HoldTime = current;
        }
        else if (!double.IsNaN(a.StartTime))
        {
            a.StartTime = Clock - a.TimelineOrigin - (a.Rate == 0 ? 0 : current / a.Rate);
        }
        else if (a.Pending != PendingKind.None)
        {
            a.HoldTime = 0;
        }
    }

    // CSS Animations 2 §5.1: on a progress timeline a scroll can cross any phase boundary in either direction.
    private void EmitProgressEvents(ElementEffects e, AnimationInstance a, in EffectSample s)
    {
        double active = EffectTiming.ActiveDuration(a.Duration, a.Iterations);
        double first = Math.Max(Math.Min(-a.Delay, active), 0);
        if (s.Phase == EffectPhase.Idle)
        {
            EmitIdle(e, a, first);
            return;
        }

        EffectPhase was = a.EventPhase == EffectPhase.Idle ? EffectPhase.Before : a.EventPhase;
        EffectPhase now = s.Phase;
        if (was != now)
        {
            a.EventPhase = now;
            if (was == EffectPhase.Before)
            {
                Emit(MotionEventKind.AnimationStart, e.Key, a.Name, first, Clock, a.Order, a);
                if (now == EffectPhase.After)
                {
                    Emit(MotionEventKind.AnimationEnd, e.Key, a.Name, active, Clock, a.Order, a);
                }
            }
            else if (was == EffectPhase.After)
            {
                Emit(MotionEventKind.AnimationStart, e.Key, a.Name, active, Clock, a.Order, a);
                if (now == EffectPhase.Before)
                {
                    Emit(MotionEventKind.AnimationEnd, e.Key, a.Name, first, Clock, a.Order, a);
                }
            }
            else
            {
                Emit(MotionEventKind.AnimationEnd, e.Key, a.Name, now == EffectPhase.Before ? first : active, Clock, a.Order, a);
            }
        }
        else if (now == EffectPhase.Active && s.Iteration != a.LastIteration)
        {
            Emit(MotionEventKind.AnimationIteration, e.Key, a.Name, s.Iteration * a.Duration, Clock, a.Order, a);
        }

        a.LastIteration = s.Iteration;

        // A triggered animation on the document's timeline comes to rest at either end, and then asks for no more frames.
        a.Finished = a.Progress is null && (s.Phase == EffectPhase.After || a.PlayState == PlayStateKind.Finished);
    }
}

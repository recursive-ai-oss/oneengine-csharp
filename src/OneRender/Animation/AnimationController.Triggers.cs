using OneRender.Interaction;
using OneRender.Style;
using OneRender.Tree;

namespace OneRender.Animation;

// Timeline triggers (Animation Triggers 1): an animation that names one is held at its start until its timeline enters the trigger's
// activation range, and acts again when the timeline leaves the active range.
internal sealed partial class AnimationController
{
    /// <summary>The most trigger declarations in use at once on a page; an animation naming another one is never triggered.</summary>
    internal const int MaxTriggers = 10_000;

    // By the element that declares the trigger and the trigger's name, so that a renamed list hands no state on.
    private readonly Dictionary<(int, string), TriggerState> _triggers = new();
    private readonly Dictionary<(int, string), int> _triggerLookups = new();
    private readonly Dictionary<(int, string), int> _triggerDeclarers = new();
    private int _triggersPrunedPass;

    /// <summary>The animations that have an <c>animation-trigger</c>.</summary>
    internal int TriggeredCount { get; private set; }

    // Gives a CSS animation the trigger its style names at this place of animation-name, or takes it away again.
    private void BindTrigger(AnimationInstance a, TimelineStyle? style, int index, bool created)
    {
        // A script's trigger stays over what the style says.
        if (a.Trigger?.Source is not null)
        {
            return;
        }

        TriggerUse use = style is null ? default : style.AnimationTriggers[index % style.AnimationTriggers.Length];
        if (use.Name is null)
        {
            if (a.Trigger is { } old)
            {
                a.Trigger = null;
                if (IsHeld(a, old) && a.CssRunning)
                {
                    a.StartTime = Clock - a.TimelineOrigin;
                    a.HoldTime = double.NaN;
                }
            }

            return;
        }

        if (a.Trigger is { } binding)
        {
            binding.Use = use;
            return;
        }

        a.Trigger = binding = new TriggerBinding { Use = use };
        TriggeredCount++;
        if (created && a.Progress is null)
        {
            binding.Awaiting = true;
            a.StartTime = double.NaN;
            a.HoldTime = 0;

            // It waits for its trigger, not for the next frame.
            a.Pending = PendingKind.None;
            a.StartUnreported = false;
        }
    }

    // Not yet triggered, and not moved by a script since.
    private static bool IsHeld(AnimationInstance a, TriggerBinding binding) =>
        binding.Awaiting && a.HoldTime == 0 && double.IsNaN(a.StartTime);

    // Reads the trigger an animation listens to and does what it says when it has changed. True when the animation was acted on.
    private bool RefreshTrigger(ITimelineGeometry geometry, ElementEffects e, AnimationInstance a, TriggerBinding binding)
    {
        ForgetStaleLookups();
        int declarer = TriggerDeclarer(e.NodeIndex, binding.Use.Name!);
        if (declarer < 0)
        {
            // Nothing declares it now: the animation is left as it is, and a declaration made later counts as new to it.
            binding.Applied = false;
            return false;
        }

        TimelineStyle style = TimelineStyleOf(declarer)!;
        int index = Array.LastIndexOf(style.TriggerNames, binding.Use.Name);
        var at = (KeyOf(_tree!, declarer), binding.Use.Name!);
        if (!_triggers.TryGetValue(at, out TriggerState? state))
        {
            // Once a pass: a page past the number would otherwise search every state for every animation.
            if (_triggers.Count >= MaxTriggers && _triggersPrunedPass != _timelinePass)
            {
                _triggersPrunedPass = _timelinePass;
                PruneTriggers();
            }

            if (_triggers.Count >= MaxTriggers)
            {
                return false;
            }

            _triggers.Add(at, state = new TriggerState { Stamp = _timelinePass });
        }

        if (state.Stamp != _timelinePass && state.Stamp < _updatePass)
        {
            state.Active = false;
        }

        if (state.Evaluated != _timelinePass)
        {
            state.Evaluated = _timelinePass;
            Evaluate(geometry, state, declarer, at.Item1, style, index);
        }

        state.Stamp = _timelinePass;
        if (!Act(a, binding, state.Active))
        {
            return false;
        }

        if (!_active.Contains(e))
        {
            _active.Add(e);
        }

        return true;
    }

    private void Evaluate(ITimelineGeometry geometry, TriggerState state, int node, int key, TimelineStyle style, int index)
    {
        TimelineRef source = style.TriggerSources[index % style.TriggerSources.Length];
        if (source.Kind == TimelineRefKind.Auto)
        {
            // The document's timeline is inside its range from the start.
            state.Active = true;
            return;
        }

        ProgressTimeline? timeline = TimelineFor(key, node, in source);
        if (timeline is null)
        {
            return;
        }

        Read(geometry, timeline);
        if (!timeline.Active)
        {
            return;
        }

        state.Active = InTriggerRange(
            timeline, state.Active,
            style.ActivationStart[index % style.ActivationStart.Length], style.ActivationEnd[index % style.ActivationEnd.Length],
            style.ActiveStart[index % style.ActiveStart.Length], style.ActiveEnd[index % style.ActiveEnd.Length]);
    }

    // Whether the trigger is active: it activates inside the activation range and stays so while inside the active range.
    private static bool InTriggerRange(
        ProgressTimeline timeline, bool active, in TimelineRangeEdge startEdge, in TimelineRangeEdge endEdge, in TimelineRangeEdge from, in TimelineRangeEdge to)
    {
        const double Rounding = 1e-6;
        double time = timeline.Current;
        double start = timeline.Resolve(in startEdge, start: true), end = timeline.Resolve(in endEdge, start: false);
        if (!active)
        {
            return time >= start - Rounding && time <= end + Rounding;
        }

        // The active range holds the activation range (section 3.1).
        double low = from.Range == TimelineRangeName.Auto ? start : Math.Min(start, timeline.Resolve(in from, start: true));
        double high = to.Range == TimelineRangeName.Auto ? end : Math.Max(end, timeline.Resolve(in to, start: false));
        return time >= low - Rounding && time <= high + Rounding;
    }

    // Does what the trigger's state asks of an animation that has not heard of it. True when the animation was acted on.
    private bool Act(AnimationInstance a, TriggerBinding binding, bool active)
    {
        if (active == binding.Applied)
        {
            return false;
        }

        binding.Applied = active;
        TriggerAction action = active ? binding.Use.Enter : binding.Use.Exit;
        if (action == TriggerAction.None)
        {
            return false;
        }

        Apply(a, binding, action);
        EffectsMayChange();
        return true;
    }

    // The table of Animation Triggers 1 section 2.1; play leaves a finished animation where it is, as the WPT tests expect.
    private static void Apply(AnimationInstance a, TriggerBinding binding, TriggerAction action)
    {
        bool held = IsHeld(a, binding);
        binding.Awaiting = false;
        binding.Rewound = false;
        PlayStateKind state = a.PlayState;
        bool stopped = state is PlayStateKind.Idle or PlayStateKind.Paused;
        double rate = Math.Abs(a.EffectiveRate);
        try
        {
            switch (action)
            {
                case TriggerAction.Play or TriggerAction.PlayOnce when stopped:
                    a.Play(true);
                    break;
                // These two turn a finished animation round but never start it over (Animation Triggers 1 section 5.1).
                case TriggerAction.PlayForwards:
                    Turn(a, rate, state);
                    break;
                case TriggerAction.PlayBackwards:
                    Turn(a, -rate, state);
                    break;
                case TriggerAction.Pause when state == PlayStateKind.Running:
                    a.Pause();
                    break;
                case TriggerAction.Reset when state != PlayStateKind.Idle && !held:
                    a.SetCurrentTime(0);
                    a.Pause();

                    // At once: a frame's wait would move it off its start.
                    if (a.Progress is null)
                    {
                        a.RunPendingTask();
                        binding.Rewound = true;
                    }

                    break;
                case TriggerAction.Replay:
                    if (state != PlayStateKind.Idle)
                    {
                        a.SetCurrentTime(0);
                    }

                    a.Play(true);
                    break;
                default:
                    binding.Awaiting = held;
                    break;
            }
        }
        catch (AnimationStateException)
        {
            // An infinite animation cannot be played backwards from its end; it stays as it is.
        }
    }

    /// <summary>
    /// Acts on the triggers as soon as a scroll has happened, before its events are sent: what a listener reads then already shows what
    /// the scroll did to the animations, as of the frame it was made in.
    /// </summary>
    internal void UpdateTriggersNow()
    {
        if (TriggeredCount == 0 || ReferenceBoxes is not ITimelineGeometry geometry || _tree is null)
        {
            return;
        }

        _timelinePass++;
        geometry.BeginPass();
        foreach (KeyValuePair<int, ElementEffects> kv in _effects)
        {
            foreach (AnimationInstance a in kv.Value.Animations)
            {
                if (a.Trigger is { Source: null } trigger && RefreshTrigger(geometry, kv.Value, a, trigger))
                {
                    ReadyNow(a);
                }
            }
        }

        UpdateScriptTriggers(geometry, ready: true);
    }

    // Completes what an action left waiting for a frame, at the time of the frame on screen.
    private static void ReadyNow(AnimationInstance a)
    {
        if (a.Progress is null)
        {
            a.RunPendingTask();
        }
    }

    private static void Turn(AnimationInstance a, double rate, PlayStateKind state)
    {
        if (state != PlayStateKind.Finished)
        {
            a.UpdatePlaybackRate(rate);
            a.Play(true);
            return;
        }

        // From where it stands, not from the time that has run on past its end.
        double at = a.CurrentTime;
        a.UpdatePlaybackRate(rate);
        a.SetCurrentTime(at);
        a.Play(false);
    }

    private void PruneTriggers()
    {
        foreach (var kv in _triggers)
        {
            if (kv.Value.Stamp < _updatePass)
            {
                _triggers.Remove(kv.Key);
            }
        }
    }

    private int TriggerIndex(int node, string name) =>
        IsAnimatable(_tree!.KindOf(node)) && TimelineStyleOf(node) is { } style ? Array.LastIndexOf(style.TriggerNames, name) : -1;

    // Animation Triggers 1 section 2.3, matched as timeline names are: the element's own declaration; else, where it scopes the name or is
    // the root, the last one in tree order below it that no inner scope holds; else what its parent finds.
    private int TriggerDeclarer(int node, string name)
    {
        if (_triggerLookups.TryGetValue((node, name), out int found))
        {
            return found;
        }

        StyledTree tree = _tree!;
        found = -1;
        _walked.Clear();
        for (int i = node; i >= 0 && _searched++ < MaxTimelineSearch; i = tree.ParentOf(i))
        {
            if (i != node && _triggerLookups.TryGetValue((i, name), out int known))
            {
                found = known;
                break;
            }

            _walked.Add(i);
            if (TriggerIndex(i, name) >= 0)
            {
                found = i;
                break;
            }

            if (tree.ParentOf(i) < 0 || TimelineStyleOf(i)?.ScopesTrigger(name) == true)
            {
                found = LastTriggerUnder(i, name);
                break;
            }
        }

        _triggerLookups[(node, name)] = found;
        for (int k = 1; k < _walked.Count && _triggerLookups.Count < MaxLookups; k++)
        {
            _triggerLookups[(_walked[k], name)] = found;
        }

        return found;
    }

    private int LastTriggerUnder(int scope, string name)
    {
        if (_triggerDeclarers.TryGetValue((scope, name), out int known))
        {
            return known;
        }

        StyledTree tree = _tree!;
        int found = -1;
        int i = tree.FirstChildOf(scope);
        while (i >= 0 && _searched++ < MaxTimelineSearch)
        {
            bool scoped = TimelineStyleOf(i)?.ScopesTrigger(name) == true;
            if (!scoped && TriggerIndex(i, name) >= 0)
            {
                found = i;
            }

            int next = scoped ? -1 : tree.FirstChildOf(i);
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

        _triggerDeclarers[(scope, name)] = found;
        return found;
    }
}

/// <summary>What ties one animation to its trigger.</summary>
internal sealed class TriggerBinding
{
    public TriggerUse Use;

    /// <summary>The script's trigger; null for one the style names.</summary>
    public ScriptTrigger? Source;

    /// <summary>The animation was made with its trigger and nothing has started it: it has no effect before its start.</summary>
    public bool Awaiting;

    /// <summary>A <c>reset</c> put it back at its start, where it counts as not yet begun.</summary>
    public bool Rewound;

    /// <summary>The state of the trigger the animation last acted on.</summary>
    public bool Applied;
}

internal sealed class TriggerState
{
    public bool Active;
    public int Stamp;
    public int Evaluated;
}

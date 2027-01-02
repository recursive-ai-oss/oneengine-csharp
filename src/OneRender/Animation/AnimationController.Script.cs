using OneRender.Interaction;
using OneRender.Style;
using OneRender.Tree;
using RecursiveAI.OneHtml.Css;

namespace OneRender.Animation;

/// <summary>A keyframe of a script effect after the specification's offset processing (Web Animations 1 §6.5).</summary>
internal sealed class ScriptKeyframe
{
    public double Offset;

    /// <summary>The timeline range and percentage of a keyframe written on one; its offset is then NaN.</summary>
    public (TimelineRangeName Range, double Percent) Range;
    public EasingFunction? Easing;
    public AnimationComposite? Composite;
    public StyleDeclaration Declaration = new();

    /// <summary>The custom properties the keyframe sets, as written.</summary>
    public List<KeyValuePair<string, string>> Custom = [];

    /// <summary>A value is computed from the parent or from the element's other values.</summary>
    public bool ContextBound;

    /// <summary>Every declaration as written, kept when one is flow-relative and so depends on the element's writing mode.</summary>
    public List<KeyValuePair<string, string>>? Written;
}

internal sealed partial class AnimationController
{
    /// <summary>Most script animations one page holds at once.</summary>
    public const int MaxScriptAnimations = 65_536;

    /// <summary>Most script animations one element holds at once.</summary>
    public const int MaxScriptAnimationsPerElement = 512;

    /// <summary>Most playback notifications waiting to be taken; later ones are dropped.</summary>
    public const int MaxNotifications = 65_536;

    private readonly List<TimedAnimation> _registry = [];
    private readonly List<TimedAnimation> _pendingTasks = [];
    private readonly List<TimedAnimation> _microtasks = [];
    private readonly List<ElementEffects> _replaceDirty = [];
    private PlaybackNotification[] _notes = new PlaybackNotification[16];
    private int _noteCount;
    private int _noteSequence;
    private bool _notesSorted = true;

    /// <summary>The host's clock as of the last tick or style recalculation; the document timeline's time plus its origin.</summary>
    public double Clock { get; private set; }

    /// <summary>Moves the clock forward (never back).</summary>
    public void AdvanceClock(double now)
    {
        if (now > Clock)
        {
            Clock = now;
        }
    }

    /// <summary>True while an animation waits for the next frame or a notification waits to be taken.</summary>
    public bool HasPendingWork => _pendingTasks.Count > _parkedTasks || _microtasks.Count > 0;

    // The tasks the last frame left waiting for an inactive timeline: a layout or a scroll gives it a time, not another frame.
    private int _parkedTasks;

    /// <summary>The number of notifications waiting to be taken.</summary>
    public int NotificationCount => _noteCount;

    /// <summary>The script animations the page holds.</summary>
    public int ScriptAnimationCount { get; private set; }

    /// <summary>Forgets the changed nodes after the page took them (script operations consume them at once).</summary>
    internal void ClearChanges()
    {
        _changedCount = 0;
        _compositorCount = 0;
    }

    /// <summary>The next number of the creation order that decides composite order among script animations.</summary>
    internal int NextOrder() => _order++;

    // ------------------------------------------------------------------------------------------------------------ queues

    internal void AddPending(TimedAnimation a)
    {
        _parkedTasks = 0;
        if (!a.InPendingList)
        {
            a.InPendingList = true;
            _pendingTasks.Add(a);
        }
    }

    internal void AddMicrotask(TimedAnimation a) => _microtasks.Add(a);

    /// <summary>The microtask checkpoint: finish notifications the specification defers until the current script finished.</summary>
    public void RunMicrotasks()
    {
        for (int i = 0; i < _microtasks.Count; i++)
        {
            TimedAnimation a = _microtasks[i];
            if (a.FinishMicrotask)
            {
                a.FinishMicrotask = false;
                a.RunFinishNotification();
            }
        }

        _microtasks.Clear();
    }

    internal void Enqueue(PlaybackNotificationKind kind, TimedAnimation animation, double currentTime, double timelineTime, double scheduled)
    {
        if (animation.Handle is null || _noteCount >= MaxNotifications)
        {
            return;
        }

        if (_noteCount == _notes.Length)
        {
            Array.Resize(ref _notes, _notes.Length * 2);
        }

        _notes[_noteCount++] = new PlaybackNotification { Kind = kind, Animation = animation, CurrentTime = currentTime, TimelineTime = timelineTime, ScheduledTime = double.IsNaN(scheduled) ? Clock : scheduled, Sequence = _noteSequence++ };
        _notesSorted = false;
    }

    private static readonly Comparison<PlaybackNotification> NoteOrder = static (a, b) =>
    {
        int c = a.ScheduledTime.CompareTo(b.ScheduledTime);
        return c != 0 ? c : a.Sequence.CompareTo(b.Sequence);
    };

    /// <summary>
    /// Takes the next notification in the order of the times they were scheduled for (Web Animations 1 §4.4.18.1), after running the
    /// microtask checkpoint.
    /// </summary>
    public bool TryDequeueNotification(out PlaybackNotification note)
    {
        RunMicrotasks();
        if (_noteCount == 0)
        {
            note = default;
            return false;
        }

        if (!_notesSorted)
        {
            new Span<PlaybackNotification>(_notes, 0, _noteCount).Sort(NoteOrder);
            _notesSorted = true;
        }

        note = _notes[0];
        Array.Copy(_notes, 1, _notes, 0, _noteCount - 1);
        _notes[--_noteCount] = default;
        return true;
    }

    // ------------------------------------------------------------------------------------------------------------ registry

    internal void Register(TimedAnimation a)
    {
        if (!a.Registered)
        {
            a.Registered = true;
            _registry.Add(a);
            if (a is AnimationInstance { IsScript: true })
            {
                ScriptAnimationCount++;
            }
        }
    }

    internal void Unregister(TimedAnimation a)
    {
        if (a.Registered)
        {
            a.Registered = false;
            _registry.Remove(a);
            if (a is AnimationInstance { IsScript: true })
            {
                ScriptAnimationCount--;
            }
        }
    }

    // ------------------------------------------------------------------------------------------------------------ frame step

    /// <summary>
    /// Runs the tasks that wait for a frame, with the current time of each timeline as their ready time (Web Animations 1 §4.4.8, §4.4.9).
    /// </summary>
    internal void RunPendingTasks()
    {
        if (_pendingTasks.Count == 0)
        {
            return;
        }

        int waiting = 0;
        for (int i = 0; i < _pendingTasks.Count; i++)
        {
            TimedAnimation t = _pendingTasks[i];

            // An animation whose progress timeline is inactive stays pending until the timeline has a time.
            if (t.Progress is { } p && double.IsNaN(p.Time) && t.Pending != PendingKind.None)
            {
                _pendingTasks[waiting++] = t;
                continue;
            }

            t.InPendingList = false;
            t.RunPendingTask();
        }

        _pendingTasks.RemoveRange(waiting, _pendingTasks.Count - waiting);
        _parkedTasks = waiting;
    }

    // Web Animations 1 §4.4.18 "update animations and send events", without the dispatching: tasks that waited for the first frame run,
    // finished states update, replaced animations go, and animations with no effect leave the element.
    private MotionLevel RunFrameStep()
    {
        MotionLevel level = MotionLevel.None;
        RunPendingTasks();

        for (int i = 0; i < _registry.Count; i++)
        {
            _registry[i].UpdateFinishedState(false, true);
        }

        RunMicrotasks();
        if (ScriptAnimationCount > 0)
        {
            RemoveReplaced();
            for (int i = _registry.Count - 1; i >= 0; i--)
            {
                if (_registry[i] is AnimationInstance { IsScript: true } a && !IsRelevant(a))
                {
                    DetachScript(a);
                    level = MotionLevel.Layout;
                }
            }
        }

        return level;
    }

    // ------------------------------------------------------------------------------------------------------------ relevance and replace

    private static EffectSample SampleOf(AnimationInstance a) =>
        EffectTiming.Sample(a.CurrentTime, a.Delay, a.Duration, a.Iterations, a.Direction, a.Fill, a.EndDelay, a.IterationStart, a.Rate < 0, a.AtTimelineBoundary);

    /// <summary>Web Animations 1 §4.5.6: the effect is current or in effect, and the animation was not replaced.</summary>
    internal static bool IsRelevant(AnimationInstance a)
    {
        if (a.Replace == ReplaceStateKind.Removed)
        {
            return false;
        }

        // A CSS animation is pending only as far as script sees (its times already run), so its phase decides.
        if (a.IsScript && a.Pending != PendingKind.None)
        {
            return true;
        }

        // Web Animations 2: a progress timeline can run back, so the animation stays current while it is not idle.
        if (a.Progress is not null && a.PlayState != PlayStateKind.Idle)
        {
            return true;
        }

        EffectSample s = SampleOf(a);
        if (s.InEffect)
        {
            return true;
        }

        bool current = (s.Phase == EffectPhase.Active && a.PlayState != PlayStateKind.Finished)
            || (a.Rate > 0 && s.Phase == EffectPhase.Before)
            || (a.Rate < 0 && s.Phase == EffectPhase.After);
        return current;
    }

    private static bool Replaceable(AnimationInstance b) =>
        b.IsScript && b.Progress is null && b.Replace != ReplaceStateKind.Removed && b.PlayState == PlayStateKind.Finished && SampleOf(b).InEffect;

    private static bool HasTrack(AnimationInstance b, PropertyId id)
    {
        foreach (PropertyTrack t in b.Tracks)
        {
            if (t.Property == id)
            {
                return true;
            }
        }

        return false;
    }

    // Web Animations 1 §5.5.2: a finished, filling script animation whose every property is also driven by a finished, filling animation of
    // higher composite order is removed. Elements are looked at when one of their animations finished.
    private void RemoveReplaced()
    {
        for (int i = 0; i < _registry.Count; i++)
        {
            if (_registry[i] is AnimationInstance { IsScript: true, Attached: true, ReplaceScanned: false } a && a.PlayState == PlayStateKind.Finished
                && _effects.TryGetValue(a.Key, out ElementEffects? e) && !e.ReplaceDirty)
            {
                a.ReplaceScanned = true;
                e.ReplaceDirty = true;
                _replaceDirty.Add(e);
            }
        }

        for (int k = 0; k < _replaceDirty.Count; k++)
        {
            ElementEffects e = _replaceDirty[k];
            e.ReplaceDirty = false;
            List<AnimationInstance> list = e.Animations;
            for (int i = 0; i < list.Count; i++)
            {
                AnimationInstance a = list[i];
                if (!a.IsScript || a.Replace != ReplaceStateKind.Active || !Replaceable(a))
                {
                    continue;
                }

                bool replaced = true;
                foreach (PropertyTrack track in a.Tracks)
                {
                    bool covered = false;
                    for (int j = i + 1; j < list.Count && !covered; j++)
                    {
                        covered = Replaceable(list[j]) && HasTrack(list[j], track.Property);
                    }

                    if (!covered)
                    {
                        replaced = false;
                        break;
                    }
                }

                if (replaced)
                {
                    a.Replace = ReplaceStateKind.Removed;
                    Enqueue(PlaybackNotificationKind.Remove, a, a.CurrentTime, a.TimelineTime, Clock);
                }
            }
        }

        _replaceDirty.Clear();
    }

    // ------------------------------------------------------------------------------------------------------------ attaching script animations

    internal int NodeOf(int key) => NodeOfKey(key);

    // Whether the element an effect applies to lies in the skipped contents of a content-visibility box.
    internal bool InSkippedContents(int key)
    {
        if (_tree is null || NodeOfKey(key) is not (>= 0 and int node))
        {
            return false;
        }

        for (StyledNode a = _tree.Make(node).Parent; !a.IsNull; a = a.Parent)
        {
            if (a.Values.SkipsContents || a.Values.AutoSkipped)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Lists the script animations whose element the page has not placed them on.</summary>
    internal void CollectUnplaced(List<AnimationInstance> into)
    {
        foreach (TimedAnimation t in _registry)
        {
            if (t is AnimationInstance { IsScript: true, WaitingNode.IsNull: false } a)
            {
                into.Add(a);
            }
        }
    }

    private int NodeOfKey(int key)
    {
        StyledTree? tree = _tree;
        if (tree is null || key == -1)
        {
            return -1;
        }

        int index;
        if (AnimationKeys.IsPseudo(key))
        {
            StyledNode owner = tree.FindBySource(AnimationKeys.ElementOf(key));
            if (owner.IsNull)
            {
                return -1;
            }

            StyledNode box = tree.FindPseudoBox(owner, AnimationKeys.PseudoOf(key));
            return box.IsNull ? -1 : box.Index;
        }

        if (key >= 0)
        {
            StyledNode n = tree.FindBySource(key);
            index = n.IsNull ? tree.SvgMotionNodeOf(key) : n.Index;
            if (index < 0)
            {
                return -1;
            }
        }
        else
        {
            index = -2 - key;
        }

        return index < tree.Count && IsAnimatable(tree.KindOf(index)) ? index : -1;
    }

    /// <summary>
    /// Brings a script animation in line with what it is now: relevant animations take their place in the element's effect list, others leave
    /// it, and the element is sampled again. Call it after any operation on the animation.
    /// </summary>
    internal void Reconcile(TimedAnimation t)
    {
        EffectsMayChange();
        if (t is AnimationInstance { IsScript: true } a)
        {
            if (IsRelevant(a))
            {
                Register(a);
                if (!a.Attached)
                {
                    AttachScript(a);
                }
                else if (_effects.TryGetValue(a.Key, out ElementEffects? e))
                {
                    SampleElement(e, Clock, true);
                    AddChanged(e.NodeIndex);
                    // The boxes of what inherits from it may not have been told of the rows it follows with: an animation that took
                    // its place before a change of style gave them out while nothing was looking.
                    foreach (int follower in e.FollowerNodes)
                    {
                        AddChanged(follower);
                    }

                    _opsLevel = MotionLevel.Layout;
                    if (!_active.Contains(e))
                    {
                        _active.Add(e);
                    }
                }
            }
            else if (a.Registered)
            {
                DetachScript(a);
            }

            return;
        }

        if (t.Handle is not null && t.PlayState != PlayStateKind.Idle)
        {
            Register(t);
        }

        if (_effects.TryGetValue(t.Key, out ElementEffects? ce))
        {
            // A finished transition left the element's list; one script plays again takes its place back, unless a newer one has it.
            if (t is TransitionInstance again && again.PlayState is PlayStateKind.Running or PlayStateKind.Paused && !HasTransitionLike(ce, again))
            {
                ce.Transitions.Add(again);
                RebuildTouched(ce);
            }

            // A finished animation given a later end is sampled by the frames again, which report its new phase (CSS Animations 1 section 4.2).
            if (t is AnimationInstance revived)
            {
                revived.Finished = false;
            }

            SampleElement(ce, Clock, true);
            AddChanged(ce.NodeIndex);
            _opsLevel = MotionLevel.Layout;
            if (!_active.Contains(ce))
            {
                _active.Add(ce);
            }
        }
    }

    private static bool HasTransitionLike(ElementEffects e, TransitionInstance t)
    {
        foreach (TransitionInstance other in e.Transitions)
        {
            if (other == t || (other.Property == t.Property && string.Equals(other.CustomName, t.CustomName, StringComparison.Ordinal)))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Makes a CSS animation that its element's style let go of into one script owns, with the keyframes it had: it sorts after the CSS
    /// animations, among script animations in the order they were played again (Web Animations 1 section 5.4.2).
    /// </summary>
    internal void Adopt(AnimationInstance a, ScriptKeyframe[] frames, Interaction.AnimationKeyframe[] clones)
    {
        if (ScriptAnimationCount >= MaxScriptAnimations)
        {
            return;
        }

        Unregister(a);
        a.Disassociated = false;
        a.IsScript = a.FromStyle = true;
        a.Attached = false;
        a.Home = null;
        a.ListIndex = ScriptListIndex;
        a.Order = NextOrder();
        a.ScriptFrames = frames;
        a.Keyframes = clones;
    }

    /// <summary>Tries to put a script animation into its element's effect list; false when the element is not in the styled tree.</summary>
    internal bool AttachScript(AnimationInstance a)
    {
        EffectsMayChange();
        StyledTree? tree = _tree;
        int node = NodeOfKey(a.Key);
        if (tree is null || node < 0 || a.Attached)
        {
            return false;
        }

        _effects.TryGetValue(a.Key, out ElementEffects? e);
        if (e is null)
        {
            if (_effects.Count >= MaxAnimatedElements)
            {
                return false;
            }

            e = new ElementEffects { Key = a.Key };
            _effects[a.Key] = e;
        }

        int scripts = 0;
        foreach (AnimationInstance other in e.Animations)
        {
            scripts += other.IsScript ? 1 : 0;
        }

        if (scripts >= MaxScriptAnimationsPerElement)
        {
            tree.Diagnostics.Add(DiagnosticKind.LimitExceeded, "too many script animations on one element; one left unanimated");
            return false;
        }

        e.Stamp = _stamp;
        e.NodeIndex = node;
        e.Svg = tree.HasSvgMotion && tree.SvgStateOf(node) is not null;
        if (!e.HasRow)
        {
            e.Base = tree.Styles[tree.StyleOf(node)];
            e.Cascaded = e.Base;
            InheritAnimated(tree, node, ref e.Base, ref e.Base, false);
        }

        ResolveScriptTracks(tree, e, node, a);
        e.Animations.Add(a);
        e.Animations.Sort(CompositeOrder);
        a.Attached = true;
        a.ReplaceScanned = false;
        return RefreshElement(e, node);
    }

    /// <summary>Builds the tracks of a script animation again after its keyframes changed.</summary>
    internal void RebuildScript(AnimationInstance a)
    {
        EffectsMayChange();
        int node = NodeOfKey(a.Key);
        if (a.Attached && node >= 0 && _tree is not null && _effects.TryGetValue(a.Key, out ElementEffects? e))
        {
            ResolveScriptTracks(_tree, e, node, a);
            RefreshElement(e, node);
        }
    }

    /// <summary>
    /// Puts <paramref name="frames"/> in place of an animation's keyframes. A CSS animation then no longer follows its @keyframes rule, and a
    /// transition keeps its times while it shows the new keyframes (CSS Animations 2 section 2, CSS Transitions 2 section 3).
    /// </summary>
    internal void ReplaceKeyframes(TimedAnimation t, ScriptKeyframe[] frames, AnimationKeyframe[] clones)
    {
        AnimationInstance a;
        if (t is TransitionInstance transition)
        {
            a = transition.Override ??= new AnimationInstance { IsScript = true, Owner = this, Key = t.Key, Easing = EasingFunction.Linear };
        }
        else
        {
            a = (AnimationInstance)t;
        }

        a.ScriptFrames = frames;
        a.Keyframes = clones;
        if (t is AnimationInstance { IsScript: true })
        {
            RebuildScript(a);
            return;
        }

        a.KeyframesOverridden = true;
        a.CssKeyframes = null;
        a.Easing = EasingFunction.Linear;
        EffectsMayChange();
        int node = NodeOfKey(t.Key);
        if (node >= 0 && _tree is not null && _effects.TryGetValue(t.Key, out ElementEffects? e) && e.HasRow)
        {
            ResolveScriptTracks(_tree, e, node, a);
            RefreshElement(e, node);
        }
    }

    /// <summary>Takes a script animation out of its element's effect list (it keeps its state and may attach again).</summary>
    internal void DetachScript(AnimationInstance a)
    {
        EffectsMayChange();
        Unregister(a);
        if (!a.Attached)
        {
            return;
        }

        a.Attached = false;
        if (_effects.TryGetValue(a.Key, out ElementEffects? e))
        {
            e.Animations.Remove(a);
            int node = NodeOfKey(a.Key);
            if (node >= 0 && _tree is not null && e.HasRow)
            {
                RefreshElement(e, node);
            }
        }
    }

    // Recomputes the element's row, followers and sample after its effect list changed.
    private bool RefreshElement(ElementEffects e, int node)
    {
        StyledTree tree = _tree!;
        StyleTable table = tree.Styles;
        if (e.HasRow)
        {
            RestoreFollowers(tree, e);
            table.MutableRow(e.Row) = e.Base;
            e.CustomApplied = false;
        }
        else
        {
            if (!AllocateRow(table, in e.Base, out StyleId row))
            {
                tree.Diagnostics.Add(DiagnosticKind.LimitExceeded, "style table full; element left unanimated");
                return false;
            }

            e.Row = row;
            e.HasRow = true;
        }

        RebuildTouched(e);
        tree.ReplaceStyle(node, e.Row);
        if (!_active.Contains(e))
        {
            _active.Add(e);
        }

        SampleElement(e, Clock, true);
        _followStamp++;
        Refollow(tree, MarkOutermost(tree, node));
        AddChanged(node);
        foreach (int follower in e.FollowerNodes)
        {
            AddChanged(follower);
        }

        _opsLevel = MotionLevel.Layout;
        return true;
    }

    // After a full rebuild: script animations whose element was missing from the old tree find it again.
    private void AttachMissingScripts()
    {
        for (int i = 0; i < _registry.Count; i++)
        {
            if (_registry[i] is AnimationInstance { IsScript: true, Attached: false } a)
            {
                AttachScript(a);
            }
        }
    }

    /// <summary>Follows a document replacement: script animations move to the new index of their element, and lose it when the element is gone.</summary>
    private void RemapScripts(ReadOnlySpan<int> oldToNew)
    {
        for (int i = _registry.Count - 1; i >= 0; i--)
        {
            TimedAnimation t = _registry[i];
            if (t.Key >= 0 || AnimationKeys.IsPseudo(t.Key))
            {
                int n = AnimationKeys.Remap(t.Key, oldToNew);
                // A generated box's key is itself negative; only -1 means the element is gone.
                if (n == -1)
                {
                    if (t is AnimationInstance { IsScript: true } a)
                    {
                        a.Attached = false;
                    }

                    t.Key = -1;
                    _registry.RemoveAt(i);
                    t.Registered = false;
                    if (t is AnimationInstance { IsScript: true })
                    {
                        ScriptAnimationCount--;
                    }
                }
                else
                {
                    t.Key = n;
                }
            }
        }
    }

    // ------------------------------------------------------------------------------------------------------------ script keyframes

    // CSS Variables 1 section 3: var() in a script's keyframe value is substituted with the element's computed custom properties, as the
    // value of a custom property of the element would be. Null when it comes to nothing, or to text that attr() tainted, which a keyframe
    // must not put where a URL can be read.
    private string? SubstituteScriptValue(StyledTree tree, int node, string raw)
    {
        const string Name = "--onerender-keyframe";
        int source = tree.SourceIndexOf(node);
        if (source < 0 || _styles.IsNull || !IsCustomValue(raw))
        {
            return null;
        }

        RecursiveAI.OneHtml.Node element = _styles.Document.GetNode(source);
        var overrides = new RecursiveAI.OneHtml.Css.CustomPropertyOverrides();
        overrides.Set(element, Name, raw, RecursiveAI.OneHtml.Css.CustomPropertyOverrideOrigin.Animation);
        var style = _styles.GetStyle(element, overrides);
        return style.TryGetCustomProperty(Name, out string value) && !style.IsTainted(Name) ? value : null;
    }

    private void ResolveScriptTracks(StyledTree tree, ElementEffects e, int node, AnimationInstance inst)
    {
        ScriptKeyframe[] frames = inst.ScriptFrames;
        StyleTable table = tree.Styles;
        int parentNode = tree.ParentOf(node);
        StyleId parent = parentNode >= 0 ? tree.StyleOf(parentNode) : default;
        bool hasParent = parentNode >= 0;
        ComponentValueList fontSize = CssTree.ParseComponentValueList(CssText.Px(e.Base.FontSize)).Values;
        ComponentValueList lineHeight = CssTree.ParseComponentValueList(e.Base.LineHeight.ToCss()).Values;
        ComputedStyle? cascade = CascadeStyleOf(tree, node);
        var source = new KeyframeSource();
        int count = frames.Length;
        int pc = Properties.Count;
        var values = new ComputedValues[count];
        var declared = new bool[count * pc];
        inst.ContextBound = false;
        inst.FontSizeUsed = e.Base.FontSize;
        for (int b = 0; b < count; b++)
        {
            inst.ContextBound |= frames[b].ContextBound;
            if (frames[b].Written is { } written)
            {
                var declaration = new StyleDeclaration();
                foreach (KeyValuePair<string, string> v in written)
                {
                    string? value = v.Value.Contains("var(", StringComparison.OrdinalIgnoreCase) ? SubstituteScriptValue(tree, node, v.Value) : v.Value;
                    if (value is not null)
                    {
                        string name = v.Key == "baseline-shift" ? "vertical-align" : v.Key;
                        declaration.TrySetFor(name, ScriptEffects.Declared(name, value), e.Base.WritingMode, e.Base.Direction == DirectionKind.Rtl);
                    }
                }

                frames[b].Declaration = declaration;
            }

            source.Reset(frames[b].Declaration, fontSize, lineHeight);
            values[b] = table.ComputeDetached(source, parent, hasParent);
            KeepOpacityUnclamped(frames[b].Declaration, ref values[b]);
            for (int i = 0; i < pc; i++)
            {
                if (frames[b].Declaration.Get((PropertyId)i, out _) != ValueOrigin.Unset && PropertyAnimator.IsAnimatable((PropertyId)i))
                {
                    declared[(b * pc) + i] = true;
                }
            }
        }

        inst.KeyframeValues = values;
        inst.ContainerW = e.Base.ContainerW;
        inst.ContainerH = e.Base.ContainerH;
        var plan = new KeyframePlan
        {
            Selectors = new (TimelineRangeName, double)[count],
            Offsets = new double[count],
            Known = new double[count],
            Declared = declared,
            Explicit = declared,
            Implicit = new bool[count],
            Skip = new bool[pc],
            Easings = new EasingFunction?[count],
            Composites = new AnimationComposite[count],
            EdgeComposite = inst.Composite,
        };
        for (int b = 0; b < count; b++)
        {
            plan.Selectors[b] = frames[b].Range;
            plan.Ranged |= frames[b].Range.Range != TimelineRangeName.Normal;
            plan.Offsets[b] = plan.Known[b] = frames[b].Offset;
            plan.Easings[b] = frames[b].Easing;
            plan.Composites[b] = frames[b].Composite ?? inst.Composite;
        }

        bool marker = tree.KindOf(node) == (byte)StyledNodeKind.Marker;
        for (int p = 0; p < pc; p++)
        {
            var id = (PropertyId)p;
            plan.Skip[p] = !PropertyAnimator.IsAnimatable(id) || (cascade is not null && IsImportantWinner(cascade, id)) || (marker && !MarkerTakes(id));
        }

        if (plan.Ranged)
        {
            KeepPlaces(inst.Ranged, plan);
        }

        BuildTracks(inst, plan);
        NoteImportance(inst, plan, cascade);
        inst.Ranged = plan.Ranged ? plan : null;
        List<CustomFrame>? custom = null;
        for (int b = 0; b < count; b++)
        {
            // Custom properties on a timeline range keyframe are not animated.
            if (frames[b].Custom.Count > 0 && frames[b].Range.Range == TimelineRangeName.Normal)
            {
                (custom ??= []).Add(new CustomFrame(frames[b].Offset, frames[b].Easing, frames[b].Composite ?? inst.Composite, frames[b].Custom));
            }
        }

        inst.CustomTracks = custom is null ? [] : CustomTracksOf(custom);
        inst.Compositor = inst.Level == MotionLevel.Compositor && inst.CustomTracks.Length == 0;
    }

    // ------------------------------------------------------------------------------------------------------------ operations that touch the style

    /// <summary>Cancels a CSS animation or transition on behalf of script: the DOM cancel event of CSS fires, then the animation goes idle.</summary>
    internal void ScriptCancel(TimedAnimation a)
    {
        EffectsMayChange();
        switch (a)
        {
            case TransitionInstance t when _effects.TryGetValue(t.Key, out ElementEffects? te):
                if (t.PlayState != PlayStateKind.Idle)
                {
                    CancelTransition(te, t, Clock);
                }

                a.Cancel();
                te.Transitions.Remove(t);
                Unregister(t);
                if (te.HasRow)
                {
                    RefreshElement(te, te.NodeIndex);
                }

                return;
            case AnimationInstance { IsScript: false } ca when _effects.TryGetValue(ca.Key, out ElementEffects? ae):
                if (ca.PlayState != PlayStateKind.Idle)
                {
                    CancelAnimation(ae, ca, Clock);
                }

                break;
        }

        a.Cancel();
    }

    // The pseudo-elements of a view transition are gone with it, and their animations with them (CSS Animations 1 section 3).
    internal void CancelEverything()
    {
        foreach (ElementEffects e in _effects.Values)
        {
            CancelAll(e, Clock);
        }
    }

    /// <summary>
    /// Cancels the CSS transitions, and with <paramref name="animations"/> the CSS animations, of elements that were taken out of the
    /// document and put back before the page was styled again: removal ends them all the same (CSS Transitions 1 section 3, CSS Animations 1
    /// section 3). <c>moveBefore</c> takes nothing out. Keys are those of the styled tree as it is now. With <paramref name="oldToNew"/>,
    /// the numbering the document is about to take, elements that left for good are only cancelled: they are dropped with that numbering.
    /// </summary>
    internal void CancelReinserted(HashSet<int> removed, bool animations, ReadOnlySpan<int> oldToNew = default)
    {
        foreach (ElementEffects e in _effects.Values)
        {
            if (!removed.Contains(AnimationKeys.IsPseudo(e.Key) ? AnimationKeys.ElementOf(e.Key) : e.Key))
            {
                continue;
            }

            bool changed = e.Transitions.Count > 0;
            foreach (TransitionInstance t in e.Transitions)
            {
                CancelTransition(e, t, Clock);
            }

            e.Transitions.Clear();
            for (int i = e.Animations.Count - 1; animations && i >= 0; i--)
            {
                if (!e.Animations[i].IsScript)
                {
                    changed = true;
                    CancelAnimation(e, e.Animations[i], Clock);
                    e.Animations.RemoveAt(i);
                }
            }

            if (changed && e.HasRow)
            {
                EffectsMayChange();
                if (LeavesForGood(e, oldToNew))
                {
                    RestoreFollowers(_tree!, e);
                }
                else
                {
                    RefreshElement(e, e.NodeIndex);
                }
            }
        }
    }

    // Whether RemapKeys will drop the element and nothing that followed it stays: restyling and sampling it would be wasted. One with
    // script animations is sampled all the same, since that is where their finishing is noticed.
    private bool LeavesForGood(ElementEffects e, ReadOnlySpan<int> oldToNew)
    {
        if (oldToNew.IsEmpty || e.Animations.Count > 0 || e.Key == -1 || AnimationKeys.Remap(e.Key, oldToNew) != -1)
        {
            return false;
        }

        StyledTree tree = _tree!;
        foreach (int node in e.FollowerNodes)
        {
            int source = node < tree.Count && !tree.IsFreeSlot(node) ? tree.SourceIndexOf(node) : -1;
            if (source >= 0 && AnimationKeys.Remap(source, oldToNew) != -1)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Collects the animations that have a target in <paramref name="keys"/> (every one when null) that are relevant, in composite order:
    /// transitions, then CSS animations, then script animations (Web Animations 1 §5.4.1).
    /// </summary>
    internal void CollectAnimations(HashSet<int>? keys, List<TimedAnimation> into)
    {
        var found = new List<(int Class, int Key, int ListIndex, int Order, TimedAnimation Animation)>();
        RecursiveAI.OneHtml.Document? ordered = _styles.IsNull ? null : _styles.Document;
        foreach (KeyValuePair<int, ElementEffects> kv in _effects)
        {
            if (keys is not null && !keys.Contains(kv.Key))
            {
                continue;
            }

            int place = AnimationKeys.Placed(kv.Key, ordered);
            foreach (TransitionInstance t in kv.Value.Transitions)
            {
                found.Add((0, place, 0, t.Order, t));
            }

            foreach (AnimationInstance a in kv.Value.Animations)
            {
                if (!IsRelevant(a) || (!a.IsScript && a.PlayState == PlayStateKind.Idle))
                {
                    continue;
                }

                found.Add((a.IsScript ? 2 : 1, place, a.ListIndex, a.Order, a));
            }
        }

        foreach (TimedAnimation t in _registry)
        {
            if (t is AnimationInstance { IsScript: true, Attached: false, WaitingNode.IsNull: true } a && (keys is null || keys.Contains(a.Key)) && IsRelevant(a))
            {
                found.Add((2, AnimationKeys.Placed(a.Key, ordered), a.ListIndex, a.Order, a));
            }
        }

        found.Sort(static (x, y) =>
        {
            int c = x.Class.CompareTo(y.Class);
            if (c != 0)
            {
                return c;
            }

            if (x.Class == 2)
            {
                return x.Animation is AnimationInstance xa && y.Animation is AnimationInstance ya ? xa.Order.CompareTo(ya.Order) : 0;
            }

            c = x.Key.CompareTo(y.Key);
            if (c != 0)
            {
                return c;
            }

            c = x.ListIndex.CompareTo(y.ListIndex);
            return c != 0 ? c : x.Order.CompareTo(y.Order);
        });
        foreach (var f in found)
        {
            into.Add(f.Animation);
        }
    }

    /// <summary>The element effects of a key, for reading a transition's or CSS animation's target and values.</summary>
    internal ElementEffects? EffectsOf(int key) => _effects.TryGetValue(key, out ElementEffects? e) ? e : null;
}

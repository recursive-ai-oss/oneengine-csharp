using OneRender.Animation;
using OneRender.Style;
using OneRender.Tree;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;

namespace OneRender.Interaction;

public sealed partial class InteractivePage
{
    private PageTimeline? _documentTimeline;
    private List<PageTimeline>? _timelines;
    private InputOutcome _carryOutcome;
    private bool _carryPatch;

    // Script animations changed while the page had changes pending, which show after its next update.
    private readonly List<AnimationInstance> _changedPending = [];

    // Script animations made since the last update, which have not been given to their elements yet.
    private readonly List<AnimationInstance> _waiting = [];

    // Set while a script animation may be for an element that is not in the document; they are looked for again after it changed.
    private bool _anyUnplaced;
    private long _placedVersion;
    private readonly List<AnimationInstance> _unplaced = [];

    /// <summary>
    /// The default document timeline (Web Animations 1 §6.3): its current time is <see cref="AnimationTime"/>, the clock the host drives
    /// with <see cref="Advance"/>.
    /// </summary>
    public PageTimeline DocumentTimeline => _documentTimeline ??= new PageTimeline(this, 0);

    /// <summary>Makes a document timeline that starts at <paramref name="originTime"/> of the page's clock (<c>new DocumentTimeline({originTime})</c>).</summary>
    /// <param name="originTime">The origin in ms; a time that is not finite counts as 0.</param>
    /// <returns>The timeline.</returns>
    public PageTimeline CreateTimeline(double originTime)
    {
        double origin = double.IsFinite(originTime) ? EffectTiming.ClampTime(originTime) : 0;
        if (origin == 0)
        {
            return DocumentTimeline;
        }

        _timelines ??= [];
        foreach (PageTimeline t in _timelines)
        {
            if (t.OriginTime == origin)
            {
                return t;
            }
        }

        var made = new PageTimeline(this, origin);
        _timelines.Add(made);
        return made;
    }

    /// <summary>
    /// Makes an animation of <paramref name="target"/> (<c>element.animate()</c>, Web Animations 1 §6.7) and plays it. Play starts at the
    /// next frame (<see cref="PageAnimation.Pending"/> is true until then), and the effect already applies at time 0.
    /// </summary>
    /// <remarks>
    /// The call does no styling or layout. The animation reaches its element at the next update: <c>Flush</c>, <see cref="Advance"/>, or
    /// anything that reads the page. An element without a box then shows no effect until it has one.
    /// </remarks>
    /// <param name="target">An element of the page.</param>
    /// <param name="keyframes">The keyframes in property/value form; may be empty. A <c>var()</c> in a value reads the element's custom properties and follows them.</param>
    /// <param name="timing">The timing; null means the specification's defaults (duration auto = 0, one iteration, no fill).</param>
    /// <param name="composite">The effect's composite operation; keyframes may override it.</param>
    /// <param name="timeline">The timeline; null is the default document timeline.</param>
    /// <param name="play">False makes the animation idle, as <c>new Animation(effect)</c> does; call <see cref="PageAnimation.Play"/> to start it.</param>
    /// <returns>The animation.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="keyframes"/> is null.</exception>
    /// <exception cref="ArgumentException">The element is not of this page; keyframes or timing are invalid (offsets outside 0 to 1 or decreasing, an easing that does not parse, negative iterations or duration).</exception>
    /// <exception cref="AnimationStateException">The page already holds 65,536 script animations.</exception>
    public PageAnimation Animate(Node target, IReadOnlyList<AnimationKeyframe> keyframes, AnimationTiming? timing = null, AnimationComposite composite = AnimationComposite.Replace,
        PageTimeline? timeline = null, bool play = true)
    {
        return Animate(target, PseudoElementTarget.None, keyframes, timing, composite, timeline, play);
    }

    /// <summary>
    /// <see cref="Animate(Node, IReadOnlyList{AnimationKeyframe}, AnimationTiming?, AnimationComposite, PageTimeline?, bool)"/> for a pseudo-element's box of an element: <c>::before</c>,
    /// <c>::after</c>, <c>::picker(select)</c>, <c>::picker-icon</c> or <c>::checkmark</c> (<c>element.animate(keyframes, {pseudoElement: '::before'})</c>, Web Animations 1 §6.7). The animation applies
    /// while the element has that generated box, and starts over where it was when the box comes back.
    /// </summary>
    /// <param name="target">The element the generated box belongs to.</param>
    /// <param name="pseudo">The box; <see cref="PseudoElementTarget.None"/> is the element itself.</param>
    /// <param name="keyframes">The keyframes in property/value form; may be empty.</param>
    /// <param name="timing">The timing; null means the specification's defaults.</param>
    /// <param name="composite">The effect's composite operation.</param>
    /// <param name="timeline">The timeline; null is the default document timeline.</param>
    /// <param name="play">False makes the animation idle.</param>
    /// <returns>The animation.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="keyframes"/> is null.</exception>
    /// <exception cref="ArgumentException">The element is not of this page, <paramref name="pseudo"/> is not the element or a pseudo-element with a box, or keyframes or timing are invalid.</exception>
    /// <exception cref="AnimationStateException">The page already holds 65,536 script animations.</exception>
    public PageAnimation Animate(Node target, PseudoElementTarget pseudo, IReadOnlyList<AnimationKeyframe> keyframes, AnimationTiming? timing = null, AnimationComposite composite = AnimationComposite.Replace,
        PageTimeline? timeline = null, bool play = true)
    {
        ArgumentNullException.ThrowIfNull(keyframes);
        if (target.IsNull || !ReferenceEquals(target.Document, _page.Document) || !target.IsElement)
        {
            throw new ArgumentException("The target must be an element of this page.", nameof(target));
        }

        // A mutable document numbers its nodes again when it is shown: the element is kept by its own node until then.
        return _mutable is null
            ? AddAnimation(default, KeyOfTarget(target, pseudo), pseudo, keyframes, timing, composite, timeline, play)
            : AddAnimation(_snap!.ToMutable(target), -1, pseudo, keyframes, timing, composite, timeline, play);
    }

    private PageAnimation AddAnimation(MutableNode node, int key, PseudoElementTarget pseudo, IReadOnlyList<AnimationKeyframe> keyframes, AnimationTiming? timing, AnimationComposite composite,
        PageTimeline? timeline, bool play)
    {
        CheckPseudo(pseudo);
        AnimationController motion = _page.Motion ?? throw new AnimationStateException("The page does not animate.");
        motion.AdvanceClock(_motionNow);
        if (motion.ScriptAnimationCount + _waiting.Count >= AnimationController.MaxScriptAnimations)
        {
            throw new AnimationStateException("The page holds the most script animations it takes.");
        }

        ScriptKeyframe[] frames = ScriptEffects.Prepare(keyframes, out AnimationKeyframe[] clones);
        var inst = new AnimationInstance
        {
            IsScript = true,
            Owner = motion,
            Key = key,
            Waiting = true,
            WaitingNode = node,
            WaitingPseudo = pseudo,
            Order = motion.NextOrder(),
            ListIndex = AnimationController.ScriptListIndex,
            Composite = composite,
            ScriptFrames = frames,
            Keyframes = clones,
            Easing = EasingFunction.Linear,
            TimelineObject = timeline is not null && !ReferenceEquals(timeline, DocumentTimeline) ? timeline : null,
            TimelineOrigin = timeline?.OriginTime ?? 0,
        };
        ScriptEffects.ApplyTiming(inst, timing ?? new AnimationTiming());
        if (timeline?.Progress is { } progress)
        {
            inst.TimelineObject = null;
            inst.Progress = NewBinding(inst, progress);
        }
        inst.Handle = new PageAnimation(this, inst);
        if (play)
        {
            inst.Play(true);
        }

        _waiting.Add(inst);
        return inst.Handle;
    }

    // An animation made for an element the page already shows takes its place before the coming style change, so that what it sets is in the
    // styles on both sides of the change and starts no transition (CSS Transitions 1 section 3). The others wait for their element.
    private void AttachWaitingBeforeStyleChange()
    {
        if (_waiting.Count == 0 || _page.Motion is not { } motion)
        {
            return;
        }

        motion.AdvanceClock(_motionNow);
        int kept = 0;
        for (int i = 0; i < _waiting.Count; i++)
        {
            AnimationInstance a = _waiting[i];
            if (a.WaitingNode.IsNull || a.WaitingNode.IsStale || !a.WaitingNode.IsConnected || _snap!.ToNode(a.WaitingNode).IsNull || !PlaceAnimation(a))
            {
                _waiting[kept++] = a;
                continue;
            }

            a.Waiting = false;
            motion.Reconcile(a);
            a.ShowDeferred = true;
            _changedPending.Add(a);
        }

        _waiting.RemoveRange(kept, _waiting.Count - kept);
    }

    // Gives the animations made since the last update to their elements, now that these have their styles and boxes, and those whose element
    // was not in the document to the elements that have arrived since.
    private void StartWaitingAnimations()
    {
        bool look = _anyUnplaced && _placedVersion != _seenVersion;
        if ((_waiting.Count == 0 && _changedPending.Count == 0 && !look) || _flushing || _disposed || HasPendingChanges || _page.Motion is not { } motion)
        {
            return;
        }

        PlaceWaitingAnimations(motion, look);
    }

    // A method of its own, so that asking before every query does not pay for setting up its loops.
    private void PlaceWaitingAnimations(AnimationController motion, bool look)
    {
        motion.AdvanceClock(_motionNow);
        _placedVersion = _seenVersion;
        bool changed = _waiting.Count > 0 || _changedPending.Count > 0;
        HashSet<int>? targets = null;
        foreach (AnimationInstance a in _changedPending)
        {
            PlaceAnimation(a);
            AddTarget(ref targets, a);
        }

        foreach (AnimationInstance a in _waiting)
        {
            PlaceAnimation(a);
            AddTarget(ref targets, a);
        }

        if (targets is not null)
        {
            _page.ReachDrawn(targets);
        }

        foreach (AnimationInstance a in _changedPending)
        {
            a.ShowDeferred = false;
            motion.Reconcile(a);
        }

        _changedPending.Clear();
        if (look)
        {
            _anyUnplaced = false;
            motion.CollectUnplaced(_unplaced);
            targets = null;
            _unplaced.RemoveAll(a => !PlaceAnimation(a));
            foreach (AnimationInstance a in _unplaced)
            {
                AddTarget(ref targets, a);
            }

            if (targets is not null)
            {
                _page.ReachDrawn(targets);
            }

            foreach (AnimationInstance a in _unplaced)
            {
                motion.Reconcile(a);
                changed = true;
            }

            _unplaced.Clear();
        }

        foreach (AnimationInstance a in _waiting)
        {
            a.Waiting = false;
            motion.Reconcile(a);
        }

        _waiting.Clear();
        if (changed)
        {
            ShowMotion(motion);
        }
    }

    private static void AddTarget(ref HashSet<int>? targets, AnimationInstance a)
    {
        if (a.WaitingNode.IsNull && a.Key >= 0 && !AnimationKeys.IsPseudo(a.Key))
        {
            (targets ??= []).Add(a.Key);
        }
    }

    // An animation kept with its element's node takes the element's place in the page once the element is in the document. Web Animations 1
    // §4.5: the target stays the element whether it is connected or not; only a node that was released is gone.
    private bool PlaceAnimation(AnimationInstance a)
    {
        if (a.WaitingNode.IsNull)
        {
            return false;
        }

        if (a.WaitingNode.IsStale)
        {
            a.WaitingNode = default;
            return false;
        }

        Node node = _snap!.ToNode(a.WaitingNode);
        if (node.IsNull)
        {
            _anyUnplaced = true;
            return false;
        }

        a.Key = KeyOfTarget(node, a.WaitingPseudo);
        a.WaitingNode = default;
        return true;
    }

    /// <summary>The same as <see cref="Animate(Node, IReadOnlyList{AnimationKeyframe}, AnimationTiming?, AnimationComposite, PageTimeline?, bool)"/> for an element of the mutable document.</summary>
    /// <remarks>
    /// The element may have been made or inserted since the last update, or not be in the document at all. The animation then runs on the
    /// clock all the same and applies from when the element is inserted, at its time then. An element that is taken out after the animation
    /// reached it loses it.
    /// </remarks>
    /// <param name="target">An element of the page's mutable document.</param>
    /// <param name="keyframes">The keyframes.</param>
    /// <param name="timing">The timing.</param>
    /// <param name="composite">The effect's composite operation.</param>
    /// <param name="timeline">The timeline.</param>
    /// <param name="play">False makes the animation idle.</param>
    /// <returns>The animation.</returns>
    public PageAnimation Animate(MutableNode target, IReadOnlyList<AnimationKeyframe> keyframes, AnimationTiming? timing = null, AnimationComposite composite = AnimationComposite.Replace,
        PageTimeline? timeline = null, bool play = true) => Animate(target, PseudoElementTarget.None, keyframes, timing, composite, timeline, play);

    /// <summary><see cref="Animate(MutableNode, IReadOnlyList{AnimationKeyframe}, AnimationTiming?, AnimationComposite, PageTimeline?, bool)"/> for a pseudo-element's box of an element.</summary>
    /// <param name="target">An element of the page's mutable document.</param>
    /// <param name="pseudo">The box; <see cref="PseudoElementTarget.None"/> is the element itself.</param>
    /// <param name="keyframes">The keyframes.</param>
    /// <param name="timing">The timing.</param>
    /// <param name="composite">The effect's composite operation.</param>
    /// <param name="timeline">The timeline.</param>
    /// <param name="play">False makes the animation idle.</param>
    /// <returns>The animation.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="keyframes"/> is null.</exception>
    /// <exception cref="ArgumentException">The node is not an element of the page's mutable document, <paramref name="pseudo"/> is not the element or a pseudo-element with a box, or keyframes or timing are invalid.</exception>
    /// <exception cref="InvalidOperationException">The page follows no mutable document.</exception>
    /// <exception cref="AnimationStateException">The page already holds 65,536 script animations.</exception>
    public PageAnimation Animate(MutableNode target, PseudoElementTarget pseudo, IReadOnlyList<AnimationKeyframe> keyframes, AnimationTiming? timing = null, AnimationComposite composite = AnimationComposite.Replace,
        PageTimeline? timeline = null, bool play = true)
    {
        ArgumentNullException.ThrowIfNull(keyframes);
        CheckMutableNode(target);
        if (target.IsNull || target.Kind != NodeKind.Element)
        {
            throw new ArgumentException("The target must be an element of this page.", nameof(target));
        }

        return AddAnimation(target, -1, pseudo, keyframes, timing, composite, timeline, play);
    }

    /// <summary>
    /// Every relevant animation of the page (<c>document.getAnimations()</c>, Web Animations 1 §6.? ): animations whose effect is current or in
    /// effect and that were not replaced, in composite order: CSS transitions, CSS animations, then script animations in creation order.
    /// </summary>
    /// <returns>A new list.</returns>
    public IReadOnlyList<PageAnimation> GetAnimations() => CollectAnimations(null);

    /// <summary>The relevant animations whose effect targets <paramref name="target"/>, or with <paramref name="subtree"/> any of its descendants too (<c>element.getAnimations({subtree})</c>).</summary>
    /// <param name="target">An element.</param>
    /// <param name="subtree">True to include the descendants' animations.</param>
    /// <returns>A new list in composite order; empty for a node that is not of this page.</returns>
    public IReadOnlyList<PageAnimation> GetAnimations(Node target, bool subtree = false)
    {
        if (target.IsNull || !ReferenceEquals(target.Document, _page.Document))
        {
            return [];
        }

        var keys = new HashSet<int> { target.Index };
        if (subtree)
        {
            // The generated boxes of the element and of its descendants belong to its subtree (Web Animations 1 section 6.14).
            AddPseudoKeys(keys, target.Index);
            foreach (Node d in target.Descendants)
            {
                keys.Add(d.Index);
                AddPseudoKeys(keys, d.Index);
            }
        }

        return CollectAnimations(keys);
    }

    /// <summary>The same as <see cref="GetAnimations(Node, bool)"/> for an element of the mutable document.</summary>
    /// <param name="target">An element.</param>
    /// <param name="subtree">True to include the descendants' animations.</param>
    /// <returns>A new list in composite order.</returns>
    public IReadOnlyList<PageAnimation> GetAnimations(MutableNode target, bool subtree = false) => GetAnimations(NodeOf(target), subtree);

    private List<PageAnimation> CollectAnimations(HashSet<int>? keys)
    {
        var result = new List<PageAnimation>();
        if (_page.Motion is not { } motion)
        {
            return result;
        }

        PrepareAnimationOperation();
        RefreshViewTransitionStyles();
        var cores = new List<TimedAnimation>();
        motion.CollectAnimations(keys, cores);
        // The pseudo-elements of a view transition are their element's (the document element's for the document's), so its subtree holds
        // their animations.
        // A document element with no box has no pseudo-elements to animate.
        if (_transition?.Overlay is { } overlay && (keys is null || (keys.Count > 1 && keys.Contains(ViewTransitionOverlay.DocumentElement(_page.Document).Index)))
            && CurrentStyleSource() is var styles && ViewTransitionOverlay.DocumentElement(styles.Document) is { IsNull: false } shown
            && styles.GetStyle(shown).GetPropertyValue("display") != "none")
        {
            overlay.Motion.CollectAnimations(null, cores);
        }

        foreach (ActiveTransition active in _scoped)
        {
            if (active.Overlay is { } scoped && (keys is null || (keys.Count > 1 && keys.Contains(ScopeElement(active).Index))))
            {
                scoped.Motion.CollectAnimations(null, cores);
            }
        }
        foreach (TimedAnimation core in cores)
        {
            result.Add(HandleOf(core));
        }

        return result;
    }

    internal PageAnimation HandleOf(TimedAnimation core)
    {
        if (core.Handle is { } h)
        {
            return h;
        }

        // A CSS animation or transition gets its object the first time script asks; its finished state starts from what it is now, so a
        // finished one does not announce itself later.
        h = new PageAnimation(this, core);
        core.Handle = h;
        core.FinishNotified = core.PlayState == PlayStateKind.Finished;
        core.PreviousCurrentTime = core.CurrentTime;
        // One that was cancelled before script first asked for it has nothing left to watch.
        if (core.PlayState != PlayStateKind.Idle)
        {
            MotionOf(core)?.Register(core);
        }
        return h;
    }

    /// <summary>The number of animation notifications waiting for <see cref="TryDequeueAnimationEvent"/>.</summary>
    public int PendingAnimationEventCount
    {
        get
        {
            int count = (_page.Motion?.NotificationCount ?? 0) + (_transition?.Overlay?.Motion.NotificationCount ?? 0);
            foreach (ActiveTransition active in _scoped)
            {
                count += active.Overlay?.Motion.NotificationCount ?? 0;
            }

            return count;
        }
    }

    /// <summary>
    /// Takes the next animation playback notification (Web Animations 1 §4.4.18): <c>finish</c>, <c>cancel</c> and <c>remove</c> events, and
    /// the settling of <c>ready</c> promises, ordered by the time they were scheduled for. Call it in a loop as a task after
    /// <see cref="Advance"/>; it runs the microtask checkpoint that finish notifications wait for first. Animations whose handle script never
    /// asked for (CSS animations and transitions nobody enumerated) queue nothing; their DOM events go through <see cref="Events"/> as before.
    /// </summary>
    /// <param name="animationEvent">The notification.</param>
    /// <returns>False when none is waiting.</returns>
    public bool TryDequeueAnimationEvent(out AnimationPlaybackEvent animationEvent)
    {
        for (int pass = 0; pass < 2 + _scoped.Count; pass++)
        {
            if ((pass == 0 ? _page.Motion : pass == 1 ? _transition?.Overlay?.Motion : _scoped[pass - 2].Overlay?.Motion) is not { } motion)
            {
                continue;
            }

            while (motion.TryDequeueNotification(out PlaybackNotification n))
            {
                if (n.Animation.Handle is { } h)
                {
                    animationEvent = new AnimationPlaybackEvent((AnimationPlaybackEventKind)(byte)n.Kind, h, n.CurrentTime, n.TimelineTime, n.ScheduledTime);
                    return true;
                }
            }
        }

        while (_endedMotions.Count > 0)
        {
            while (_endedMotions[0].TryDequeueNotification(out PlaybackNotification n))
            {
                if (n.Animation.Handle is { } h)
                {
                    animationEvent = new AnimationPlaybackEvent((AnimationPlaybackEventKind)(byte)n.Kind, h, n.CurrentTime, n.TimelineTime, n.ScheduledTime);
                    return true;
                }
            }

            _endedMotions.RemoveAt(0);
        }

        animationEvent = default;
        return false;
    }

    // ------------------------------------------------------------------ what the handle needs

    internal void PrepareAnimationOperation()
    {
        FlushPending();
        _page.Motion?.AdvanceClock(_motionNow);
    }

    // An operation on an animation that has not reached its element yet touches nothing of the page.
    internal void PrepareAnimationOperation(TimedAnimation core)
    {
        // Web Animations 1: operations on a script animation make no style change event, so changes the page has pending stay pending.
        if (core is AnimationInstance { Waiting: true } or AnimationInstance { IsScript: true })
        {
            MotionOf(core)?.AdvanceClock(_motionNow);
        }
        else
        {
            PrepareAnimationOperation();
            MotionOf(core)?.AdvanceClock(_motionNow);
        }
    }

    // Seeking a transition makes no style change event: what script changes around it takes part in one change with the time it set
    // (CSS Transitions 2 section 3).
    internal void PrepareSeek(TimedAnimation core)
    {
        if (core is TransitionInstance)
        {
            MotionOf(core)?.AdvanceClock(_motionNow);
        }
        else
        {
            PrepareAnimationOperation(core);
        }
    }

    // A script animation's play state and times follow from the clock alone; CSS decides whether a CSS animation or transition still runs.
    internal void PrepareTimingRead(TimedAnimation core)
    {
        if (core is AnimationInstance { IsScript: true })
        {
            MotionOf(core)?.AdvanceClock(_motionNow);
        }
        else
        {
            PrepareAnimationOperation();
        }
    }

    // The page's reaction to a change of an animation: attach or detach it, sample the element again and bring the page up to date, as
    // a frame would. The patch boxes and outcome wait for the next Advance or Repaint, so the host paints them.
    internal void AnimationChanged(TimedAnimation core)
    {
        if (MotionOf(core) is not { } motion || core is AnimationInstance { Waiting: true })
        {
            return;
        }

        if (OverlayOf(core) is { } overlay)
        {
            motion.Reconcile(core);
            overlay.Show(_motionNow);
            TransitionOf(core)!.Paint.Overlay = overlay.Fragments;
            _generation++;
            _visualEvents++;
            _carryOutcome |= InputOutcome.Animated | InputOutcome.Relaid;
            return;
        }

        if (core is AnimationInstance { Disassociated: true } free && free.PlayState != PlayStateKind.Idle)
        {
            ScriptKeyframe[] frames = ScriptEffects.Prepare(KeyframesOf(free), out AnimationKeyframe[] clones);
            motion.Adopt(free, frames, clones);
        }

        if (core is AnimationInstance { IsScript: true } script && HasPendingChanges && !_flushing)
        {
            // It takes its place among its element's effects now, so that the coming style change sees what it sets (CSS Transitions 1
            // section 3), and shows after it.
            if (script.WaitingNode.IsNull)
            {
                motion.Reconcile(script);
            }

            if (!script.ShowDeferred)
            {
                script.ShowDeferred = true;
                _changedPending.Add(script);
            }

            return;
        }

        if (core is TransitionInstance && HasPendingChanges && !_flushing)
        {
            motion.Reconcile(core);
            return;
        }

        if (core is AnimationInstance a && !_flushing)
        {
            PlaceAnimation(a);
        }

        motion.Reconcile(core);
        ShowMotion(motion);
    }

    private void ShowMotion(AnimationController motion)
    {
        MotionLevel level = motion.Tick(_motionNow, false);
        InputOutcome outcome = ApplyMotionLevel(motion, level, default);
        motion.ClearChanges();
        outcome |= ShowSvgClasses(default);
        if (outcome != InputOutcome.None)
        {
            _carryOutcome |= outcome;
            _carryPatch = true;
        }
    }

    internal void CancelAnimation(TimedAnimation core)
    {
        if (MotionOf(core) is not { } motion)
        {
            return;
        }

        motion.Disarm(core);
        motion.ScriptCancel(core);
        AnimationChanged(core);
    }

    // Only the element and its pseudo-element boxes animate; another pseudo-element must not quietly land on ::before.
    private static void AddPseudoKeys(HashSet<int> keys, int index)
    {
        foreach (PseudoElementTarget pseudo in (ReadOnlySpan<PseudoElementTarget>)[PseudoElementTarget.Before, PseudoElementTarget.After,
            PseudoElementTarget.Picker, PseudoElementTarget.PickerIcon, PseudoElementTarget.Checkmark, PseudoElementTarget.Marker, PseudoElementTarget.Backdrop])
        {
            keys.Add(AnimationKeys.PseudoKey(index, pseudo));
        }
    }

    private static int KeyOfTarget(Node target, PseudoElementTarget pseudo)
    {
        CheckPseudo(pseudo);
        return target.IsNull ? -1 : pseudo == PseudoElementTarget.None ? target.Index : AnimationKeys.PseudoKey(target.Index, pseudo);
    }

    private static void CheckPseudo(PseudoElementTarget pseudo)
    {
        if (pseudo != PseudoElementTarget.None && !AnimationKeys.HasBox(pseudo))
        {
            throw new ArgumentException("Only the element itself and a pseudo-element with a box can be animated.", nameof(pseudo));
        }
    }

    internal void SetAnimationTarget(TimedAnimation core, Node target, PseudoElementTarget pseudo)
    {
        if (core is not AnimationInstance { IsScript: true } a)
        {
            // A CSS animation or transition keeps its element. Script takes its effect away by giving it no keyframes and no time.
            if (target.IsNull || KeyOfTarget(target, pseudo) == core.Key)
            {
                return;
            }

            throw new ArgumentException("Only the effect of a script animation can change its target.", nameof(target));
        }

        if (!target.IsNull && (!ReferenceEquals(target.Document, _page.Document) || !target.IsElement))
        {
            throw new ArgumentException("The target must be an element of this page.", nameof(target));
        }

        // It takes its first element before it moves to another.
        if (a.Waiting)
        {
            MutableNode node = _mutable is null || target.IsNull ? default : _snap!.ToMutable(target);
            FlushPending();
            target = node.IsNull ? target : _snap!.ToNode(node);
        }

        int key = KeyOfTarget(target, pseudo);
        a.WaitingNode = default;
        if (key == a.Key)
        {
            return;
        }

        PrepareAnimationOperation(a);
        if (_page.Motion is { } motion)
        {
            // Off the old element first, so its style goes back to the cascade, then onto the new one at the animation's current time.
            motion.DetachScript(a);
            a.Key = key;
            a.Resolved = false;
            AnimationChanged(a);
        }
        else
        {
            a.Key = key;
        }
    }

    internal MutableNode TargetElementOf(TimedAnimation core)
    {
        if (_mutable is null)
        {
            return default;
        }

        if (core is AnimationInstance { WaitingNode.IsNull: false } a)
        {
            return a.WaitingNode.IsStale ? default : a.WaitingNode;
        }

        Node node = TargetOfAnimation(core);
        return node.IsNull ? default : MutableNodeOf(node);
    }

    internal void SetAnimationTargetElement(TimedAnimation core, MutableNode target, PseudoElementTarget pseudo)
    {
        CheckMutableNode(target);
        CheckPseudo(pseudo);
        if (core is not AnimationInstance { IsScript: true } a)
        {
            if (target.IsNull || (target.Kind == NodeKind.Element && target == TargetElementOf(core) && pseudo == PseudoOf(core)))
            {
                return;
            }

            throw new ArgumentException("Only the effect of a script animation can change its target.", nameof(target));
        }

        if (!target.IsNull && target.Kind != NodeKind.Element)
        {
            throw new ArgumentException("The target must be an element of this page.", nameof(target));
        }

        // Web Animations 1: this makes no style change event, so an element the page already has is taken as it stands.
        Node node = target.IsNull ? default : _snap!.ToNode(target);
        if (!target.IsNull && node.IsNull)
        {
            FlushPending();
            node = _snap!.ToNode(target);
        }

        if (target.IsNull || !node.IsNull)
        {
            SetAnimationTarget(core, node, pseudo);
            return;
        }

        // Off the old element; the new one is not in the document and takes the animation when it arrives.
        _page.Motion?.DetachScript(a);
        a.Key = -1;
        a.WaitingNode = target;
        a.WaitingPseudo = pseudo;
        a.Resolved = false;
        AnimationChanged(a);
    }

    internal void SetAnimationTimeline(TimedAnimation core, PageTimeline timeline)
    {
        ArgumentNullException.ThrowIfNull(timeline);
        if (core is not AnimationInstance a)
        {
            throw new ArgumentException("A transition keeps its timeline.", nameof(timeline));
        }

        if (!ReferenceEquals(timeline.Page, this))
        {
            throw new ArgumentException("The timeline belongs to another page.", nameof(timeline));
        }

        // CSS Animations 2 section 2: from here animation-timeline no longer applies to the animation.
        a.TimelineSetByScript = true;
        if (ReferenceEquals(timeline, TimelineOf(core)))
        {
            return;
        }

        PrepareAnimationOperation(a);
        if (timeline.Progress is not null || a.Progress is not null)
        {
            SetProgressTimeline(a, timeline);
            return;
        }

        a.TimelineObject = ReferenceEquals(timeline, DocumentTimeline) ? null : timeline;
        a.TimelineOrigin = timeline.OriginTime;
        // §4.4.3: a resolved start time stays and the hold time goes, then the finished state is brought up to date.
        if (!double.IsNaN(a.StartTime))
        {
            a.HoldTime = double.NaN;
        }

        a.UpdateFinishedState(false, false);
        AnimationChanged(a);
    }

    internal IReadOnlyList<KeyValuePair<string, string>> CommitStylesOf(TimedAnimation core)
    {
        var result = new List<KeyValuePair<string, string>>();
        if (core is AnimationInstance { Waiting: true })
        {
            FlushPending();
        }

        if (core is AnimationInstance { WaitingNode.IsNull: false })
        {
            throw new AnimationStateException("The target of the animation is not being rendered.");
        }

        if ((core.Key < 0 && !AnimationKeys.IsPseudo(core.Key)) || _page.Motion is not { } motion)
        {
            return result;
        }

        PrepareAnimationOperation();
        int node = motion.NodeOf(core.Key);
        StyledNode s = node < 0 ? default : _page.Styled.Make(node);
        if (s.IsNull || s.Values.Display.IsNone)
        {
            throw new AnimationStateException("The target of the animation is not being rendered.");
        }

        motion.CommitValues(core, result);
        return result;
    }

    internal Node TargetOfAnimation(TimedAnimation core)
    {
        if (ViewTransitionPseudoOf(core) is not null)
        {
            return TransitionOf(core) is { Scope.IsNull: false } scoped ? ScopeElement(scoped) : ViewTransitionOverlay.DocumentElement(_page.Document);
        }

        if (core is AnimationInstance { } a && (a.Waiting || !a.WaitingNode.IsNull))
        {
            FlushPending();
            if (!_flushing)
            {
                PlaceAnimation(a);
            }
        }

        return core.Key >= 0 ? _page.Document.GetNode(core.Key) : AnimationKeys.IsPseudo(core.Key) ? _page.Document.GetNode(AnimationKeys.ElementOf(core.Key)) : default;
    }

    internal static PseudoElementTarget PseudoOf(TimedAnimation core) =>
        core is AnimationInstance w && (w.Waiting || !w.WaitingNode.IsNull) ? w.WaitingPseudo :
        AnimationKeys.IsPseudo(core.Key) ? AnimationKeys.PseudoOf(core.Key) : PseudoElementTarget.None;

    internal PageTimeline TimelineOf(TimedAnimation core)
    {
        ResolveTimeline(core);
        return core.Progress is { } p ? p.Timeline is { } t ? HandleOf(t) : NoTimeline : core.TimelineObject ?? DocumentTimeline;
    }

    internal void ResolveTimeline(TimedAnimation core)
    {
        if (core is AnimationInstance a && a.Progress is { Timeline: null })
        {
            _page.Motion?.ResolveTimeline(a);
        }
    }

    internal static AnimationTiming TimingOf(TimedAnimation core)
    {
        switch (core)
        {
            case AnimationInstance a:
                return new AnimationTiming
                {
                    Delay = a.Progress?.Delay ?? a.Delay,
                    EndDelay = a.Progress?.EndDelay ?? a.EndDelay,
                    Fill = a.IsScript && a.FillAuto ? AnimationFill.Auto : a.Fill switch
                    {
                        AnimationFillKind.Forwards => AnimationFill.Forwards,
                        AnimationFillKind.Backwards => AnimationFill.Backwards,
                        AnimationFillKind.Both => AnimationFill.Both,
                        _ => AnimationFill.None,
                    },
                    IterationStart = a.IterationStart,
                    Iterations = a.Iterations,
                    Duration = a.DurationAuto ? double.NaN : a.Progress?.Duration ?? a.Duration,
                    Direction = (AnimationPlaybackDirection)(byte)a.Direction,
                    Easing = a.EffectEasingText,
                };
            case TransitionInstance t:
                return new AnimationTiming { Delay = t.Delay, Fill = t.FillsForwards ? AnimationFill.Both : AnimationFill.Backwards, Duration = t.Duration, Easing = t.Easing.Text };
            default:
                return new AnimationTiming();
        }
    }

    internal void SetAnimationTiming(TimedAnimation core, AnimationTiming timing)
    {
        switch (core)
        {
            case AnimationInstance a:
                // Compare with the timing as written, not with what a progress timeline made of it.
                (double delay, double duration, double iterations, AnimationDirectionKind direction, AnimationFillKind fill) =
                    (a.Progress?.Delay ?? a.Delay, a.Progress?.Duration ?? a.Duration, a.Iterations, a.Direction, a.Fill);
                ScriptEffects.ApplyTiming(a, timing);
                if (!a.IsScript)
                {
                    a.TimingOverridden |= (a.Delay != delay ? TimingMembers.Delay : 0) | (a.Duration != duration ? TimingMembers.Duration : 0) |
                        (a.Iterations != iterations ? TimingMembers.Iterations : 0) | (a.Direction != direction ? TimingMembers.Direction : 0) |
                        (a.Fill != fill ? TimingMembers.Fill : 0);
                }

                // On a progress timeline the timing as written is kept aside and the animation runs on its share of the range.
                if (a.Progress is { } binding)
                {
                    binding.DurationAuto = a.DurationAuto;
                    AnimationController.KeepTiming(a, binding);
                    AnimationController.Normalize(a, binding);
                }

                break;
            case TransitionInstance t:
                if (!double.IsFinite(timing.Delay) || (!double.IsNaN(timing.Duration) && timing.Duration < 0))
                {
                    throw new ArgumentException("The delay must be finite and the duration 0 or more.", nameof(timing));
                }

                EasingFunction easing = StyleComputer.ParseEasing(timing.Easing ?? string.Empty) ?? throw new ArgumentException("The easing does not parse.", nameof(timing));
                t.Delay = EffectTiming.ClampTime(timing.Delay);
                t.Duration = double.IsNaN(timing.Duration) ? 0 : EffectTiming.ClampTime(timing.Duration);
                t.Easing = easing;
                t.FillsForwards = timing.Fill is AnimationFill.Forwards or AnimationFill.Both;
                break;
        }

        core.UpdateFinishedState(false, false);
        AnimationChanged(core);
    }

    internal static ComputedAnimationTiming ComputedTimingOf(TimedAnimation core)
    {
        double local = core.CurrentTime;
        switch (core)
        {
            case AnimationInstance a:
            {
                EffectSample s = EffectTiming.Sample(local, a.Delay, a.Duration, a.Iterations, a.Direction, a.Fill, a.EndDelay, a.IterationStart, a.Rate < 0, a.AtTimelineBoundary);
                double progress = s.InEffect ? (a.EffectEasing is { } ee ? ee.Evaluate(s.Progress, s.BeforeFlag) : s.Progress) : double.NaN;
                AnimationTiming t = TimingOf(a);
                return new ComputedAnimationTiming(a.Delay, a.EndDelay, t.Fill == AnimationFill.Auto ? AnimationFill.None : t.Fill, a.IterationStart, a.Iterations, a.Duration,
                    t.Direction, a.EffectEasingText, a.EffectEnd, EffectTiming.ActiveDuration(a.Duration, a.Iterations), local, progress, s.InEffect ? s.Iteration : double.NaN, PhaseOf(s.Phase));
            }

            case TransitionInstance tr:
            {
                EffectSample s = EffectTiming.Sample(local, tr.Delay, tr.Duration, 1, AnimationDirectionKind.Normal, tr.FillsForwards ? AnimationFillKind.Both : AnimationFillKind.Backwards, 0, 0, tr.Rate < 0);
                double progress = s.InEffect ? tr.Easing.Evaluate(s.Progress, s.BeforeFlag) : double.NaN;
                return new ComputedAnimationTiming(tr.Delay, 0, tr.FillsForwards ? AnimationFill.Both : AnimationFill.Backwards, 0, 1, tr.Duration, AnimationPlaybackDirection.Normal, tr.Easing.Text, tr.EffectEnd,
                    tr.Duration, local, progress, s.InEffect ? s.Iteration : double.NaN, PhaseOf(s.Phase));
            }

            default:
                return default;
        }
    }

    private static AnimationPhase PhaseOf(EffectPhase p) => p switch
    {
        EffectPhase.Before => AnimationPhase.Before,
        EffectPhase.Active => AnimationPhase.Active,
        EffectPhase.After => AnimationPhase.After,
        _ => AnimationPhase.Idle,
    };

    internal List<AnimationKeyframe> KeyframesWithRangesOf(TimedAnimation core)
    {
        AttachForRanges(core);
        List<AnimationKeyframe> result = KeyframesOf(core);
        AnimationInstance? a = core is TransitionInstance t ? t.Override : core as AnimationInstance;
        if (a is null)
        {
            return result;
        }

        if (a.IsScript || a.KeyframesOverridden)
        {
            if (a.Ranged is { } placed && placed.Offsets.Length == result.Count)
            {
                for (int i = 0; i < result.Count; i++)
                {
                    if (result[i].TimelineOffset is not null)
                    {
                        result[i].ComputedOffset = AnimationController.ReportedOffset(placed.Offsets[i]);
                        result[i].IsAttachmentRangeEmpty = placed.ZeroLength;
                    }
                }
            }
        }
        else if (a.CssKeyframes is { RangeKeyframes.Count: > 0 } css)
        {
            MotionOf(core)?.AddRangeKeyframes(a, css, result);
        }

        return result;
    }

    internal static List<AnimationKeyframe> KeyframesOf(TimedAnimation core)
    {
        var result = new List<AnimationKeyframe>();
        switch (core)
        {
            case TransitionInstance { Override: { } replaced }:
                return KeyframesOf(replaced);
            case AnimationInstance a when a.IsScript || a.KeyframesOverridden:
                foreach (AnimationKeyframe k in a.Keyframes)
                {
                    result.Add(k.Clone());
                }

                break;
            case AnimationInstance { CssKeyframes: { } css }:
                foreach (ResolvedKeyframe frame in css.Keyframes)
                {
                    // A block with nothing to animate is no keyframe; the 0% and 100% frames the rule leaves out are (CSS Animations 2 section 4).
                    if (frame.Values.Count > 0 || frame.CustomValues.Count > 0)
                    {
                        result.Add(AnimationController.ReportedKeyframe(frame));
                    }
                }

                break;
            case TransitionInstance t:
            {
                if (t.CustomName is not null)
                {
                    result.Add(new AnimationKeyframe { Offset = 0, ComputedOffset = 0, Easing = "linear" }.Set(t.CustomName, t.CustomFrom));
                    result.Add(new AnimationKeyframe { Offset = 1, ComputedOffset = 1, Easing = "linear" }.Set(t.CustomName, t.CustomTo));
                    break;
                }

                string name = Properties.NameOf(t.Property);
                result.Add(new AnimationKeyframe { Offset = 0, ComputedOffset = 0, Easing = "linear" }.Set(name, ComputedValueText.Get(name, in t.From) ?? string.Empty));
                result.Add(new AnimationKeyframe { Offset = 1, ComputedOffset = 1, Easing = "linear" }.Set(name, ComputedValueText.Get(name, in t.To) ?? string.Empty));
                break;
            }
        }

        return result;
    }

    internal void SetScriptKeyframes(TimedAnimation core, IReadOnlyList<AnimationKeyframe> keyframes)
    {
        ScriptKeyframe[] frames = ScriptEffects.Prepare(keyframes, out AnimationKeyframe[] clones);
        if (MotionOf(core) is { } motion)
        {
            motion.ReplaceKeyframes(core, frames, clones);
            AnimationChanged(core);
        }
    }

    internal void RebuildScriptEffect(AnimationInstance a)
    {
        if (_page.Motion is { } motion)
        {
            motion.RebuildScript(a);
            AnimationChanged(a);
        }
    }
}

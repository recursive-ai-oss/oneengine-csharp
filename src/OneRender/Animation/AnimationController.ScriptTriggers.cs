using OneRender.Interaction;
using OneRender.Style;

namespace OneRender.Animation;

// Triggers made by script hold their animations themselves: one still fires when its animation's element has gone.
internal sealed partial class AnimationController
{
    // Only the triggers that hold an animation.
    private readonly List<ScriptTrigger> _scriptTriggers = [];

    /// <summary>Adds or changes an animation of a trigger. True when the animation was paused or played.</summary>
    internal bool AddTriggered(ScriptTrigger trigger, PageAnimation handle, AnimationInstance a, TriggerUse use)
    {
        if (a.Trigger is { } old)
        {
            if (!ReferenceEquals(old.Source, trigger))
            {
                throw new AnimationStateException("The animation has a trigger.");
            }

            old.Use = use;
            return false;
        }

        if (trigger.Animations.Count >= PageTimelineTrigger.MaxAnimations || (trigger.Animations.Count == 0 && _scriptTriggers.Count >= MaxTriggers))
        {
            throw new AnimationStateException("The most animations or triggers in use are reached.");
        }

        var binding = new TriggerBinding { Use = use, Source = trigger };
        if (trigger.Animations.Count == 0)
        {
            _scriptTriggers.Add(trigger);
        }

        trigger.Animations.Add((handle, a, binding));
        a.Trigger = binding;
        TriggeredCount++;

        bool idle = a.PlayState == PlayStateKind.Idle;
        if (ReferenceBoxes is ITimelineGeometry geometry)
        {
            _timelinePass++;
            geometry.BeginPass();
            EvaluateScript(geometry, trigger);
        }

        bool acted = Act(a, binding, trigger.Active);
        if (idle && a.PlayState == PlayStateKind.Idle)
        {
            try
            {
                a.Pause();
                acted = true;
            }
            catch (AnimationStateException)
            {
                // An infinite animation running backwards has no start to wait at.
            }
        }

        return acted;
    }

    /// <summary>Takes an animation from its script trigger.</summary>
    internal void Disarm(TimedAnimation t)
    {
        if (t is not AnimationInstance { Trigger.Source: { } trigger } a)
        {
            return;
        }

        for (int i = 0; i < trigger.Animations.Count; i++)
        {
            if (ReferenceEquals(trigger.Animations[i].Animation, a))
            {
                trigger.Animations.RemoveAt(i);
                break;
            }
        }

        if (trigger.Animations.Count == 0)
        {
            _scriptTriggers.Remove(trigger);
        }

        a.Trigger = null;
        TriggeredCount--;
    }

    // Called each pass: nothing is allocated while no trigger changes.
    private bool UpdateScriptTriggers(ITimelineGeometry geometry, bool ready = false)
    {
        bool changed = false;
        for (int i = 0; i < _scriptTriggers.Count; i++)
        {
            ScriptTrigger trigger = _scriptTriggers[i];
            EvaluateScript(geometry, trigger);
            for (int k = 0; k < trigger.Animations.Count; k++)
            {
                (PageAnimation handle, AnimationInstance a, TriggerBinding binding) = trigger.Animations[k];
                if (Act(a, binding, trigger.Active))
                {
                    handle.OverridePlayState();
                    if (ready)
                    {
                        ReadyNow(a);
                    }

                    Reconcile(a);
                    changed = true;
                }
            }
        }

        return changed;
    }

    private void EvaluateScript(ITimelineGeometry geometry, ScriptTrigger trigger)
    {
        if (!trigger.Watches)
        {
            return;
        }

        if (trigger.Timeline is not { } timeline)
        {
            // The document's timeline is inside its range from the start.
            trigger.Active = true;
            return;
        }

        Read(geometry, timeline);
        if (timeline.Active)
        {
            trigger.Active = InTriggerRange(timeline, trigger.Active, in trigger.ActivationStart, in trigger.ActivationEnd, in trigger.ActiveStart, in trigger.ActiveEnd);
        }
    }
}

/// <summary>What a script's timeline trigger watches, its state and its animations.</summary>
internal sealed class ScriptTrigger
{
    public bool Watches;
    public ProgressTimeline? Timeline;
    public TimelineRangeEdge ActivationStart, ActivationEnd, ActiveStart, ActiveEnd;
    public bool Active;
    public readonly List<(PageAnimation Handle, AnimationInstance Animation, TriggerBinding Binding)> Animations = [];
}

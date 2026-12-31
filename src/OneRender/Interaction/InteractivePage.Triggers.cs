using OneRender.Animation;
using OneRender.Style;

namespace OneRender.Interaction;

// Timeline triggers made by script (Animation Triggers 1 section 6).
public sealed partial class InteractivePage
{
    /// <summary>Makes a timeline trigger with no range (<c>new TimelineTrigger()</c>); set <see cref="PageTimelineTrigger.Ranges"/> to give it one.</summary>
    /// <returns>The trigger.</returns>
    public PageTimelineTrigger CreateTimelineTrigger() => new(this);

    internal void SetTriggerRanges(ScriptTrigger trigger, PageTriggerRange[] ranges)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (ranges.Length == 0)
        {
            trigger.Watches = false;
            trigger.Timeline = null;
            return;
        }

        PageTriggerRange range = ranges[0];
        if (range.Timeline is { } timeline && !ReferenceEquals(timeline.Page, this))
        {
            throw new ArgumentException("The timeline must be of this page.", nameof(ranges));
        }

        // All four are read before any is kept, so that a bad value leaves the trigger as it was.
        TimelineRangeEdge start = TriggerEdge(range.ActivationStart, true, false, nameof(ranges)), end = TriggerEdge(range.ActivationEnd, false, false, nameof(ranges));
        TimelineRangeEdge from = TriggerEdge(range.ActiveStart, true, true, nameof(ranges)), to = TriggerEdge(range.ActiveEnd, false, true, nameof(ranges));
        (trigger.ActivationStart, trigger.ActivationEnd, trigger.ActiveStart, trigger.ActiveEnd) = (start, end, from, to);
        trigger.Timeline = range.Timeline?.Progress;
        trigger.Watches = true;
    }

    private static TimelineRangeEdge TriggerEdge(string? value, bool start, bool allowAuto, string ranges)
    {
        if (allowAuto && value is not null && value.AsSpan().Trim().Equals("auto", StringComparison.OrdinalIgnoreCase))
        {
            return new TimelineRangeEdge(TimelineRangeName.Auto, Length.Auto);
        }

        return value is not null && StyleComputer.TryParseRangeEdge(value, start, out TimelineRangeEdge edge)
            ? edge
            : throw new ArgumentException("A value is no timeline range offset.", ranges);
    }

    internal void AddTriggered(ScriptTrigger trigger, PageAnimation animation, AnimationTriggerAction enter, AnimationTriggerAction exit)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(animation);
        if ((uint)enter > (uint)AnimationTriggerAction.Replay || (uint)exit > (uint)AnimationTriggerAction.Replay)
        {
            throw new ArgumentOutOfRangeException(nameof(enter));
        }

        if (!ReferenceEquals(animation.Page, this) || animation.Core is not AnimationInstance a)
        {
            throw new ArgumentException("The animation must be a keyframe animation of this page.", nameof(animation));
        }

        PrepareAnimationOperation();
        AnimationController motion = _page.Motion ?? throw new AnimationStateException("The page does not animate.");
        var use = new TriggerUse(null, (TriggerAction)(byte)enter, (TriggerAction)(byte)exit);
        if (motion.AddTriggered(trigger, animation, a, use))
        {
            animation.OverridePlayState();
            AnimationChanged(a);
        }
    }

    internal void RemoveTriggered(ScriptTrigger trigger, PageAnimation animation)
    {
        ArgumentNullException.ThrowIfNull(animation);
        if (ReferenceEquals(animation.Page, this) && animation.Core is AnimationInstance { Trigger.Source: { } held } a && ReferenceEquals(held, trigger))
        {
            _page.Motion?.Disarm(a);
        }
    }
}

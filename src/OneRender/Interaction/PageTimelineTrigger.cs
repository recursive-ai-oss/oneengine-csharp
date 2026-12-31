using OneRender.Animation;
using OneRender.Style;

namespace OneRender.Interaction;

/// <summary>What a trigger does to an animation when it activates or deactivates (Animation Triggers 1 section 2.1).</summary>
public enum AnimationTriggerAction
{
    /// <summary>Nothing.</summary>
    None,

    /// <summary>Plays the animation.</summary>
    Play,

    /// <summary>Plays the animation unless it has finished.</summary>
    PlayOnce,

    /// <summary>Plays with a positive playback rate.</summary>
    PlayForwards,

    /// <summary>Plays with a negative playback rate.</summary>
    PlayBackwards,

    /// <summary>Pauses a playing animation.</summary>
    Pause,

    /// <summary>Pauses the animation at its start.</summary>
    Reset,

    /// <summary>Plays the animation again from its start.</summary>
    Replay,
}

/// <summary>
/// The timeline a trigger watches and its two ranges, each end written as <c>animation-range-start</c> and <c>-end</c> write them. The
/// trigger activates inside the activation range and deactivates outside the active range, which never is smaller than the activation range.
/// </summary>
public sealed class PageTriggerRange
{
    /// <summary>The timeline watched; null or the document timeline is always inside the range.</summary>
    public PageTimeline? Timeline { get; init; }

    /// <summary>Where the activation range begins; <c>normal</c> by default.</summary>
    public string ActivationStart { get; init; } = "normal";

    /// <summary>Where the activation range ends; <c>normal</c> by default.</summary>
    public string ActivationEnd { get; init; } = "normal";

    /// <summary>Where the active range begins; <c>auto</c>, the default, is the activation range's start.</summary>
    public string ActiveStart { get; init; } = "auto";

    /// <summary>Where the active range ends; <c>auto</c>, the default, is the activation range's end.</summary>
    public string ActiveEnd { get; init; } = "auto";
}

/// <summary>
/// A timeline trigger made by script (<c>new TimelineTrigger(ranges)</c>): it starts, pauses or turns round the animations added to it as
/// its timeline enters and leaves its range. A trigger with no range never does anything.
/// </summary>
public sealed class PageTimelineTrigger
{
    /// <summary>The most ranges a trigger takes; browsers take one.</summary>
    public const int MaxRanges = 1;

    /// <summary>The most animations one trigger holds.</summary>
    public const int MaxAnimations = 1_000;

    private readonly InteractivePage _page;
    private PageTriggerRange[] _ranges = [];

    internal PageTimelineTrigger(InteractivePage page) => _page = page;

    internal ScriptTrigger Core { get; } = new();

    /// <summary>The ranges watched. The values are read when the list is set.</summary>
    /// <exception cref="ArgumentException">More than <see cref="MaxRanges"/> ranges, a value that is no range offset, or a timeline of another page.</exception>
    /// <exception cref="ObjectDisposedException">The page has been disposed.</exception>
    public IReadOnlyList<PageTriggerRange> Ranges
    {
        get => _ranges;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            if (value.Count > MaxRanges)
            {
                throw new ArgumentException("A timeline trigger takes one range.", nameof(value));
            }

            var ranges = new PageTriggerRange[value.Count];
            for (int i = 0; i < ranges.Length; i++)
            {
                ranges[i] = value[i] ?? throw new ArgumentException("A range is null.", nameof(value));
            }

            _page.SetTriggerRanges(Core, ranges);
            _ranges = ranges;
        }
    }

    /// <summary>
    /// Adds an animation, or changes what the trigger does to one it holds. An animation that has not started waits, paused at its start,
    /// unless the trigger is active now.
    /// </summary>
    /// <param name="animation">An animation of this page.</param>
    /// <param name="enter">What is done when the trigger activates.</param>
    /// <param name="exit">What is done when it deactivates.</param>
    /// <exception cref="ArgumentException">The animation is of another page or is a CSS transition.</exception>
    /// <exception cref="AnimationStateException">Another trigger holds the animation, or a limit is reached.</exception>
    /// <exception cref="ObjectDisposedException">The page has been disposed.</exception>
    public void AddAnimation(PageAnimation animation, AnimationTriggerAction enter, AnimationTriggerAction exit = AnimationTriggerAction.None) =>
        _page.AddTriggered(Core, animation, enter, exit);

    /// <summary>Takes an animation away; it stays as it is.</summary>
    /// <param name="animation">The animation; one the trigger does not hold is ignored.</param>
    public void RemoveAnimation(PageAnimation animation) => _page.RemoveTriggered(Core, animation);

    /// <summary>The animations held, in the order they were added.</summary>
    /// <returns>A new list.</returns>
    public IReadOnlyList<PageAnimation> GetAnimations()
    {
        var list = new PageAnimation[Core.Animations.Count];
        for (int i = 0; i < list.Length; i++)
        {
            list[i] = Core.Animations[i].Handle;
        }

        return list;
    }
}

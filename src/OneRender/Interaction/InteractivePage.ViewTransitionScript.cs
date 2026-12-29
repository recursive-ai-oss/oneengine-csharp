using OneRender.Animation;
using OneRender.Tree;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;

namespace OneRender.Interaction;

// What script asks of the pseudo-elements of a view transition: their styles and their animations (CSS View Transitions 1 section
// 4.2, Web Animations 1 section 6.14). The pseudo-elements and their animations live in the transition's own tree and controller.
public sealed partial class InteractivePage
{
    /// <summary>
    /// <c>element.animate(keyframes, { pseudoElement })</c> on the document element for a view transition pseudo-element. While the
    /// pseudo-element does not exist the animation is made and has nothing to show.
    /// </summary>
    /// <param name="pseudoElement"><c>::view-transition</c>, or <c>::view-transition-group(name)</c> and its group-children, image-pair, old and new likewise.</param>
    /// <param name="keyframes">The keyframes.</param>
    /// <param name="timing">The timing; null is the default timing.</param>
    /// <param name="composite">The composite operation.</param>
    /// <param name="timeline">The timeline; null is the document's.</param>
    /// <param name="play">Whether the animation starts playing.</param>
    /// <exception cref="ArgumentException">The text does not name a view transition pseudo-element.</exception>
    public PageAnimation AnimateViewTransition(string pseudoElement, IReadOnlyList<AnimationKeyframe> keyframes, AnimationTiming? timing = null,
        AnimationComposite composite = AnimationComposite.Replace, PageTimeline? timeline = null, bool play = true) =>
        AnimateViewTransition(default, pseudoElement, keyframes, timing, composite, timeline, play);

    /// <summary><c>element.animate(keyframes, { pseudoElement })</c> for a pseudo-element of an element's view transition.</summary>
    /// <param name="scope">The element whose transition it is; default for the document element's.</param>
    /// <param name="pseudoElement">As for the overload without <paramref name="scope"/>.</param>
    /// <param name="keyframes">The keyframes.</param>
    /// <param name="timing">The timing; null is the default timing.</param>
    /// <param name="composite">The composite operation.</param>
    /// <param name="timeline">The timeline; null is the document's.</param>
    /// <param name="play">Whether the animation starts playing.</param>
    /// <exception cref="ArgumentException">The text does not name a view transition pseudo-element.</exception>
    public PageAnimation AnimateViewTransition(MutableNode scope, string pseudoElement, IReadOnlyList<AnimationKeyframe> keyframes, AnimationTiming? timing = null,
        AnimationComposite composite = AnimationComposite.Replace, PageTimeline? timeline = null, bool play = true)
    {
        ArgumentNullException.ThrowIfNull(pseudoElement);
        ArgumentNullException.ThrowIfNull(keyframes);
        if (!TryParseViewTransitionPseudo(pseudoElement, out ViewTransitionPart part, out string? name))
        {
            throw new ArgumentException("Not a view transition pseudo-element.", nameof(pseudoElement));
        }

        FlushPending();
        ViewTransitionOverlay? overlay = Find(scope.IsNull ? default : ScopeOf(scope))?.Overlay;
        int node = overlay?.NodeOf(part, name) ?? -1;
        PageAnimation animation = AddAnimation(default, -1, PseudoElementTarget.None, keyframes, timing, composite, timeline, play);
        if (node >= 0)
        {
            var instance = (AnimationInstance)animation.Core;
            _waiting.Remove(instance);
            instance.Waiting = false;
            instance.Owner = overlay!.Motion;
            instance.Key = -2 - node;
            overlay.Motion.AdvanceClock(_motionNow);
            AnimationChanged(instance);
        }

        return animation;
    }

    /// <summary>
    /// The resolved value <c>getComputedStyle(documentElement, pseudoElement)</c> gives for a view transition pseudo-element, its
    /// animations applied.
    /// </summary>
    /// <param name="pseudoElement">As for <see cref="AnimateViewTransition(string, IReadOnlyList{AnimationKeyframe}, AnimationTiming?, AnimationComposite, PageTimeline?, bool)"/>.</param>
    /// <param name="property">The CSS property name.</param>
    /// <returns>The value, or null when the text does not name a view transition pseudo-element.</returns>
    public string? GetViewTransitionValue(string pseudoElement, string property) => GetViewTransitionValue(default(MutableNode), pseudoElement, property);

    /// <summary>The resolved value of a property of a pseudo-element of an element's view transition.</summary>
    /// <param name="scope">The element whose transition it is; default for the document element's.</param>
    /// <param name="pseudoElement">As for <see cref="AnimateViewTransition(string, IReadOnlyList{AnimationKeyframe}, AnimationTiming?, AnimationComposite, PageTimeline?, bool)"/>.</param>
    /// <param name="property">The CSS property name.</param>
    /// <returns>The value, or null when the text does not name a view transition pseudo-element.</returns>
    public string? GetViewTransitionValue(MutableNode scope, string pseudoElement, string property)
    {
        ArgumentNullException.ThrowIfNull(pseudoElement);
        ArgumentNullException.ThrowIfNull(property);
        if (!TryParseViewTransitionPseudo(pseudoElement, out ViewTransitionPart part, out string? name))
        {
            return null;
        }

        FlushPending();
        RefreshViewTransitionStyles();
        MutableNode element = scope.IsNull ? default : ScopeOf(scope);
        if (Find(element)?.Overlay is { } overlay && overlay.NodeOf(part, name) is >= 0 and var node)
        {
            return overlay.Value(node, property);
        }

        StyleSource styles = CurrentStyleSource();
        Node root = element.IsNull ? ViewTransitionOverlay.DocumentElement(styles.Document) : _bridge.ToNode(element);
        if (root.IsNull)
        {
            return string.Empty;
        }

        // The pseudo-elements inherit down their tree (section 5), so the ones above are cascaded first.
        ComputedStyle style = styles.GetStyle(root);
        foreach (ViewTransitionPart above in PathTo(part))
        {
            style = styles.GetViewTransitionStyle(root, new ViewTransitionPseudoElement(above, name), style, ViewTransitionOverlay.UserAgentOf(above));
        }

        return style.GetPropertyValue(property);
    }

    private static ViewTransitionPart[] PathTo(ViewTransitionPart part) => part switch
    {
        ViewTransitionPart.Root or ViewTransitionPart.Group => [part],
        ViewTransitionPart.GroupChildren or ViewTransitionPart.ImagePair => [ViewTransitionPart.Group, part],
        _ => [ViewTransitionPart.Group, ViewTransitionPart.ImagePair, part],
    };

    internal static bool TryParseViewTransitionPseudo(string text, out ViewTransitionPart part, out string? name)
    {
        part = ViewTransitionPart.Root;
        name = null;
        const string prefix = "::view-transition";
        if (!text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        ReadOnlySpan<char> rest = text.AsSpan(prefix.Length);
        if (rest.IsEmpty)
        {
            return true;
        }

        int open = rest.IndexOf('(');
        if (open < 0)
        {
            return false;
        }

        ReadOnlySpan<char> kind = rest[..open];
        if (kind.Equals("-group-children", StringComparison.OrdinalIgnoreCase))
        {
            part = ViewTransitionPart.GroupChildren;
        }
        else if (kind.Equals("-group", StringComparison.OrdinalIgnoreCase))
        {
            part = ViewTransitionPart.Group;
        }
        else if (kind.Equals("-image-pair", StringComparison.OrdinalIgnoreCase))
        {
            part = ViewTransitionPart.ImagePair;
        }
        else if (kind.Equals("-old", StringComparison.OrdinalIgnoreCase))
        {
            part = ViewTransitionPart.Old;
        }
        else if (kind.Equals("-new", StringComparison.OrdinalIgnoreCase))
        {
            part = ViewTransitionPart.New;
        }
        else
        {
            return false;
        }

        // CSS Syntax 3 section 5: the end of the text closes a block left open.
        string argument = (rest[^1] == ')' ? rest[(open + 1)..^1] : rest[(open + 1)..]).Trim().ToString();
        if (argument is "" or "*")
        {
            return false;
        }

        name = CssNames.Unescape(argument);
        return true;
    }

    // CSS Animations 2 getKeyframes(): the end the user agent's group animation leaves out is the pseudo-element's own value.
    internal void CompleteViewTransitionKeyframes(TimedAnimation core, List<AnimationKeyframe> keyframes)
    {
        if (core.Key > -2 || AnimationKeys.IsPseudo(core.Key) || core is not AnimationInstance { CssKeyframes: { } css } a
            || !a.Name.StartsWith("-ua-view-transition-group-", StringComparison.Ordinal) || OverlayOf(core) is not { } overlay
            || keyframes.Count == 0 || keyframes[^1].Offset == 1)
        {
            return;
        }

        var end = new AnimationKeyframe { Offset = 1, ComputedOffset = 1, Easing = keyframes[^1].Easing };
        foreach (ResolvedKeyframe frame in css.Keyframes)
        {
            foreach (KeyframeValue value in frame.Values)
            {
                end.Set(value.Property, overlay.Cascaded(-2 - core.Key, value.Property));
            }
        }

        keyframes.Add(end);
    }

    // The controller an animation belongs to: the page's, or a running transition's.
    private AnimationController? MotionOf(TimedAnimation core) => OverlayOf(core)?.Motion ?? _page.Motion;

    private ActiveTransition? TransitionOf(TimedAnimation core)
    {
        if (_transition?.Overlay is { } document && core.Owner == document.Motion)
        {
            return _transition;
        }

        foreach (ActiveTransition active in _scoped)
        {
            if (active.Overlay is { } overlay && core.Owner == overlay.Motion)
            {
                return active;
            }
        }

        return null;
    }

    private ViewTransitionOverlay? OverlayOf(TimedAnimation core) => TransitionOf(core)?.Overlay;

    // The pseudo-element an animation of a view transition is on, or null for any other.
    internal string? ViewTransitionPseudoOf(TimedAnimation core) =>
        core.Key <= -2 && !AnimationKeys.IsPseudo(core.Key) ? OverlayOf(core)?.SelectorOf(-2 - core.Key) : null;
}

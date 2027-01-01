using OneRender.Animation;
using OneRender.Animation.Smil;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;

namespace OneRender.Interaction;

// Time control, values and events of SVG animation elements (SVG Animations 2), for script and hosts.
public sealed partial class InteractivePage
{
    private readonly HashSet<string> _svgHeard = new(StringComparer.Ordinal);
    private readonly HashSet<string> _svgAwaited = new(StringComparer.Ordinal);
    private List<SmilEvent>? _svgEvents;

    // The animations keep their state across edits by the identity of the mutable document's nodes.
    private void HookSvgAnimations(double startMs)
    {
        if (_page.Motion is not { } motion)
        {
            return;
        }

        motion.Smil.Restart(startMs / 1000);
        // A page made from HTML follows a mutable document only from its first edit on, so this looks each time.
        motion.NodeIdentity = document => _mutable is null ? static n => (ulong)n.Index
            : _snap is { } snap && ReferenceEquals(document, snap.Document) ? n => snap.ToMutable(n).Key : null;

        motion.Smil.Forget();
        motion.SampleSmil(startMs);
        _page.RemakeSvgs(noteChange: false);
        ListenForSvgAnimations(motion);
        ShowSvgClasses(default);
    }

    // Begin and end lists that name events hear them wherever they are dispatched in the page.
    private void ListenForSvgAnimations(AnimationController motion)
    {
        if (!motion.Smil.HasAnimations)
        {
            return;
        }

        _svgAwaited.Clear();
        motion.Smil.EventNames(_svgAwaited);
        foreach (string type in _svgAwaited)
        {
            if (_svgHeard.Add(type))
            {
                _events.AddEventListener(EventTarget.Window, type, OnSvgAwaited, new EventListenerOptions { Capture = true });
            }
        }
    }

    private bool _showingSvgEvent;

    private void OnSvgAwaited(DomEvent e)
    {
        if (_page.Motion is { } motion)
        {
            // The host asks for no frame after a script's event, so what it began shows now. An event raised by doing so only records
            // its instance time, which keeps an animation that waits on its own events from going round.
            if (motion.Smil.OnEvent(e.Type, e.Target.Node, e.Bubbles, (e as KeyboardEvent)?.Key, _motionNow / 1000) && !_showingSvgEvent && !_flushing)
            {
                _showingSvgEvent = true;
                try
                {
                    ShowSvgAnimations();
                }
                finally
                {
                    _showingSvgEvent = false;
                }
            }
        }
    }

    // Shows the animations as they are now, for a change script made or an edit of the document.
    private void ShowSvgAnimations()
    {
        if (_page.Motion is { } motion)
        {
            ShowMotion(motion);
            ListenForSvgAnimations(motion);
        }
    }

    // After an edit of the document the animations are read from it again and the drawings written with what they show.
    private void ShowEditedSvgAnimations()
    {
        if (_flushing || _disposed || HasPendingChanges || _page.Motion is not { } motion || !motion.Smil.IsStale(_page.Document))
        {
            return;
        }

        Document document = _page.Document;
        if (motion.NodeIdentity is { } identities && identities(document) is { } identity)
        {
            motion.Smil.Sync(document, identity);
            if (motion.Smil.HasTimelines)
            {
                ShowSvgAnimations();
            }
            else
            {
                _carryOutcome |= ShowSvgClasses(default);
            }
        }
    }

    // The class values the styles of the page were last read with.
    private IReadOnlyDictionary<int, string>? _svgClasses;

    // An animation of `class` changes what selectors read and no attribute, so the document is styled again when what it shows
    // changes, and for each new version of the document while it shows something.
    private InputOutcome ShowSvgClasses(CancellationToken ct)
    {
        Document document = _page.Document;
        if (_page.Motion is not { } motion || motion.Smil.IsStale(document))
        {
            return InputOutcome.None;
        }

        IReadOnlyDictionary<int, string>? shown = motion.Smil.Classes;
        if (ReferenceEquals(shown, _svgClasses) && ReferenceEquals(shown, document.StyleClasses))
        {
            return InputOutcome.None;
        }

        _svgClasses = shown;
        document.StyleClasses = shown;
        DocumentStyles view = CurrentView().Reread(ct);
        _view = view;
        _live = null;
        return ShowStyles(view, true, false, -1, null, ct);
    }

    // Sends the begin, end and repeat events of the last advance. A listener may call back in, so they are taken first.
    private void DispatchSvgEvents(AnimationController motion)
    {
        ListenForSvgAnimations(motion);
        if (!motion.Smil.HasAnimations)
        {
            return;
        }

        List<SmilEvent> batch = _svgEvents ?? [];
        _svgEvents = null;
        batch.Clear();
        motion.Smil.TakeEvents(batch);
        foreach (SmilEvent timed in batch)
        {
            Node target = timed.Element.Node;
            if (target.IsNull || !ReferenceEquals(target.Document, _page.Document))
            {
                continue;
            }

            string type = timed.Kind switch
            {
                SmilEventKind.Begin => "beginEvent",
                SmilEventKind.End => "endEvent",
                _ => "repeatEvent",
            };
            var e = new SvgTimeEvent(type, timed.Iteration);
            e.Reset(type, false, false, _lastTime);
            _events.Dispatch(e, TargetOf(target));
        }

        batch.Clear();
        _svgEvents = batch;
    }

    // The time container of an element's outermost svg, with the animations brought up to date.
    private SmilTimeline? SvgTimelineOf(Node element)
    {
        CheckPageNode(element);
        FlushPending();
        ShowSvgAnimations();
        return _page.Motion?.Smil.TimelineOf(element);
    }

    private SmilElement? SvgAnimationOf(Node animation, out SmilTimeline? timeline)
    {
        CheckPageNode(animation);
        FlushPending();
        ShowSvgAnimations();
        timeline = null;
        return _page.Motion?.Smil.ElementOf(animation, out timeline);
    }

    private void CheckPageNode(Node node)
    {
        if (node.IsNull || !ReferenceEquals(node.Document, _page.Document))
        {
            throw new ArgumentException("The node is not of the current page.", nameof(node));
        }
    }

    /// <summary>
    /// Makes the time now given the document time 0 of the SVG animations, which a browser does when the document has loaded. Without a
    /// call, document time 0 is <see cref="InteractionOptions.AnimationStartTime"/>.
    /// </summary>
    /// <param name="nowMs">A time on the clock of <see cref="Advance"/>, in milliseconds.</param>
    public void StartSvgTimelines(double nowMs)
    {
        if (_page.Motion is { } motion && double.IsFinite(nowMs))
        {
            FlushPending();
            motion.Smil.Restart(nowMs / 1000);
            ShowSvgAnimations();
        }
    }

    /// <summary><c>SVGSVGElement.getCurrentTime()</c>: the document time, in seconds, of the time container of an element's outermost svg.</summary>
    /// <param name="svg">An element of an <c>svg</c> of the current page.</param>
    /// <returns>The time; 0 outside an <c>svg</c>.</returns>
    /// <exception cref="ArgumentException">The node is not of the current page.</exception>
    public double GetSvgCurrentTime(Node svg) => SvgTimelineOf(svg)?.DocumentTime(_motionNow / 1000) ?? 0;

    /// <summary><c>SVGSVGElement.setCurrentTime()</c>: moves the time container to a document time, forwards or backwards.</summary>
    /// <param name="svg">An element of an <c>svg</c> of the current page.</param>
    /// <param name="seconds">The new document time; negative values are taken as 0 and values that are not finite ignored.</param>
    /// <returns>What changed on the page.</returns>
    /// <exception cref="ArgumentException">The node is not of the current page.</exception>
    public InputOutcome SetSvgCurrentTime(Node svg, double seconds)
    {
        if (SvgTimelineOf(svg) is { } timeline && double.IsFinite(seconds))
        {
            timeline.Seek(Math.Clamp(seconds, 0, 1e12), _motionNow / 1000);
            ShowSvgAnimations();
        }

        return _carryOutcome;
    }

    /// <summary><c>SVGSVGElement.pauseAnimations()</c>: stops the document time of the element's time container.</summary>
    /// <param name="svg">An element of an <c>svg</c> of the current page.</param>
    /// <exception cref="ArgumentException">The node is not of the current page.</exception>
    public void PauseSvgAnimations(Node svg) => SvgTimelineOf(svg)?.Pause(_motionNow / 1000);

    /// <summary><c>SVGSVGElement.unpauseAnimations()</c>: lets the document time run on from where it stopped.</summary>
    /// <param name="svg">An element of an <c>svg</c> of the current page.</param>
    /// <exception cref="ArgumentException">The node is not of the current page.</exception>
    public void UnpauseSvgAnimations(Node svg) => SvgTimelineOf(svg)?.Unpause(_motionNow / 1000);

    /// <summary><c>SVGSVGElement.animationsPaused()</c>.</summary>
    /// <param name="svg">An element of an <c>svg</c> of the current page.</param>
    /// <returns>True when the element's time container is paused.</returns>
    /// <exception cref="ArgumentException">The node is not of the current page.</exception>
    public bool AreSvgAnimationsPaused(Node svg) => SvgTimelineOf(svg)?.Paused ?? false;

    /// <summary><c>SVGAnimationElement.beginElementAt()</c>; <c>beginElement()</c> is an offset of 0.</summary>
    /// <param name="animation">An animation element of the current page.</param>
    /// <param name="offsetSeconds">Seconds after the current document time; not finite values are ignored.</param>
    /// <returns>What changed on the page.</returns>
    /// <exception cref="ArgumentException">The node is not of the current page.</exception>
    public InputOutcome BeginSvgElement(Node animation, double offsetSeconds = 0) => AddSvgInstance(animation, begin: true, offsetSeconds);

    /// <summary><c>SVGAnimationElement.endElementAt()</c>; <c>endElement()</c> is an offset of 0.</summary>
    /// <param name="animation">An animation element of the current page.</param>
    /// <param name="offsetSeconds">Seconds after the current document time; not finite values are ignored.</param>
    /// <returns>What changed on the page.</returns>
    /// <exception cref="ArgumentException">The node is not of the current page.</exception>
    public InputOutcome EndSvgElement(Node animation, double offsetSeconds = 0) => AddSvgInstance(animation, begin: false, offsetSeconds);

    private InputOutcome AddSvgInstance(Node animation, bool begin, double offset)
    {
        // Ending an element that is not running and names no end times of its own leaves nothing to remember.
        if (SvgAnimationOf(animation, out SmilTimeline? timeline) is { } element && double.IsFinite(offset)
            && (begin || element.Ends is not null || element.Current is not null))
        {
            double now = timeline!.DocumentTime(_motionNow / 1000);
            timeline.AdvanceTo(now);
            timeline.AddInstance(element, begin, now + offset);
            ShowSvgAnimations();
        }

        return _carryOutcome;
    }

    /// <summary><c>SVGAnimationElement.getStartTime()</c>: when the current interval begins, in seconds of document time.</summary>
    /// <param name="animation">An animation element of the current page.</param>
    /// <param name="seconds">The begin of the interval that is running or comes next.</param>
    /// <returns>False when there is no such interval, which script reports as <c>InvalidStateError</c>.</returns>
    /// <exception cref="ArgumentException">The node is not of the current page.</exception>
    public bool TryGetSvgStartTime(Node animation, out double seconds)
    {
        SmilInterval? interval = SvgAnimationOf(animation, out _)?.Current;
        seconds = interval?.Begin ?? 0;
        return interval is not null;
    }

    /// <summary><c>SVGAnimationElement.getSimpleDuration()</c>, in seconds.</summary>
    /// <param name="animation">An animation element of the current page.</param>
    /// <param name="seconds">The simple duration.</param>
    /// <returns>False when it is indefinite, which script reports as <c>NotSupportedError</c>.</returns>
    /// <exception cref="ArgumentException">The node is not of the current page.</exception>
    public bool TryGetSvgSimpleDuration(Node animation, out double seconds)
    {
        double simple = SvgAnimationOf(animation, out _)?.Simple ?? double.PositiveInfinity;
        bool known = double.IsFinite(simple);
        seconds = known ? simple : 0;
        return known;
    }

    /// <summary><c>SVGAnimationElement.targetElement</c>.</summary>
    /// <param name="animation">An animation element of the current page.</param>
    /// <returns>The element it animates; the null node when it has none.</returns>
    /// <exception cref="ArgumentException">The node is not of the current page.</exception>
    public Node GetSvgAnimationTarget(Node animation) => SvgAnimationOf(animation, out _)?.Target ?? default;

    /// <summary>
    /// The text an animation currently gives an attribute of an SVG element (the <c>animVal</c> of SVG 2), to be read as the content
    /// attribute would be. Null when nothing animates it, so the attribute's own value stands.
    /// </summary>
    /// <param name="element">An element of the current page.</param>
    /// <param name="attribute">The attribute name, as <c>attributeName</c> writes it (<c>href</c> also for <c>xlink:href</c>).</param>
    /// <returns>The animated text, or null.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="attribute"/> is null.</exception>
    /// <exception cref="ArgumentException">The node is not of the current page.</exception>
    public string? GetSvgAnimatedAttribute(Node element, string attribute)
    {
        ArgumentNullException.ThrowIfNull(attribute);
        SmilOverride? shown = SvgOverrideOf(element);
        return shown?.Attributes?.GetValueOrDefault(attribute) ?? shown?.Properties?.GetValueOrDefault(attribute);
    }

    /// <summary>The supplemental transform <c>animateMotion</c> gives an element now, as a transform list that applies outside its own transform.</summary>
    /// <param name="element">An element of the current page.</param>
    /// <returns>A transform list such as <c>translate(10 20) rotate(45)</c>, or null.</returns>
    /// <exception cref="ArgumentException">The node is not of the current page.</exception>
    public string? GetSvgMotionTransform(Node element) => SvgOverrideOf(element)?.Motion;

    private SmilOverride? SvgOverrideOf(Node element)
    {
        CheckPageNode(element);
        FlushPending();
        if (_page.Motion is not { } motion)
        {
            return null;
        }

        ShowSvgAnimations();
        return motion.Smil.Of(element);
    }

    // The computed value of a property an animation element drives, on the element or inherited from an ancestor it drives.
    private string? SvgAnimatedProperty(AnimationController motion, Node element, string property)
    {
        if (element.Namespace != ElementNamespace.Svg || !motion.Smil.HasAnimations)
        {
            return null;
        }

        string name = property.ToLowerInvariant();
        if (name == "d")
        {
            // SVG 2 section 9.3.1: the attribute an animation element changes is the d property's presentational hint.
            SmilOverride? own = motion.Smil.Of(element);
            string? data = own?.Attributes?.GetValueOrDefault(name) ?? own?.Properties?.GetValueOrDefault(name);
            return data is null || CascadeOf(element).IsDeclared(name) && !element.HasAttribute(name) ? null
                : data.Length == 0 || data == "none" ? "none" : "path(\"" + RecursiveAI.OneHtml.Css.SvgPathCommands.Canonical(data) + "\")";
        }

        if (!SmilController.IsProperty(name))
        {
            return null;
        }

        string? value = null;
        for (Node n = element; !n.IsNull && n.Kind == NodeKind.Element; n = n.Parent)
        {
            if (motion.Smil.Of(n)?.Properties?.GetValueOrDefault(name) is { } shown)
            {
                value = shown;
                break;
            }

            // On an animation element `fill` is timing, not the paint.
            if (!SmilController.IsInherited(name) || CascadeOf(n).IsDeclared(name) || (n.HasAttribute(name) && !(name == "fill" && n.LocalName is "animate" or "set" or "animateTransform" or "animateMotion")))
            {
                break;
            }
        }

        // CSS Color 4 section 4.4: a paint that says currentColor follows the colour an animation gives.
        if (name is "fill" or "stroke" or "stop-color" or "flood-color" or "lighting-color"
            && (value ?? motion.Smil.Underlying(element, name, CascadeOf)).Equals("currentcolor", StringComparison.OrdinalIgnoreCase))
        {
            return SvgAnimatedProperty(motion, element, "color");
        }

        if (value is null)
        {
            return null;
        }

        // CSSOM: lengths read in pixels.
        return name is "stroke-width" or "stroke-dashoffset" or "font-size" or "letter-spacing" or "word-spacing" && SmilSyntax.TryNumber(value, out _)
            ? value + "px" : value;
    }

    // The same members for a node of the mutable document the page follows. Pending edits are shown first; a node that is not attached
    // has no animations, so it reads as nothing and changes nothing.

    /// <summary><see cref="GetSvgCurrentTime(Node)"/> for a node of the mutable document.</summary>
    /// <exception cref="InvalidOperationException">The page follows no mutable document.</exception>
    /// <exception cref="ArgumentException">The node belongs to another document.</exception>
    /// <param name="svg">An element of an <c>svg</c>.</param>
    /// <returns>The document time in seconds.</returns>
    public double GetSvgCurrentTime(MutableNode svg) => NodeOf(svg) is { IsNull: false } n ? GetSvgCurrentTime(n) : 0;

    /// <summary><see cref="SetSvgCurrentTime(Node, double)"/> for a node of the mutable document.</summary>
    /// <exception cref="InvalidOperationException">The page follows no mutable document.</exception>
    /// <exception cref="ArgumentException">The node belongs to another document.</exception>
    /// <param name="svg">An element of an <c>svg</c>.</param>
    /// <param name="seconds">The new document time.</param>
    /// <returns>What changed on the page.</returns>
    public InputOutcome SetSvgCurrentTime(MutableNode svg, double seconds) => NodeOf(svg) is { IsNull: false } n ? SetSvgCurrentTime(n, seconds) : InputOutcome.None;

    /// <summary><see cref="PauseSvgAnimations(Node)"/> for a node of the mutable document.</summary>
    /// <exception cref="InvalidOperationException">The page follows no mutable document.</exception>
    /// <exception cref="ArgumentException">The node belongs to another document.</exception>
    /// <param name="svg">An element of an <c>svg</c>.</param>
    public void PauseSvgAnimations(MutableNode svg)
    {
        if (NodeOf(svg) is { IsNull: false } n)
        {
            PauseSvgAnimations(n);
        }
    }

    /// <summary><see cref="UnpauseSvgAnimations(Node)"/> for a node of the mutable document.</summary>
    /// <exception cref="InvalidOperationException">The page follows no mutable document.</exception>
    /// <exception cref="ArgumentException">The node belongs to another document.</exception>
    /// <param name="svg">An element of an <c>svg</c>.</param>
    public void UnpauseSvgAnimations(MutableNode svg)
    {
        if (NodeOf(svg) is { IsNull: false } n)
        {
            UnpauseSvgAnimations(n);
        }
    }

    /// <summary><see cref="AreSvgAnimationsPaused(Node)"/> for a node of the mutable document.</summary>
    /// <exception cref="InvalidOperationException">The page follows no mutable document.</exception>
    /// <exception cref="ArgumentException">The node belongs to another document.</exception>
    /// <param name="svg">An element of an <c>svg</c>.</param>
    /// <returns>True when paused.</returns>
    public bool AreSvgAnimationsPaused(MutableNode svg) => NodeOf(svg) is { IsNull: false } n && AreSvgAnimationsPaused(n);

    /// <summary><see cref="BeginSvgElement(Node, double)"/> for a node of the mutable document.</summary>
    /// <exception cref="InvalidOperationException">The page follows no mutable document.</exception>
    /// <exception cref="ArgumentException">The node belongs to another document.</exception>
    /// <param name="animation">An animation element.</param>
    /// <param name="offsetSeconds">Seconds after the current document time.</param>
    /// <returns>What changed on the page.</returns>
    public InputOutcome BeginSvgElement(MutableNode animation, double offsetSeconds = 0) => NodeOf(animation) is { IsNull: false } n ? BeginSvgElement(n, offsetSeconds) : InputOutcome.None;

    /// <summary><see cref="EndSvgElement(Node, double)"/> for a node of the mutable document.</summary>
    /// <exception cref="InvalidOperationException">The page follows no mutable document.</exception>
    /// <exception cref="ArgumentException">The node belongs to another document.</exception>
    /// <param name="animation">An animation element.</param>
    /// <param name="offsetSeconds">Seconds after the current document time.</param>
    /// <returns>What changed on the page.</returns>
    public InputOutcome EndSvgElement(MutableNode animation, double offsetSeconds = 0) => NodeOf(animation) is { IsNull: false } n ? EndSvgElement(n, offsetSeconds) : InputOutcome.None;

    /// <summary><see cref="TryGetSvgStartTime(Node, out double)"/> for a node of the mutable document.</summary>
    /// <exception cref="InvalidOperationException">The page follows no mutable document.</exception>
    /// <exception cref="ArgumentException">The node belongs to another document.</exception>
    /// <param name="animation">An animation element.</param>
    /// <param name="seconds">The result, in seconds.</param>
    /// <returns>True when there is one.</returns>
    public bool TryGetSvgStartTime(MutableNode animation, out double seconds)
    {
        seconds = 0;
        return NodeOf(animation) is { IsNull: false } n && TryGetSvgStartTime(n, out seconds);
    }

    /// <summary><see cref="TryGetSvgSimpleDuration(Node, out double)"/> for a node of the mutable document.</summary>
    /// <exception cref="InvalidOperationException">The page follows no mutable document.</exception>
    /// <exception cref="ArgumentException">The node belongs to another document.</exception>
    /// <param name="animation">An animation element.</param>
    /// <param name="seconds">The result, in seconds.</param>
    /// <returns>True when there is one.</returns>
    public bool TryGetSvgSimpleDuration(MutableNode animation, out double seconds)
    {
        seconds = 0;
        return NodeOf(animation) is { IsNull: false } n && TryGetSvgSimpleDuration(n, out seconds);
    }

    /// <summary><see cref="GetSvgAnimationTarget(Node)"/> for a node of the mutable document.</summary>
    /// <exception cref="InvalidOperationException">The page follows no mutable document.</exception>
    /// <exception cref="ArgumentException">The node belongs to another document.</exception>
    /// <param name="animation">An animation element.</param>
    /// <returns>The animated element, a node of the current page.</returns>
    public Node GetSvgAnimationTarget(MutableNode animation) => NodeOf(animation) is { IsNull: false } n ? GetSvgAnimationTarget(n) : default;

    /// <summary><see cref="GetSvgAnimatedAttribute(Node, string)"/> for a node of the mutable document.</summary>
    /// <exception cref="InvalidOperationException">The page follows no mutable document.</exception>
    /// <exception cref="ArgumentException">The node belongs to another document.</exception>
    /// <param name="element">An SVG element.</param>
    /// <param name="attribute">The attribute name.</param>
    /// <returns>The animated text, or null.</returns>
    public string? GetSvgAnimatedAttribute(MutableNode element, string attribute) => NodeOf(element) is { IsNull: false } n ? GetSvgAnimatedAttribute(n, attribute) : null;

    /// <summary><see cref="GetSvgMotionTransform(Node)"/> for a node of the mutable document.</summary>
    /// <exception cref="InvalidOperationException">The page follows no mutable document.</exception>
    /// <exception cref="ArgumentException">The node belongs to another document.</exception>
    /// <param name="element">An SVG element.</param>
    /// <returns>The transform list, or null.</returns>
    public string? GetSvgMotionTransform(MutableNode element) => NodeOf(element) is { IsNull: false } n ? GetSvgMotionTransform(n) : null;
}

using System.Linq;
using System.Numerics;
using OneRender.Animation;
using OneRender.Layout;
using OneRender.Painting;
using OneRender.Style;
using OneRender.Tree;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;

namespace OneRender.Interaction;

// CSS View Transitions 1 section 7, as far as the engine carries it: the captures, the pseudo-element tree and the phases. The
// promises and the update callback are the host's.
public sealed partial class InteractivePage
{
    // The most elements one transition captures; more skip it.
    private const int MaxViewTransitionNames = 1024;

    private readonly Queue<ViewTransitionEvent> _transitionEvents = new();
    private readonly List<AnimationController> _endedMotions = [];
    // The document's transition, and those of single elements (CSS View Transitions 2 section 4), which run beside it.
    private ActiveTransition? _transition;
    private readonly List<ActiveTransition> _scoped = [];
    private ViewTransitionPaint? _scopedOnly;
    private Dictionary<MutableNode, int>? _transitionIdentities;

    private sealed class Captured
    {
        public required ViewTransitionGroup Group;
        public Node Element;
        public MutableNode Mutable;
        public bool Root;
        // The ::backdrop of Element, whose box the styled node then is.
        public bool Backdrop;
        public int Styled;
        public int Fragment;
        public string? Container;
    }

    private sealed class ActiveTransition(ViewTransition transition, MutableNode scope)
    {
        public readonly ViewTransition Transition = transition;

        // The page generation the pseudo-elements were last cascaded at.
        public int Cascaded;

        // The element whose transition it is; none for the document's.
        public readonly MutableNode Scope = scope;
        public int ScopeStyled;

        // The viewport the old state was taken in (CSS View Transitions 1 section 7.3: a change of it skips the transition).
        public (double Width, double Height) Viewport;
        public readonly ViewTransitionPaint Paint = new();
        public readonly List<ViewTransitionGroup> Groups = [];
        public readonly List<Captured> New = [];
        public ViewTransitionOverlay? Overlay;

        // The old state brought from another document, until the new state is taken.
        public ViewTransitionSnapshot? Inbound;

        // Why the named elements could not be collected.
        public ViewTransitionCaptureFailure Failure;

        // The scope while it is held at its captured size: its element's style before and with the containment.
        public (MutableNode Scope, StyleId Written, StyleId Held)? Held;
    }

    /// <summary>The page's active view transition, or null (<c>document.activeViewTransition</c>).</summary>
    public ViewTransition? ActiveViewTransition => _transition?.Transition;

    /// <summary>
    /// The element's active view transition, or null (<c>element.activeViewTransition</c>). The document element's is <see cref="ActiveViewTransition"/>.
    /// </summary>
    /// <param name="scope">An element of the page's mutable document.</param>
    public ViewTransition? GetActiveViewTransition(MutableNode scope) => Find(ScopeOf(scope))?.Transition;

    /// <summary>Whether any view transition is running, the document's or an element's; while one is, call <see cref="RunViewTransitionSteps"/> every frame.</summary>
    public bool HasViewTransitions => _transition is not null || _scoped.Count > 0;

    /// <summary>
    /// Starts a scoped view transition (<c>element.startViewTransition</c>, CSS View Transitions 2): only the element and what is in it take
    /// part, the pseudo-elements lie over the element, and transitions of other elements run beside it. One already running on the element is
    /// skipped. On the document element it is <see cref="StartViewTransition(IReadOnlyList{string})"/>.
    /// </summary>
    /// <param name="scope">An element of the page's mutable document.</param>
    /// <param name="types">The transition's types; null for none.</param>
    /// <exception cref="ArgumentException"><paramref name="scope"/> is not an element.</exception>
    public ViewTransition StartViewTransition(MutableNode scope, IReadOnlyList<string>? types = null)
    {
        if (scope.IsNull || scope.Kind != NodeKind.Element)
        {
            throw new ArgumentException("A view transition scope is an element.", nameof(scope));
        }

        MutableNode element = ScopeOf(scope);
        if (element.IsNull)
        {
            return StartViewTransition(types);
        }

        if (Find(element) is { } old)
        {
            SkipViewTransition(old.Transition, ViewTransitionError.Skipped);
        }

        var transition = new ViewTransition(this, types);
        _scoped.Add(new ActiveTransition(transition, element));
        // CSS View Transitions 2 section 4: inside an element (or a document) with a transition of its own there is none.
        if (HasTransitionAbove(element))
        {
            SkipViewTransition(transition, ViewTransitionError.InvalidState);
        }
        else
        {
            ApplyViewTransitionContext();
        }

        return transition;
    }

    private bool HasTransitionAbove(MutableNode scope)
    {
        Node element = _mutable is null ? default : _bridge.ToNode(scope);
        if (element.IsNull)
        {
            return false;
        }

        for (Node up = FlatParent(element); !up.IsNull && up.IsElement; up = FlatParent(up))
        {
            if (up.Parent.Kind == NodeKind.Document ? _transition is not null : Find(_bridge.ToMutable(up)) is not null)
            {
                return true;
            }
        }

        return false;
    }

    // The document element stands for the document, which is "no element" here.
    private MutableNode ScopeOf(MutableNode scope)
    {
        FlushPending();
        Node node = _mutable is null || scope.IsNull ? default : _bridge.ToNode(scope);
        return !node.IsNull && node.Parent.Kind == NodeKind.Document ? default : scope;
    }

    private ActiveTransition? Find(MutableNode scope)
    {
        if (scope.IsNull)
        {
            return _transition;
        }

        foreach (ActiveTransition active in _scoped)
        {
            if (active.Scope.Equals(scope))
            {
                return active;
            }
        }

        return null;
    }

    private ActiveTransition? Find(ViewTransition transition)
    {
        if (_transition?.Transition == transition)
        {
            return _transition;
        }

        foreach (ActiveTransition active in _scoped)
        {
            if (active.Transition == transition)
            {
                return active;
            }
        }

        return null;
    }

    // The element a scoped transition belongs to, as the styles have it now; null once it left the document.
    private Node ScopeElement(ActiveTransition active)
    {
        Node element = _bridge.ToNode(active.Scope);
        return element.IsNull || !ReferenceEquals(element.Document, CurrentStyleSource().Document) ? default : element;
    }

    // The fragment of a scoped transition's element, or -1 when it cannot be a scope: not rendered, a non-atomic inline or a part of a
    // table other than a cell (CSS View Transitions 2 section 4).
    private int ScopeFragment(ActiveTransition active)
    {
        Node element = ScopeElement(active);
        StyledNode node = element.IsNull ? default : _page.Styled.FindBySource(element.Index);
        if (node.IsNull)
        {
            return -1;
        }

        active.ScopeStyled = node.Index;
        string display = CurrentStyleSource().GetStyle(element).GetPropertyValue("display");
        if (display == "inline" || (display.StartsWith("table-", StringComparison.Ordinal) && display is not ("table-cell" or "table-caption")))
        {
            return -1;
        }

        foreach ((_, int fragment) in Painter.FragmentsOf(_page.Fragments, new Dictionary<int, bool> { [node.Index] = true }))
        {
            return fragment;
        }

        return -1;
    }

    /// <summary>
    /// Starts a same-document view transition (<c>document.startViewTransition</c>, CSS View Transitions 1 section 6.1). An active one is
    /// skipped. Nothing is captured until <see cref="RunViewTransitionSteps"/>.
    /// </summary>
    /// <param name="types">The transition's types (CSS View Transitions 2); null for none.</param>
    public ViewTransition StartViewTransition(IReadOnlyList<string>? types = null)
    {
        if (_transition is { } old)
        {
            SkipViewTransition(old.Transition, ViewTransitionError.Skipped);
        }

        var transition = new ViewTransition(this, types);
        _transition = new ActiveTransition(transition, default);
        ApplyViewTransitionContext();
        return transition;
    }

    /// <summary>The next thing a view transition asks or tells the host, in order.</summary>
    public bool TryDequeueViewTransitionEvent(out ViewTransitionEvent viewTransitionEvent) => _transitionEvents.TryDequeue(out viewTransitionEvent);

    /// <summary>
    /// The view transition's part of a rendering update ("perform pending transition operations", section 7.2): call it once per frame,
    /// after animation frame callbacks and before painting, while <see cref="ActiveViewTransition"/> is not null. A pending transition
    /// captures the old state; an animating one follows the page and ends when its animations are over.
    /// </summary>
    /// <returns>What changed: <see cref="InputOutcome.Relaid"/> when the page has to be painted again.</returns>
    public InputOutcome RunViewTransitionSteps(CancellationToken cancellationToken = default)
    {
        if (!HasViewTransitions)
        {
            return InputOutcome.None;
        }

        InputOutcome outcome = _transition is { } document ? RunSteps(document, cancellationToken) : InputOutcome.None;
        foreach (ActiveTransition active in _scoped.ToArray())
        {
            outcome |= RunSteps(active, cancellationToken);
        }

        return outcome;
    }

    private InputOutcome RunSteps(ActiveTransition active, CancellationToken cancellationToken)
    {
        switch (active.Transition.Phase)
        {
            case ViewTransitionPhase.PendingCapture:
                CaptureOldState(active, cancellationToken);
                break;
            case ViewTransitionPhase.Animating:
                HandleTransitionFrame(active, cancellationToken);
                break;
            default:
                return InputOutcome.None;
        }

        _generation++;
        _visualEvents++;
        return InputOutcome.Relaid | InputOutcome.Animated;
    }

    // What a paint of the page shows of the active transitions, their new states brought up to date; null when there is none to show.
    internal ViewTransitionPaint? TransitionToPaint()
    {
        _transition?.Paint.Scopes.Clear();
        _scopedOnly?.Scopes.Clear();
        ViewTransitionPaint? paint = _transition is { } document ? PaintOf(document) : null;
        ViewTransitionPaint? whole = paint;
        foreach (ActiveTransition active in _scoped.ToArray())
        {
            if (PaintOf(active) is { } scoped)
            {
                if (whole is null)
                {
                    whole = _scopedOnly ??= new ViewTransitionPaint();
                }

                whole.Scopes[active.ScopeStyled] = scoped;
            }
        }

        return whole;
    }

    private InputOutcome TickViewTransition(ActiveTransition active)
    {
        if (active.Overlay is not { } overlay || !overlay.Tick(_motionNow))
        {
            return InputOutcome.None;
        }

        active.Paint.Overlay = overlay.Fragments;
        _generation++;
        _visualEvents++;
        return InputOutcome.Animated | InputOutcome.Relaid;
    }

    private ViewTransitionPaint? PaintOf(ActiveTransition active)
    {
        if (active.Transition.Phase == ViewTransitionPhase.PendingCapture)
        {
            return null;
        }

        if (active.Transition.Phase == ViewTransitionPhase.Animating && !SyncNewState(active, default))
        {
            SkipViewTransition(active.Transition, ViewTransitionError.InvalidState);
            return null;
        }

        return active.Paint;
    }

    internal void SkipViewTransition(ViewTransition transition, ViewTransitionError error)
    {
        if (transition.Phase == ViewTransitionPhase.Done || Find(transition) is null)
        {
            return;
        }

        if (transition.Phase == ViewTransitionPhase.PendingCapture)
        {
            _transitionEvents.Enqueue(new(transition, ViewTransitionEventKind.CallUpdateCallback));
        }

        bool ready = transition.Phase == ViewTransitionPhase.Animating;
        transition.Phase = ViewTransitionPhase.Done;
        transition.Error = error;
        if (!ready)
        {
            _transitionEvents.Enqueue(new(transition, ViewTransitionEventKind.ReadyRejected, error));
        }

        _transitionEvents.Enqueue(new(transition, ViewTransitionEventKind.Finished));
        ClearViewTransition(transition);
    }

    internal void ViewTransitionTypesChanged(ViewTransition transition)
    {
        if (Find(transition) is not null)
        {
            ApplyViewTransitionContext();
        }
    }

    internal void ViewTransitionUpdateSettled(ViewTransition transition, bool fulfilled)
    {
        if (transition.Settled)
        {
            return;
        }

        transition.Settled = true;
        if (transition.Phase != ViewTransitionPhase.UpdateCallbackCalled || Find(transition) is not { } active)
        {
            return;
        }

        if (!fulfilled)
        {
            SkipViewTransition(transition, ViewTransitionError.UpdateFailed);
            return;
        }

        Activate(active);
        _generation++;
        _visualEvents++;
    }

    private void ClearViewTransition(ViewTransition transition)
    {
        if (Find(transition) is not { } active)
        {
            return;
        }

        ReleaseScopeSize(active);
        if (active.Overlay is { } overlay)
        {
            overlay.Motion.CancelEverything();
            // Script hears of the cancel from TryDequeueAnimationEvent; a host that never asks keeps only the latest few.
            if (_endedMotions.Count == 4)
            {
                _endedMotions.RemoveAt(0);
            }

            _endedMotions.Add(overlay.Motion);
        }

        _generation++;
        _visualEvents++;
        if (active == _transition)
        {
            _transition = null;
            ApplyViewTransitionContext();
        }
        else
        {
            _scoped.Remove(active);
            ApplyViewTransitionContext();
        }
    }

    // Section 7.3.1.
    private void CaptureOldState(ActiveTransition active, CancellationToken cancellationToken)
    {
        Flush(cancellationToken);
        int scope = active.Scope.IsNull ? -1 : ScopeFragment(active);
        if ((!active.Scope.IsNull && scope < 0) || CollectNamedElements(active, cancellationToken) is not { } named)
        {
            SkipViewTransition(active.Transition, ViewTransitionError.InvalidState);
            return;
        }

        active.Viewport = (_options.ViewportWidth, _options.ViewportHeight);
        PaintOptions options = CaptureOptions();
        // Until the new state is taken the page keeps showing what it showed.
        var frozen = new Picture();
        active.Paint.CapturePainter.Capture(_page.Fragments, scope, frozen, null, in options, cancellationToken);
        // A same-document capture stays with its page, so no bound of a snapshot applies to it.
        long bytes = long.MinValue;
        TakeOldState(active, named, in options, ref bytes, cancellationToken);

        active.Paint.Frozen = frozen;
        _visualEvents++;
        active.Transition.Phase = ViewTransitionPhase.UpdateCallbackCalled;
        HoldScopeSize(active, cancellationToken);
        _transitionEvents.Enqueue(new(active.Transition, ViewTransitionEventKind.CallUpdateCallback));
    }

    // CSS View Transitions 2 section 6.3: while the update callback works, a scope has size containment with its captured inner size as
    // its intrinsic size, so that emptying it moves nothing around it.
    private void HoldScopeSize(ActiveTransition active, CancellationToken cancellationToken)
    {
        int fragment = active.Scope.IsNull ? -1 : ScopeFragment(active);
        if (fragment < 0)
        {
            return;
        }

        Layout.Rect box = _page.Fragments.BorderBoxOf(fragment);
        Layout.Insets border = _page.Fragments.BorderOf(fragment), padding = _page.Fragments.PaddingOf(fragment);
        StyleId written = _page.Styled.StyleOf(active.ScopeStyled);
        ComputedValues values = _page.Styled.Styles[written];
        values.Contain |= ContainParts.Size;
        values.ContainIntrinsicWidth = Math.Max(0, box.Width - border.Horizontal - padding.Horizontal);
        values.ContainIntrinsicHeight = Math.Max(0, box.Height - border.Vertical - padding.Vertical);
        StyleId held = _page.Styled.Styles.Derive(written, in values);
        active.Held = (active.Scope, written, held);
        RestyleNode(active.ScopeStyled, held, cancellationToken);
    }

    private void ReleaseScopeSize(ActiveTransition active)
    {
        if (active.Held is not var (scope, written, held))
        {
            return;
        }

        active.Held = null;
        FlushPending();
        Node element = _bridge.ToNode(scope);
        StyledNode node = element.IsNull ? default : _page.Styled.FindBySource(element.Index);
        // A restyle since has written the element's own style over the held one.
        if (!node.IsNull && _page.Styled.StyleOf(node.Index).Equals(held))
        {
            RestyleNode(node.Index, written, default);
        }
    }

    private void RestyleNode(int node, StyleId style, CancellationToken cancellationToken)
    {
        _page.Styled.ReplaceStyleRecorded(node, style);
        if (_page.Updater is { } updater)
        {
            updater.UpdateBoxesAndLayout(cancellationToken);
        }
        else
        {
            _page.Boxes.Build(cancellationToken);
            (_options.Layout ?? new BlockLayoutEngine()).Layout(_page.Boxes, new LayoutInput(_options.ViewportWidth, _options.ViewportHeight, _options.Fonts) { Scrollbars = _options.EffectiveScrollbars }, _page.Fragments, cancellationToken);
        }

        _hits.Invalidate();
        _generation++;
    }

    // Section 7.3, "activate view transition".
    private void Activate(ActiveTransition active)
    {
        ReleaseScopeSize(active);
        Flush(default);
        BringInbound(active);
        if (active.Viewport != (_options.ViewportWidth, _options.ViewportHeight) || (!active.Scope.IsNull && ScopeFragment(active) < 0) || CollectNamedElements(active, default) is not { } named)
        {
            SkipViewTransition(active.Transition, ViewTransitionError.InvalidState);
            return;
        }

        foreach (Captured c in named)
        {
            ViewTransitionGroup? group = active.Groups.Find(g => g.Name == c.Group.Name);
            if (group is null)
            {
                // Names that only the new state has go last, so they paint above the others.
                active.Groups.Add(group = c.Group);
            }

            group.Classes = c.Group.Classes;
            group.ClipsX = c.Group.ClipsX;
            group.ClipsY = c.Group.ClipsY;
            group.New = new Picture();
            group.NewContainer = c.Container;
            c.Group = group;
            active.New.Add(c);
        }

        active.Paint.Frozen = null;
        if (!SyncNewState(active, default))
        {
            SkipViewTransition(active.Transition, ViewTransitionError.InvalidState);
            return;
        }

        _motionNow = Math.Max(_motionNow, _lastTime);
        (Node root, double width, double height) = OverlayBox(active);
        active.Overlay = new ViewTransitionOverlay(_options, CurrentStyleSource(), root, width, height, active.Groups, _motionNow);
        active.Overlay.CollectPictures(active.Paint.Pictures);
        active.Paint.Overlay = active.Overlay.Fragments;
        active.Transition.Phase = ViewTransitionPhase.Animating;
        _generation++;
        active.Cascaded = _generation;
        _visualEvents++;
        _transitionEvents.Enqueue(new(active.Transition, ViewTransitionEventKind.Ready));
    }

    // Section 7.8.
    private void HandleTransitionFrame(ActiveTransition active, CancellationToken cancellationToken)
    {
        Flush(cancellationToken);
        if (active.Viewport != (_options.ViewportWidth, _options.ViewportHeight))
        {
            SkipViewTransition(active.Transition, ViewTransitionError.InvalidState);
            return;
        }

        ViewTransitionOverlay overlay = active.Overlay!;
        if (!overlay.HasUnfinished && !active.Transition.KeepsAlive)
        {
            active.Transition.Phase = ViewTransitionPhase.Done;
            _transitionEvents.Enqueue(new(active.Transition, ViewTransitionEventKind.Finished));
            ClearViewTransition(active.Transition);
            return;
        }

        if (!SyncNewState(active, cancellationToken))
        {
            SkipViewTransition(active.Transition, ViewTransitionError.InvalidState);
            return;
        }

        (Node root, double width, double height) = OverlayBox(active);
        Recascade(active, overlay, root, width, height);
    }

    private void Recascade(ActiveTransition active, ViewTransitionOverlay overlay, Node root, double width, double height)
    {
        overlay.Restyle(CurrentStyleSource(), root, width, height, _motionNow);
        overlay.LayOutAgain();
        active.Paint.Overlay = overlay.Fragments;
        active.Cascaded = _generation;
    }

    // Script asking about the pseudo-elements sees the rules as they are now, not as the last rendering update found them.
    private void RefreshViewTransitionStyles()
    {
        Refresh(_transition);
        foreach (ActiveTransition active in _scoped)
        {
            Refresh(active);
        }

        void Refresh(ActiveTransition? active)
        {
            // A scope or document element that is gone ends the transition at the next rendering update; there is nothing to cascade.
            if (active?.Overlay is { } overlay && active.Cascaded != _generation && (active.Scope.IsNull || !ScopeElement(active).IsNull))
            {
                (Node root, double width, double height) = OverlayBox(active);
                if (!root.IsNull)
                {
                    Recascade(active, overlay, root, width, height);
                }
            }
        }
    }

    // The element the pseudo-elements belong to and the box they are laid out in: the viewport, or the scope's border box.
    private (Node Root, double Width, double Height) OverlayBox(ActiveTransition active)
    {
        if (active.Scope.IsNull)
        {
            return (ViewTransitionOverlay.DocumentElement(CurrentStyleSource().Document), _options.ViewportWidth, _options.ViewportHeight);
        }

        int fragment = ScopeFragment(active);
        Layout.Rect box = fragment < 0 ? default : Painter.ScopeBox(_page.Fragments, fragment);
        return (ScopeElement(active), box.Width, box.Height);
    }

    // Finds the new state's elements in the trees as they are now, takes their pictures and geometry again (section 7.9). False
    // when one of them is no longer rendered.
    private bool SyncNewState(ActiveTransition active, CancellationToken cancellationToken)
    {
        ViewTransitionPaint paint = active.Paint;
        paint.Hidden.Clear();
        paint.Live.Clear();
        paint.HideDocument = false;
        if (!active.Scope.IsNull && ScopeFragment(active) < 0)
        {
            return false;
        }

        StyleSource styles = CurrentStyleSource();
        var wanted = new Dictionary<int, Captured>(active.New.Count);
        foreach (Captured c in active.New)
        {
            Node element = _mutable is null ? c.Element : _bridge.ToNode(c.Mutable);
            StyledNode node = element.IsNull || !ReferenceEquals(element.Document, styles.Document) ? default : _page.Styled.FindBySource(element.Index);
            if (c.Backdrop && !node.IsNull)
            {
                node = _page.BackdropOf(node.Index) is >= 0 and int backdrop ? _page.Styled.Make(backdrop) : default;
            }

            if (node.IsNull)
            {
                return false;
            }

            c.Element = element;
            c.Styled = node.Index;
            wanted[node.Index] = c;
            // A scope that takes part in its own transition is, like the document element, seen only through the pseudo-elements.
            if (c.Root || (!active.Scope.IsNull && node.Index == active.ScopeStyled))
            {
                paint.HideDocument = true;
            }
            else
            {
                paint.Hidden.Add(node.Index);
            }
        }

        int found = 0;
        PaintOptions options = CaptureOptions();
        foreach ((Captured c, int fragment) in Painter.FragmentsOf(_page.Fragments, wanted))
        {
            found++;
            c.Fragment = fragment;
            Picture picture = c.Group.New!;
            picture.List.Clear();
            Take(active, c, picture, paint.Hidden, in options, cancellationToken);
            c.Group.NewGeometry = GeometryOf(active, c, picture);
            if (c.Group.NewGeometry.IsDegenerate || Collapsed(c))
            {
                picture.List.Clear();
            }
            else
            {
                paint.Live.Add(new LiveCapture(c.Styled, c.Root, picture));
            }
        }

        return found == wanted.Count && FragmentedAmong(wanted) is null;
    }

    // The elements whose box is cut into several fragments, which take no part (CSS View Transitions 1 section 7.3); an inline box split
    // over lines is not one of them. Null when there are none.
    private HashSet<int>? FragmentedAmong<T>(Dictionary<int, T> wanted)
    {
        FragmentTree fragments = _page.Fragments;
        var seen = new HashSet<int>();
        HashSet<int>? fragmented = null;
        for (int i = 0; i < fragments.Count; i++)
        {
            if ((FragmentKind)fragments.KindOf(i) == FragmentKind.Box && fragments.BoxOf(i) is int box && box >= 0
                && fragments.Boxes.NodeIndexOf(box) is int node && wanted.ContainsKey(node) && !seen.Add(box)
                && fragments.Boxes.Make(box).Values.Display != DisplayType.Inline)
            {
                (fragmented ??= []).Add(node);
            }
        }

        return fragmented;
    }

    // An element its transforms collapse shows nothing, so its picture is empty; that goes for a scope's own transforms too, which
    // its geometry leaves to the pseudo-elements.
    private bool Collapsed(Captured c) => !c.Root && LinearTransforms(c.Fragment, -1, out _).GetDeterminant() == 0;

    private void Take(ActiveTransition active, Captured c, Picture picture, HashSet<int> others, in PaintOptions options, CancellationToken cancellationToken) =>
        active.Paint.CapturePainter.Capture(_page.Fragments, c.Root ? -1 : c.Fragment, picture, others, in options, cancellationToken);

    private PaintOptions CaptureOptions() => new(_options.ViewportWidth, _options.ViewportHeight)
    {
        Scroll = _page.Scroll,
        Images = _options.Images,
        Fonts = _options.Fonts,
        DevicePixelRatio = _options.DevicePixelRatio,
        Frames = _page.NestedFrames,
        Form = _page.Form,
        FormTheme = _options.FormTheme,
        InFrame = ShownInFrame,
    };

    // Set once the page was painted as a frame of another.
    internal bool ShownInFrame { get; set; }

    // Section 7.9: the transform maps the border box, placed at the viewport's origin and turned about its middle, to where it is.
    private ViewTransitionGeometry GeometryOf(ActiveTransition active, Captured c, Picture picture)
    {
        ComputedStyle style = StyleOf(c, CurrentStyleSource());
        var properties = new System.Text.StringBuilder();
        foreach (string name in (ReadOnlySpan<string>)["writing-mode", "direction", "text-orientation", "mix-blend-mode", "backdrop-filter", "color-scheme"])
        {
            string value = style.GetPropertyValue(name);
            if (value is not ("" or "horizontal-tb" or "ltr" or "mixed" or "normal" or "none"))
            {
                properties.Append(name).Append(": ").Append(value).Append("; ");
            }
        }

        float width = picture.Box.Width, height = picture.Box.Height;
        if (c.Root)
        {
            return new(width, height, Matrix3x2.Identity, properties.ToString(), NoBorder, default);
        }

        FragmentTree fragments = _page.Fragments;
        // In a scoped transition the groups are placed from the box the pseudo-elements are laid out in, inside the scope's transforms.
        int scope = active.Scope.IsNull ? -1 : ScopeFragment(active);
        Matrix3x2 linear = LinearTransforms(c.Fragment, scope, out bool transformed);
        picture.Snaps = !transformed;

        Layout.Rect shown = _queries.GetBoundingClientRect(_page.Styled.Make(c.Styled));
        var centre = new Vector2((float)(shown.X + (shown.Width / 2)), (float)(shown.Y + (shown.Height / 2)));
        if (scope >= 0)
        {
            // The scope's own transforms and those above it are applied to the pseudo-elements as a whole, so they are taken out: an
            // affine map takes the middle of a box to the middle of its bounds.
            Layout.Rect outer = _queries.GetBoundingClientRect(_page.Styled.Make(active.ScopeStyled));
            Vector2 offset = centre - new Vector2((float)(outer.X + (outer.Width / 2)), (float)(outer.Y + (outer.Height / 2)));
            if (Matrix3x2.Invert(LinearTransforms(scope, -1, out _), out Matrix3x2 back))
            {
                offset = Vector2.Transform(offset, back);
            }

            Layout.Rect border = fragments.BorderBoxOf(scope), inner = Painter.ScopeBox(fragments, scope);
            centre = offset + new Vector2((float)((border.Width / 2) - inner.X), (float)((border.Height / 2) - inner.Y));
        }

        linear.Translation = centre - new Vector2(width / 2, height / 2);
        (string edges, Vector2 edgeStart) = BorderOf(c);
        Matrix4x4? spatial = scope < 0 && !c.Root ? SpatialTransform(active, c, width, height, shown) : null;
        return new(width, height, linear, properties.ToString(), edges, edgeStart) { Spatial = spatial };
    }

    // The group's transform, about the middle of the box, for an element that 3D transforms or perspective put where it is.
    private Matrix4x4? SpatialTransform(ActiveTransition active, Captured c, float width, float height, Layout.Rect shown)
    {
        if (!active.Paint.CapturePainter.SpatialMapOf(_page.Fragments, c.Fragment, out Matrix4x4 map))
        {
            return null;
        }

        // The page's and its scroll containers' scrolling is what lies between the map's bounds and the box shown.
        float left = float.MaxValue, top = float.MaxValue, right = float.MinValue, bottom = float.MinValue;
        foreach (Vector2 corner in (ReadOnlySpan<Vector2>)[default, new(width, 0), new(0, height), new(width, height)])
        {
            var p = Vector4.Transform(new Vector4(corner, 0, 1), map);
            if (p.W <= 0)
            {
                return null;
            }

            (left, right) = (Math.Min(left, p.X / p.W), Math.Max(right, p.X / p.W));
            (top, bottom) = (Math.Min(top, p.Y / p.W), Math.Max(bottom, p.Y / p.W));
        }

        var scrolled = new Vector2((float)(shown.X + (shown.Width / 2)) - ((left + right) / 2), (float)(shown.Y + (shown.Height / 2)) - ((top + bottom) / 2));
        var middle = new Vector3(width / 2, height / 2, 0);
        return Matrix4x4.CreateTranslation(middle) * map * Matrix4x4.CreateTranslation(new Vector3(scrolled, 0)) * Matrix4x4.CreateTranslation(-middle);
    }

    // The rotation, scale and skew a fragment and its ancestors up to <paramref name="stop"/> give it, and whether any of them is
    // transformed at all.
    private Matrix3x2 LinearTransforms(int fragment, int stop, out bool transformed)
    {
        FragmentTree fragments = _page.Fragments;
        Matrix3x2 linear = Matrix3x2.Identity;
        transformed = false;
        for (int f = fragment; f >= 0 && f != stop; f = fragments.ParentOf(f))
        {
            if ((FragmentKind)fragments.KindOf(f) != FragmentKind.Box || fragments.BoxOf(f) < 0)
            {
                continue;
            }

            Box box = _page.Boxes.Make(fragments.BoxOf(f));
            Layout.Rect border = fragments.BorderBoxOf(f);
            var rect = new RectF(0, 0, (float)border.Width, (float)border.Height);
            if (TransformGeometry.Compute(in box.Values, in rect, in rect, out Matrix4x4 m))
            {
                transformed = true;
                linear *= new Matrix3x2(m.M11, m.M12, m.M21, m.M22, 0, 0);
            }
        }

        return linear;
    }

    private const string NoBorder = "border-width: 0; ";

    private (string Declarations, Vector2 Start) BorderOf(Captured c)
    {
        StyledNode node = _page.Styled.Make(c.Styled);
        Layout.Fragment fragment = _page.Fragments.Make(c.Fragment);
        var text = new System.Text.StringBuilder();
        foreach (string name in (ReadOnlySpan<string>)["border-top-width", "border-right-width", "border-bottom-width", "border-left-width",
            "border-top-left-radius", "border-top-right-radius", "border-bottom-right-radius", "border-bottom-left-radius",
            "corner-top-left-shape", "corner-top-right-shape", "corner-bottom-right-shape", "corner-bottom-left-shape"])
        {
            if (ComputedStyleSerializer.Get(node, name, fragment) is { Length: > 0 } value)
            {
                text.Append(name).Append(": ").Append(value).Append("; ");
            }
        }

        Box box = _page.Boxes.Make(_page.Fragments.BoxOf(c.Fragment));
        return (text.ToString(), new Vector2((float)box.Values.BorderLeftWidth, (float)box.Values.BorderTopWidth));
    }

    private static bool InSkippedContent(StyledNode node)
    {
        for (StyledNode above = node.Parent; !above.IsNull; above = above.Parent)
        {
            if (above.Values.SkipsContents || above.Values.AutoSkipped)
            {
                return true;
            }
        }

        return false;
    }

    // The elements with a view transition name, in the order they paint; null when two share a name.
    private List<Captured>? CollectNamedElements(ActiveTransition active, CancellationToken cancellationToken)
    {
        StyleSource styles = CurrentStyleSource();
        Document document = styles.Document;
        Node documentElement = ViewTransitionOverlay.DocumentElement(document);
        Node root = active.Scope.IsNull ? documentElement : ScopeElement(active);
        var scopes = new HashSet<int>();
        foreach (ActiveTransition other in _scoped)
        {
            if (other != active && ScopeElement(other) is { IsNull: false } held)
            {
                scopes.Add(held.Index);
            }
        }
        var named = new Dictionary<int, Captured>();
        var stack = new Stack<Node>();
        if (!root.IsNull)
        {
            stack.Push(root);
        }

        while (stack.TryPop(out Node element))
        {
            cancellationToken.ThrowIfCancellationRequested();
            ComputedStyle style = styles.GetStyle(element);
            // CSS View Transitions 2 section 3.2: an element with view-transition-scope, or a transition of its own, keeps its names to itself.
            if (element.Index != root.Index && (scopes.Contains(element.Index) || style.GetPropertyValue("view-transition-scope") == "all"))
            {
                continue;
            }

            for (Node child = element.LastChild; !child.IsNull; child = child.PreviousSibling)
            {
                if (child.IsElement)
                {
                    stack.Push(child);
                }
            }

            // A shadow tree's elements can be named too (::part, :host).
            if (element.ShadowRoot is { IsNull: false } shadow)
            {
                for (Node child = shadow.LastChild; !child.IsNull; child = child.PreviousSibling)
                {
                    if (child.IsElement)
                    {
                        stack.Push(child);
                    }
                }
            }

            // CSS View Transitions 1 section 7.3: pseudo-elements are captured as elements are; a ::backdrop has a box of its own.
            if (_page.Styled.FindBySource(element.Index) is { IsNull: false } owner && _page.BackdropOf(owner.Index) is >= 0 and int backdrop
                && styles.GetPseudoStyle(element, PseudoElementKind.Backdrop) is { } behind
                && behind.GetPropertyValue("view-transition-name") is not ("none" or "" or "auto" or "match-element") and { } backdropName
                && DeclaredInTree(behind, "view-transition-name", element, root))
            {
                var backdropGroup = new ViewTransitionGroup(CssNames.Unescape(backdropName)) { Classes = ClassesOf(behind, element, root) };
                MutableNode source = _mutable is null ? default : _bridge.ToMutable(element);
                named[backdrop] = new Captured { Group = backdropGroup, Element = element, Mutable = source, Backdrop = true, Styled = backdrop };
            }

            // A scope takes part in its own transition as "root" unless a declaration says otherwise, as the document element does.
            bool scopeRoot = !active.Scope.IsNull && element.Index == root.Index;
            string value = style.GetPropertyValue("view-transition-name");
            if (scopeRoot && !style.IsDeclared("view-transition-name"))
            {
                value = "root";
            }
            else if (!DeclaredInTree(style, "view-transition-name", element, root))
            {
                continue;
            }

            if (value is "none" or "")
            {
                continue;
            }

            // CSS View Transitions 1 section 7.3.1: an element in content that is skipped (CSS Containment 2 section 4) is not captured.
            StyledNode node = _page.Styled.FindBySource(element.Index);
            if (node.IsNull || InSkippedContent(node))
            {
                continue;
            }

            MutableNode mutable = _mutable is null ? default : _bridge.ToMutable(element);
            string name = value switch
            {
                "auto" when element.GetAttribute("id") is { Length: > 0 } id => "-ua-auto-id-" + id,
                "auto" or "match-element" => "-ua-auto-" + IdentityOf(mutable, element),
                _ => CssNames.Unescape(value),
            };
            var group = new ViewTransitionGroup(name) { Classes = ClassesOf(style, element, root) };

            if (scopeRoot)
            {
                group.ClipsX = style.GetPropertyValue("overflow-x") is not ("visible" or "");
                group.ClipsY = style.GetPropertyValue("overflow-y") is not ("visible" or "");
            }

            named[node.Index] = new Captured { Group = group, Element = element, Mutable = mutable, Root = element.Index == documentElement.Index, Styled = node.Index };
        }

        if (FragmentedAmong(named) is { } fragmented)
        {
            foreach (int node in fragmented)
            {
                named.Remove(node);
            }
        }

        var rendered = new List<(Captured Element, int Fragment)>();
        foreach ((Captured c, int fragment) in Painter.FragmentsOf(_page.Fragments, named))
        {
            c.Fragment = fragment;
            rendered.Add((c, fragment));
        }

        if (rendered.Count > MaxViewTransitionNames)
        {
            active.Failure = ViewTransitionCaptureFailure.TooManyNames;
            return null;
        }

        var names = new HashSet<string>(StringComparer.Ordinal);
        var order = new PaintOrder();
        new Painter { Observer = order, UnvisitedOnly = true }.Paint(_page.Fragments, new DisplayList(), CaptureOptions() with { Scroll = null }, cancellationToken);
        var result = new List<Captured>(rendered.Count);
        // The element the transition belongs to lies under everything in it, whether or not it is a stacking context of the page's.
        int Below((Captured Element, int Fragment) e) => !active.Scope.IsNull && e.Element.Element.Index == root.Index ? -1 : order.Of(e.Fragment);
        rendered.Sort((a, b) => Below(a).CompareTo(Below(b)));
        foreach ((Captured c, int fragment) in rendered)
        {
            if (!names.Add(c.Group.Name))
            {
                active.Failure = ViewTransitionCaptureFailure.DuplicateName;
                return null;
            }

            result.Add(c);
        }

        SetContainers(result, styles, active.Scope.IsNull ? default : root);
        return result;
    }

    private static string[] ClassesOf(ComputedStyle style, Node element, Node root)
    {
        string classes = DeclaredInTree(style, "view-transition-class", element, root) ? style.GetPropertyValue("view-transition-class") : "none";
        return classes is "none" or "" ? [] : Array.ConvertAll(classes.Split(' ', StringSplitOptions.RemoveEmptyEntries), CssNames.Unescape);
    }

    private static ComputedStyle StyleOf(Captured c, StyleSource styles) =>
        c.Backdrop ? styles.GetPseudoStyle(c.Element, PseudoElementKind.Backdrop)! : styles.GetStyle(c.Element);

    // A view transition name or class is a tree-scoped name (CSS View Transitions 1 section 2.1): a transition reads those declared in
    // the node tree of its root element, so a shadow tree's own sheets do not name anything for a transition outside it. A value with
    // no style sheet element of its own (the user agent sheet, a constructed sheet) counts.
    private static bool DeclaredInTree(ComputedStyle style, string property, Node element, Node root)
    {
        if (style.GetSource(property) is not { } source || root.IsNull)
        {
            return true;
        }

        // A style attribute belongs to the tree of its element.
        Node owner = source.Kind == DeclarationKind.InlineStyle ? element : source.Owner;
        if (owner.IsNull)
        {
            return true;
        }

        Node declared = owner.GetRootNode(), wanted = root.GetRootNode();
        return declared.IsShadowRoot ? wanted.IsShadowRoot && declared.Host.Index == wanted.Host.Index : !wanted.IsShadowRoot;
    }

    // CSS View Transitions 2 section 12.5.4: which group each element's group is nested in, by view-transition-group.
    private static void SetContainers(List<Captured> captured, StyleSource styles, Node scope)
    {
        var participants = new Dictionary<int, (Captured Element, string Group)>(captured.Count);
        foreach (Captured c in captured)
        {
            // A ::backdrop holds no groups, and stays at the top level.
            if (c.Backdrop)
            {
                continue;
            }

            ComputedStyle style = styles.GetStyle(c.Element);
            string value = style.GetPropertyValue("view-transition-group");
            // The user agent style sheet: a scope holds the groups of what is in it.
            participants[c.Element.Index] = (c, !scope.IsNull && c.Element.Index == scope.Index && !style.IsDeclared("view-transition-group") ? "contain" : value);
        }

        foreach (Captured c in captured)
        {
            if (c.Backdrop)
            {
                continue;
            }

            string group = participants[c.Element.Index].Group;
            string? containing = null, nearest = null, named = null;
            string wanted = group is "" or "none" or "normal" or "contain" or "nearest" ? string.Empty : CssNames.Unescape(group);
            for (Node up = FlatParent(c.Element); !up.IsNull; up = FlatParent(up))
            {
                if (!up.IsElement || !participants.TryGetValue(up.Index, out (Captured Element, string Group) ancestor))
                {
                    continue;
                }

                string name = ancestor.Element.Group.Name;
                nearest ??= name;
                if (ancestor.Group is not ("" or "normal"))
                {
                    containing ??= name;
                }

                if (wanted.Length > 0 && name == wanted)
                {
                    named = name;
                }
            }

            c.Container = group switch
            {
                "none" => null,
                "" or "normal" or "contain" => containing,
                "nearest" => nearest,
                _ => named ?? containing,
            };
        }
    }

    private static Node FlatParent(Node node)
    {
        if (node.IsElement && node.AssignedSlot is { IsNull: false } slot)
        {
            return slot;
        }

        Node parent = node.Parent;
        return !parent.IsNull && parent.IsShadowRoot ? parent.Host : parent;
    }

    private string IdentityOf(MutableNode mutable, Node element)
    {
        if (_mutable is null)
        {
            return element.Index.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        _transitionIdentities ??= [];
        if (!_transitionIdentities.TryGetValue(mutable, out int identity))
        {
            _transitionIdentities[mutable] = identity = _transitionIdentities.Count + 1;
        }

        return identity.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    // Where in the paint order each stacking context starts.
    private sealed class PaintOrder : IPaintObserver
    {
        private readonly Dictionary<int, int> _at = [];

        public int Of(int fragment) => _at.GetValueOrDefault(fragment, int.MaxValue);

        public void EnterUnit(Fragment fragment, bool isLayer, bool isStackingContext, int firstItem) => _at.TryAdd(fragment.Index, _at.Count);

        public void ExitUnit(Fragment fragment, int endItem)
        {
        }

        public void Content(Fragment fragment, int firstItem)
        {
        }
    }

    private StyleSource CurrentStyleSource() => _live is not null ? new StyleSource(_live) : new StyleSource(_view);

    // CSS View Transitions 2 section 9: the pseudo-classes of the document element follow the active transition. Only a page whose
    // sheets name them is styled again.
    private void ApplyViewTransitionContext()
    {
        // Section 9.3: "none" and names starting with "-ua-" are reserved and match nothing.
        static IReadOnlyCollection<string> TypesOf(ActiveTransition active) =>
            [.. ((IEnumerable<string>)active.Transition.Types).Where(t => !t.Equals("none", StringComparison.OrdinalIgnoreCase) && !t.StartsWith("-ua-", StringComparison.OrdinalIgnoreCase))];

        IReadOnlyCollection<string>? types = _transition is { } document ? TypesOf(document) : null;
        Dictionary<int, IReadOnlyCollection<string>>? scopes = null;
        foreach (ActiveTransition active in _scoped)
        {
            if (ScopeElement(active) is { IsNull: false } element)
            {
                (scopes ??= [])[element.Index] = TypesOf(active);
            }
        }

        if (types is null && scopes is null && StyleContext.ActiveViewTransitionTypes is null && StyleContext.ScopedViewTransitionTypes is null)
        {
            return;
        }

        DocumentStyles current = CurrentView();
        bool named = false;
        foreach (StyleSheetInfo info in current.Sheets)
        {
            named |= info.Origin == StyleOrigin.Author && info.Sheet.Mentions(":active-view-transition");
        }

        if (!named)
        {
            return;
        }

        DocumentStyles view = current.WithContext(current.Context with { ActiveViewTransitionTypes = types, ScopedViewTransitionTypes = scopes });
        _view = view;
        _live = null;
        ShowStyles(view, false, false, -1, null, default);
    }
}

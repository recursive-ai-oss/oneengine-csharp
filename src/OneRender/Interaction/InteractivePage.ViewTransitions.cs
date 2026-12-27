using System.Linq;
using System.Numerics;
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
    private ActiveTransition? _transition;
    private Dictionary<MutableNode, int>? _transitionIdentities;

    private sealed class Captured
    {
        public required ViewTransitionGroup Group;
        public Node Element;
        public MutableNode Mutable;
        public bool Root;
        public int Styled;
        public int Fragment;
        public string? Container;
    }

    private sealed class ActiveTransition(ViewTransition transition)
    {
        public readonly ViewTransition Transition = transition;
        public readonly ViewTransitionPaint Paint = new();
        public readonly List<ViewTransitionGroup> Groups = [];
        public readonly List<Captured> New = [];
        public ViewTransitionOverlay? Overlay;
    }

    /// <summary>The page's active view transition, or null (<c>document.activeViewTransition</c>).</summary>
    public ViewTransition? ActiveViewTransition => _transition?.Transition;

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
        _transition = new ActiveTransition(transition);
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
        if (_transition is not { } active)
        {
            return InputOutcome.None;
        }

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

    // What a paint of the page shows of the active transition, its new state brought up to date; null when there is none to show.
    internal ViewTransitionPaint? TransitionToPaint()
    {
        if (_transition is not { } active || active.Transition.Phase == ViewTransitionPhase.PendingCapture)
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
        if (transition.Phase == ViewTransitionPhase.Done)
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
        if (_transition?.Transition == transition)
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
        if (transition.Phase != ViewTransitionPhase.UpdateCallbackCalled || _transition is not { } active || active.Transition != transition)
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
        if (_transition?.Transition != transition)
        {
            return;
        }

        _transition = null;
        _generation++;
        _visualEvents++;
        ApplyViewTransitionContext();
    }

    // Section 7.3.1.
    private void CaptureOldState(ActiveTransition active, CancellationToken cancellationToken)
    {
        Flush(cancellationToken);
        if (CollectNamedElements(cancellationToken) is not { } named)
        {
            SkipViewTransition(active.Transition, ViewTransitionError.InvalidState);
            return;
        }

        PaintOptions options = CaptureOptions();
        var others = new HashSet<int>();
        foreach (Captured c in named)
        {
            if (!c.Root)
            {
                others.Add(c.Styled);
            }
        }

        // Until the new state is taken the page keeps showing what it showed.
        var frozen = new Picture();
        active.Paint.CapturePainter.Capture(_page.Fragments, -1, frozen, null, in options, cancellationToken);
        foreach (Captured c in named)
        {
            ViewTransitionGroup g = c.Group;
            g.Old = new Picture();
            Take(active, c, g.Old, others, in options, cancellationToken);
            g.OldGeometry = GeometryOf(c, g.Old);
            g.OldContainer = c.Container;
            active.Groups.Add(g);
        }

        active.Paint.Frozen = frozen;
        active.Transition.Phase = ViewTransitionPhase.UpdateCallbackCalled;
        _transitionEvents.Enqueue(new(active.Transition, ViewTransitionEventKind.CallUpdateCallback));
    }

    // Section 7.3, "activate view transition".
    private void Activate(ActiveTransition active)
    {
        Flush(default);
        if (CollectNamedElements(default) is not { } named)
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
        active.Overlay = new ViewTransitionOverlay(_options, CurrentStyleSource(), active.Groups, _motionNow);
        active.Overlay.CollectPictures(active.Paint.Pictures);
        active.Paint.Overlay = active.Overlay.Fragments;
        active.Transition.Phase = ViewTransitionPhase.Animating;
        _transitionEvents.Enqueue(new(active.Transition, ViewTransitionEventKind.Ready));
    }

    // Section 7.8.
    private void HandleTransitionFrame(ActiveTransition active, CancellationToken cancellationToken)
    {
        Flush(cancellationToken);
        ViewTransitionOverlay overlay = active.Overlay!;
        if (!overlay.HasUnfinished)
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

        overlay.Restyle(CurrentStyleSource(), _motionNow);
        overlay.LayOutAgain();
        active.Paint.Overlay = overlay.Fragments;
    }

    // Finds the new state's elements in the trees as they are now, takes their pictures and geometry again (section 7.9). False
    // when one of them is no longer rendered.
    private bool SyncNewState(ActiveTransition active, CancellationToken cancellationToken)
    {
        ViewTransitionPaint paint = active.Paint;
        paint.Hidden.Clear();
        paint.Live.Clear();
        paint.HideDocument = false;
        StyleSource styles = CurrentStyleSource();
        var wanted = new Dictionary<int, Captured>(active.New.Count);
        foreach (Captured c in active.New)
        {
            Node element = _mutable is null ? c.Element : _bridge.ToNode(c.Mutable);
            StyledNode node = element.IsNull || !ReferenceEquals(element.Document, styles.Document) ? default : _page.Styled.FindBySource(element.Index);
            if (node.IsNull)
            {
                return false;
            }

            c.Element = element;
            c.Styled = node.Index;
            wanted[node.Index] = c;
            if (c.Root)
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
            c.Group.NewGeometry = GeometryOf(c, picture);
            paint.Live.Add(new LiveCapture(c.Styled, c.Root, picture));
        }

        return found == wanted.Count;
    }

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
    };

    // Section 7.9: the transform maps the border box, placed at the viewport's origin and turned about its middle, to where it is.
    private ViewTransitionGeometry GeometryOf(Captured c, Picture picture)
    {
        ComputedStyle style = CurrentStyleSource().GetStyle(c.Element);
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

        Matrix3x2 linear = Matrix3x2.Identity;
        FragmentTree fragments = _page.Fragments;
        for (int f = c.Fragment; f >= 0; f = fragments.ParentOf(f))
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
                linear *= new Matrix3x2(m.M11, m.M12, m.M21, m.M22, 0, 0);
            }
        }

        Layout.Rect shown = _queries.GetBoundingClientRect(_page.Styled.Make(c.Styled));
        linear.Translation = new Vector2((float)(shown.X + (shown.Width / 2)) - (width / 2), (float)(shown.Y + (shown.Height / 2)) - (height / 2));
        (string edges, Vector2 edgeStart) = BorderOf(c);
        return new(width, height, linear, properties.ToString(), edges, edgeStart);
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

    // The elements with a view transition name, in the order they paint; null when two share a name.
    private List<Captured>? CollectNamedElements(CancellationToken cancellationToken)
    {
        StyleSource styles = CurrentStyleSource();
        Document document = styles.Document;
        Node root = ViewTransitionOverlay.DocumentElement(document);
        var named = new Dictionary<int, Captured>();
        var stack = new Stack<Node>();
        if (!root.IsNull)
        {
            stack.Push(root);
        }

        while (stack.TryPop(out Node element))
        {
            cancellationToken.ThrowIfCancellationRequested();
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

            ComputedStyle style = styles.GetStyle(element);
            string value = style.GetPropertyValue("view-transition-name");
            if (value is "none" or "")
            {
                continue;
            }

            StyledNode node = _page.Styled.FindBySource(element.Index);
            if (node.IsNull)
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
            string classes = style.GetPropertyValue("view-transition-class");
            var group = new ViewTransitionGroup(name);
            if (classes is not ("none" or ""))
            {
                group.Classes = Array.ConvertAll(classes.Split(' ', StringSplitOptions.RemoveEmptyEntries), CssNames.Unescape);
            }

            named[node.Index] = new Captured { Group = group, Element = element, Mutable = mutable, Root = element.Index == root.Index, Styled = node.Index };
        }

        var rendered = new List<(Captured Element, int Fragment)>();
        foreach ((Captured c, int fragment) in Painter.FragmentsOf(_page.Fragments, named))
        {
            c.Fragment = fragment;
            rendered.Add((c, fragment));
        }

        if (rendered.Count > MaxViewTransitionNames)
        {
            return null;
        }

        var names = new HashSet<string>(StringComparer.Ordinal);
        var order = new PaintOrder();
        new Painter { Observer = order }.Paint(_page.Fragments, new DisplayList(), CaptureOptions() with { Scroll = null }, cancellationToken);
        var result = new List<Captured>(rendered.Count);
        rendered.Sort((a, b) => order.Of(a.Fragment).CompareTo(order.Of(b.Fragment)));
        foreach ((Captured c, int fragment) in rendered)
        {
            if (!names.Add(c.Group.Name))
            {
                return null;
            }

            result.Add(c);
        }

        SetContainers(result, styles);
        return result;
    }

    // CSS View Transitions 2 section 12.5.4: which group each element's group is nested in, by view-transition-group.
    private static void SetContainers(List<Captured> captured, StyleSource styles)
    {
        var participants = new Dictionary<int, (Captured Element, string Group)>(captured.Count);
        foreach (Captured c in captured)
        {
            participants[c.Element.Index] = (c, styles.GetStyle(c.Element).GetPropertyValue("view-transition-group"));
        }

        foreach (Captured c in captured)
        {
            string group = participants[c.Element.Index].Group;
            string? containing = null, nearest = null, named = null;
            string wanted = group is "" or "normal" or "contain" or "nearest" ? string.Empty : CssNames.Unescape(group);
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
        IReadOnlyCollection<string>? types = _transition is { } active
            ? [.. ((IEnumerable<string>)active.Transition.Types).Where(t => !t.Equals("none", StringComparison.OrdinalIgnoreCase) && !t.StartsWith("-ua-", StringComparison.OrdinalIgnoreCase))]
            : null;
        if (types is null && StyleContext.ActiveViewTransitionTypes is null)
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

        DocumentStyles view = current.WithContext(current.Context with { ActiveViewTransitionTypes = types });
        _view = view;
        _live = null;
        ShowStyles(view, false, false, -1, null, default);
    }
}

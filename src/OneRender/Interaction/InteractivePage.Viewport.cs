using System.Collections.Generic;
using RecursiveAI.OneEngine;
using OneRender.Layout;
using OneRender.Tree;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;

namespace OneRender.Interaction;

public sealed partial class InteractivePage
{
    /// <summary>The largest viewport width or height <see cref="Resize"/> accepts, in CSS px.</summary>
    public const double MaxViewportSize = 1_000_000;

    /// <summary>The largest device pixel ratio <see cref="SetDevicePixelRatio"/> accepts.</summary>
    public const double MaxDevicePixelRatio = 100;

    private int[] _movedScroll = new int[8];

    /// <summary>The layout viewport width in CSS px: the initial containing block's width and what <c>width</c> media queries and <c>vw</c> units see.</summary>
    public double ViewportWidth => _options.ViewportWidth;

    /// <summary>The layout viewport height in CSS px (<c>height</c> media queries, <c>vh</c> units).</summary>
    public double ViewportHeight => _options.ViewportHeight;

    /// <summary>Device pixels per CSS px: what <c>resolution</c> media queries see and what box edges are snapped to when painting.</summary>
    public double DevicePixelRatio => _options.DevicePixelRatio;

    /// <summary>Changes the viewport size, keeping the device pixel ratio. See <see cref="SetViewport"/>.</summary>
    /// <param name="width">The new viewport width in CSS px, from 1 to <see cref="MaxViewportSize"/>.</param>
    /// <param name="height">The new viewport height in CSS px, from 1 to <see cref="MaxViewportSize"/>.</param>
    /// <param name="cancellationToken">Cancels the relayout.</param>
    /// <returns><see cref="InputOutcome.None"/> when nothing changed; otherwise what <see cref="SetViewport"/> reports.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A dimension is NaN, below 1 or above <see cref="MaxViewportSize"/>.</exception>
    /// <exception cref="OperationCanceledException">Cancelled while laying out; calling again with the same size finishes the work.</exception>
    public InputOutcome Resize(double width, double height, CancellationToken cancellationToken = default) =>
        SetViewport(width, height, _options.DevicePixelRatio, cancellationToken);

    /// <summary>Changes the device pixel ratio, keeping the viewport size. See <see cref="SetViewport"/>.</summary>
    /// <param name="devicePixelRatio">Device pixels per CSS px, above 0 and up to <see cref="MaxDevicePixelRatio"/>.</param>
    /// <param name="cancellationToken">Cancels the relayout.</param>
    /// <returns><see cref="InputOutcome.None"/> when nothing changed; otherwise what <see cref="SetViewport"/> reports.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The ratio is NaN, not above 0 or above <see cref="MaxDevicePixelRatio"/>.</exception>
    /// <exception cref="OperationCanceledException">Cancelled while laying out; calling again with the same ratio finishes the work.</exception>
    public InputOutcome SetDevicePixelRatio(double devicePixelRatio, CancellationToken cancellationToken = default) =>
        SetViewport(_options.ViewportWidth, _options.ViewportHeight, devicePixelRatio, cancellationToken);

    /// <summary>
    /// Lays the page out again for a new viewport size and device pixel ratio, in place: the object, its listeners, focus, hover and
    /// active state, form state (values, checkedness, selection, caret and any IME composition) and running transitions and animations
    /// carry over.
    /// </summary>
    /// <remarks>
    /// <list type="bullet">
    /// <item><description>Media queries are evaluated again (Media Queries 4: <c>width</c>, <c>height</c>, <c>aspect-ratio</c>, <c>orientation</c>,
    /// <c>resolution</c>), so rules that switch on or off restyle their elements, and the viewport units (CSS Values 4 §6.1.2) and the
    /// initial containing block (CSS2 §10.1) follow the new size. Style changes that a rule switching on or off causes start transitions
    /// like any other style change.</description></item>
    /// <item><description>Scroll positions are clamped to the new scrolling areas and written back, so a position cut short by a smaller
    /// viewport does not come back when the viewport grows (CSSOM View). <c>scroll</c> events fire for each position that moved.</description></item>
    /// <item><description>The element under the last pointer position is looked up again, because the content moved under a still pointer:
    /// <c>pointerover</c>, <c>pointerout</c>, <c>pointerenter</c>, <c>pointerleave</c> (and the mouse counterparts) fire for the change and
    /// <c>:hover</c> follows, but no <c>pointermove</c> is sent. A pointer outside the new viewport has left every element only once the
    /// host sends <see cref="PointerAction.Leave"/>, as the host knows where its window ends.</description></item>
    /// <item><description>A focused element that a media query hides loses focus (HTML focus fixup).</description></item>
    /// <item><description>Painting with <see cref="Repaint"/> after a resize is a full paint into the same retained list; items that survive keep
    /// their ids, so the list's damage region covers what changed.</description></item>
    /// </list>
    /// A call with the same size and ratio as the current ones does nothing and allocates nothing. <see cref="Generation"/> counts up
    /// once for a change, and <see cref="Page"/> keeps its object unless a media query changed which elements are rendered, in which case
    /// it is a new page, as after any restyle that does that.
    /// </remarks>
    /// <param name="width">The new viewport width in CSS px, from 1 to <see cref="MaxViewportSize"/>.</param>
    /// <param name="height">The new viewport height in CSS px, from 1 to <see cref="MaxViewportSize"/>.</param>
    /// <param name="devicePixelRatio">Device pixels per CSS px, above 0 and up to <see cref="MaxDevicePixelRatio"/>.</param>
    /// <param name="cancellationToken">Cancels the relayout.</param>
    /// <returns><see cref="InputOutcome.None"/> for a no-op; otherwise <see cref="InputOutcome.Relaid"/> (paint again), with <see cref="InputOutcome.Scrolled"/> when a scroll position was clamped and <see cref="InputOutcome.StatesChanged"/> or <see cref="InputOutcome.FocusChanged"/> when hover or focus changed.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A size is NaN, below 1 or above <see cref="MaxViewportSize"/>, or the ratio is NaN, not above 0 or above <see cref="MaxDevicePixelRatio"/>.</exception>
    /// <exception cref="OperationCanceledException">Cancelled while laying out; calling again with the same arguments finishes the work.</exception>
    public InputOutcome SetViewport(double width, double height, double devicePixelRatio, CancellationToken cancellationToken = default)
    {
        FlushPending();
        if (!(width >= 1 && width <= MaxViewportSize))
        {
            throw new ArgumentOutOfRangeException(nameof(width), width, "The viewport width must be from 1 to " + MaxViewportSize.ToString(System.Globalization.CultureInfo.InvariantCulture) + " px.");
        }

        if (!(height >= 1 && height <= MaxViewportSize))
        {
            throw new ArgumentOutOfRangeException(nameof(height), height, "The viewport height must be from 1 to " + MaxViewportSize.ToString(System.Globalization.CultureInfo.InvariantCulture) + " px.");
        }

        if (!(devicePixelRatio > 0 && devicePixelRatio <= MaxDevicePixelRatio))
        {
            throw new ArgumentOutOfRangeException(nameof(devicePixelRatio), devicePixelRatio, "The device pixel ratio must be above 0 and at most " + MaxDevicePixelRatio.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".");
        }

        // A relayout a cancellation cut short leaves the page marked; the same call again does the work, so the comparison is with what
        // the page was last brought up to date for.
        if (!_viewportPending && width == _options.ViewportWidth && height == _options.ViewportHeight && devicePixelRatio == _options.DevicePixelRatio)
        {
            return InputOutcome.None;
        }

        InputOutcome outcome = FlushStates(cancellationToken);
        // A relayout a cancellation cut short is finished by the next call, which reports the change from the viewport before the first attempt.
        _viewportBefore ??= Viewport;
        _viewportPending = true;
        _motionNow = Math.Max(_motionNow, _lastTime);

        // Media Queries 4 §2.1: the features are evaluated against the viewport again, so the cascade's rule set can differ; the interaction
        // state (hover, focus, form state) stays in the context. When every condition in the sheets answers the same for the old and the new
        // features, the cascade (and the live one, with its hover and focus) is kept as it is.
        DocumentStyles before = CurrentView();
        StyleContext context = before.Context;
        MediaFeatures media = CurrentMedia with { Width = width, Height = height, DevicePixelRatio = devicePixelRatio };
        bool sameCascade = !HtmlPage.MediaOutcomesMayDiffer(before, CurrentMedia, media);
        _hostMedia = media;
        HtmlPageOptions options = _options.WithViewport(width, height, devicePixelRatio);
        _options = options;
        _page.Options = options;
        _hits.SetViewport(width, height);
        // The ratio is read by the styles too (computed border widths are whole device pixels), so a change of it restyles like a resize.
        {
            StyleSource source;
            if (sameCascade)
            {
                source = _live is not null ? new StyleSource(_live) : new StyleSource(before);
            }
            else
            {
                DocumentStyles styles = before.WithContext(context with { Media = media }, cancellationToken);
                _view = styles;
                _live = null;
                _viewStale = false;
                _page.RefreshFontFaces(before, styles, cancellationToken);
                source = new StyleSource(styles);
            }

            if (!DisableInPlaceRestyle && _page.TryResize(options, source, sameCascade, _motionNow, cancellationToken))
            {
                _hits.Invalidate();
            }
            else
            {
                // A media query can change which elements are rendered, so styled node numbers can move; scroll positions follow their elements.
                HtmlPage old = _page;
                _page = Rebuilt(old, source.ToSnapshot(), "viewport", cancellationToken);
                _hits = NewHitTester(_page);
                _queries = new LayoutQueries(_page, _hits, this);
            }
        }

        SettleContainers(cancellationToken);
        _viewportPending = false;
        _generation++;
        outcome |= InputOutcome.Relaid;

        // HTML §4.8.4.3 "react to environment changes": the host may choose another picture for the new viewport or pixel ratio.
        if (_page.ImageChoicesMoved())
        {
            outcome |= ImageAvailable(cancellationToken);
        }

        _holdSnapEvents = true;
        try
        {
            ResnapAll(0);
        }
        finally
        {
            _holdSnapEvents = false;
        }

        UpdateAllSnapTargets();
        outcome |= ClampScrollPositions();

        // The content moved under a still pointer, as after a scroll: boundary events and :hover follow.
        RefreshHover();

        // HTML focus fixup: a focused element that stopped being focusable (a media query hid it) loses focus.
        if (!_focused.IsNull && !IsFocusableNode(_focused))
        {
            outcome |= SetFocus(default, FocusReason.Script, false);
        }

        NoteFontFaces();
        ViewportInfo viewportBefore = _viewportBefore!.Value;
        _viewportBefore = null;
        if (viewportBefore != Viewport)
        {
            RaiseViewportChanged(in viewportBefore);
            EvaluateWatches();
        }

        return outcome | FlushStates(cancellationToken);
    }

    private bool _viewportPending;
    private ViewportInfo? _viewportBefore;

    private DeviceViewport? _metaViewportDevice;
    private long _metaVersion = -1;
    private bool _applyingMetaViewport;

    // The document's meta elements in tree order, and the last of them that says something about the viewport (or -1): no later one
    // does. Kept up to date from the change record, so that an edit costs what it touches and not a walk of every meta element.
    private LiveElementCollection? _metas;
    private readonly List<MutableNode> _metaList = [];
    private readonly Dictionary<ulong, int> _metaIndex = [];
    private readonly Stack<MutableNode> _metaSearch = new();
    private int _metaWinner = -1;
    private long _metaCursor;
    private bool _metaListStale;
    private string? _metaContent;
    private DeviceViewport _metaResolvedFor;
    private DeviceViewport? _metaResolved;

    /// <summary>
    /// Set by a host that shows the page as a mobile browser does, to the screen area the page gets: the layout viewport then follows the
    /// document's <c>&lt;meta name="viewport"&gt;</c> as <see cref="ViewportMeta.Resolve"/> reads it. It is brought up to date before anything
    /// that reads the page, so a script that writes the element sees the new size at once. Null, the default, ignores the element; setting
    /// null leaves the viewport as it is, for the host to set with <see cref="SetViewport"/>. Only a page that follows a mutable document
    /// reads the element.
    /// </summary>
    public DeviceViewport? MetaViewportDevice
    {
        get => _metaViewportDevice;
        set
        {
            if (value == _metaViewportDevice)
            {
                return;
            }

            // Changes were not followed while there was no device.
            _metaListStale |= _metaViewportDevice is null;
            _metaViewportDevice = value;
            _metaVersion = -1;
            FlushPending();
        }
    }

    private void ApplyMetaViewport(CancellationToken cancellationToken)
    {
        if (_metaViewportDevice is not { } device || _mutable is null || _applyingMetaViewport || _flushing || _disposed
            || (_mutable.Version == _metaVersion && !_mutable.HasPendingChanges))
        {
            return;
        }

        _applyingMetaViewport = true;
        long version = _mutable.Version;
        try
        {
            string? content = MetaViewportContent();
            if (_metaResolved is null || device != _metaResolvedFor || !string.Equals(content, _metaContent, StringComparison.Ordinal))
            {
                _metaResolved = ViewportMeta.Resolve(device, content);
                _metaResolvedFor = device;
                _metaContent = content;
            }

            DeviceViewport layout = _metaResolved.Value;
            _metaVersion = version;
            _carriedOutcome |= SetViewport(layout.Width, layout.Height, layout.DevicePixelRatio, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            _metaVersion = -1;
            throw;
        }
#pragma warning disable CA1031 // The element is the page's: it must not make every later flush and query of the page throw.
        catch (Exception e) when (e is not OutOfMemoryException)
#pragma warning restore CA1031
        {
            // Not tried again until the document changes.
            _metaVersion = version;
        }
        finally
        {
            _applyingMetaViewport = false;
        }
    }

    // The last meta viewport element with something to say wins.
    private string? MetaViewportContent()
    {
        if (!_metaListStale && _metas is not null)
        {
            ReadMetaChanges();
        }

        if (_metaListStale || _metas is null)
        {
            _metaCursor = _mutable!.Store.Changes.Version;
            _metas ??= _mutable.Root.GetElementsByTagName("meta");
            _metaList.Clear();
            _metaIndex.Clear();
            foreach (MutableNode meta in _metas)
            {
                _metaIndex[meta.Key] = _metaList.Count;
                _metaList.Add(meta);
            }

            _metaWinner = LastViewportMeta(_metaList.Count - 1);
            _metaListStale = false;
        }

        return _metaWinner < 0 ? null : _metaList[_metaWinner].GetAttribute("content");
    }

    private void ReadMetaChanges()
    {
        ChangeRecord record = _mutable!.Store.Changes;
        while (!_metaListStale)
        {
            ChangeRead read = record.Read(ref _metaCursor, out Change change);
            if (read != ChangeRead.Entry)
            {
                _metaListStale = read == ChangeRead.Lost;
                return;
            }

            if (change.Kind == ChangeKind.Attribute)
            {
                if (_metaIndex.TryGetValue(change.Node.Key, out int index) && !_metaList[index].IsStale)
                {
                    if (SaysViewport(_metaList[index]))
                    {
                        _metaWinner = Math.Max(_metaWinner, index);
                    }
                    else if (index == _metaWinner)
                    {
                        _metaWinner = LastViewportMeta(index - 1);
                    }
                }
            }
            else if (change.Kind is ChangeKind.Inserted or ChangeKind.Removed)
            {
                MutableNode node = _mutable.NodeAt(change.Node);
                _metaListStale = node.IsNull || HoldsMeta(node);
            }
        }
    }

    private int LastViewportMeta(int from)
    {
        while (from >= 0 && !SaysViewport(_metaList[from]))
        {
            from--;
        }

        return from;
    }

    private static bool SaysViewport(MutableNode meta) =>
        !meta.IsStale && string.Equals(meta.GetAttribute("name"), "viewport", StringComparison.OrdinalIgnoreCase) && meta.GetAttribute("content") is not null;

    // Without recursion: a tree is as deep as its author likes.
    private bool HoldsMeta(MutableNode node)
    {
        _metaSearch.Clear();
        _metaSearch.Push(node);
        while (_metaSearch.TryPop(out MutableNode next))
        {
            if (next.Kind == NodeKind.Element && next.LocalName == "meta")
            {
                return true;
            }

            foreach (MutableNode child in next.Children)
            {
                _metaSearch.Push(child);
            }
        }

        return false;
    }

    // CSSOM View: a scroll position outside the new scrolling area moves to the nearest position inside it, and that is a scroll.
    private InputOutcome ClampScrollPositions()
    {
        int moved = _page.Scroll.ClampToRanges(_page.Fragments, _hits.ViewportRange, ref _movedScroll, out bool viewport);
        if (!viewport && moved == 0)
        {
            return InputOutcome.None;
        }

        if (viewport)
        {
            FireScroll(_page.Document.Root);
            FireScrollEnd(_page.Document.Root);
        }

        for (int i = 0; i < moved; i++)
        {
            int source = _page.Styled.SourceIndexOf(_movedScroll[i]);
            if (source >= 0)
            {
                Node movedNode = _page.Document.GetNode(source);
                FireScroll(movedNode);
                FireScrollEnd(movedNode);
            }
        }

        return InputOutcome.Scrolled;
    }
}

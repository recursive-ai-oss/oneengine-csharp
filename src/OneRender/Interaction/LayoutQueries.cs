using OneRender.Painting;
using System.Diagnostics.CodeAnalysis;
using OneRender.Layout;
using OneRender.Style;
using OneRender.Tree;
using RecursiveAI.OneHtml;

namespace OneRender.Interaction;

/// <summary>
/// The geometry queries of CSSOM View for the elements of a laid-out page, answered from the fragment tree. A query over a <see cref="LivePage"/> first
/// flushes the page's pending edits (a forced layout, as in a browser); an <see cref="HtmlPage"/> applies its changes as they happen. Lengths in CSS px; the integer members round the way the specification says
/// (CSSOM View §6: the value is rounded to the nearest integer, halves away from zero).
/// </summary>
/// <remarks>
/// Rectangles from <see cref="GetBoundingClientRect(Node)"/> and <see cref="GetClientRects(Node, Span{Rect})"/> are in viewport
/// coordinates: they follow scrolling and transforms. The <c>Offset*</c>, <c>Client*</c> and <c>Scroll*</c> sizes are layout values
/// that ignore transforms. A node that generated no box (for example <c>display: none</c>) answers zero, empty or null.
/// </remarks>
public sealed partial class LayoutQueries
{
    private readonly HtmlPage? _html;
    private readonly LivePage? _live;
    private readonly InteractivePage? _owner;
    private readonly StyledTree _styled;
    private readonly BoxTree _boxes;
    private readonly FragmentTree _fragments;
    private readonly ScrollState _scroll;
    private readonly HitTester _hits;

    /// <summary>Creates the queries for a page.</summary>
    /// <param name="page">The laid-out page.</param>
    /// <param name="hits">A hit tester for the page's fragment tree, used for the scroll and transform mapping.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException">The hit tester is for another fragment tree.</exception>
    public LayoutQueries(HtmlPage page, HitTester hits) : this(page, hits, null)
    {
    }

    // `owner` is the interactive page that follows a mutable document: the MutableNode members commit its pending edits through it.
    internal LayoutQueries(HtmlPage page, HitTester hits, InteractivePage? owner)
    {
        _owner = owner;
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(hits);
        if (!ReferenceEquals(page.Fragments, hits.Tree))
        {
            throw new ArgumentException("The hit tester is for another page.", nameof(hits));
        }

        _html = page;
        _styled = page.Styled;
        _boxes = page.Boxes;
        _fragments = page.Fragments;
        _scroll = page.Scroll;
        _hits = hits;
        page.SvgSubjects = TrySvgSubject;
    }

    /// <summary>Creates the queries for a page built from a styled-node tree; every query first flushes the page's pending edits.</summary>
    /// <param name="page">The live page.</param>
    /// <param name="hits">A hit tester for the page's fragment tree, used for the scroll and transform mapping.</param>
    /// <remarks>Only the members that take a <see cref="StyledNode"/> answer for such a page; the <see cref="Node"/> members return their "no box" answers because there is no document.</remarks>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException">The hit tester is for another fragment tree.</exception>
    public LayoutQueries(LivePage page, HitTester hits)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(hits);
        if (!ReferenceEquals(page.Fragments, hits.Tree))
        {
            throw new ArgumentException("The hit tester is for another page.", nameof(hits));
        }

        _live = page;
        _styled = page.Styled;
        _boxes = page.Boxes;
        _fragments = page.Fragments;
        _scroll = page.Scroll;
        _hits = hits;
    }

    // CSSOM View: a geometry query sees the effect of every edit made before it. The edits are applied here, and only what they
    // touched is laid out again.
    private void Sync()
    {
        if (_live is { NeedsFlush: true } live)
        {
            live.Flush();
        }

        _owner?.SyncAnchorScroll();
    }

    private double ViewportWidth => _html?.Options.ViewportWidth ?? _live!.ViewportWidth;

    private double ViewportHeight => _html?.Options.ViewportHeight ?? _live!.ViewportHeight;

    private StyledNode StyledOf(Node element)
    {
        Sync();
        return SyncedStyledOf(element);
    }

    // For the walks up the ancestors, after the query has synced once.
    private StyledNode SyncedStyledOf(Node element) =>
        _html is null || element.IsNull || !ReferenceEquals(element.Document, _html.Document) ? default : _styled.FindBySource(element.Index);

    private Box BoxOf(StyledNode s) => s.IsNull ? default : _boxes.PrincipalBox(s);

    private Fragment FirstFragment(StyledNode s) => _fragments.FragmentOf(BoxOf(s));

    private bool IsRoot(StyledNode s) => s.Equals(_styled.Root);

    // CSS Viewport 1 §4.1: apart from the rectangles, element geometry reads as unscaled lengths, the layout value divided by the element's
    // effective zoom. The viewport (the root element's client and scroll sizes) is in viewport units and is not divided.
    private static double Z(StyledNode s) => s.IsNull ? 1 : s.Values.Zoom;

    private static int Round(double v) => double.IsNaN(v) ? 0 : (int)Math.Clamp(Math.Round(v, MidpointRounding.AwayFromZero), int.MinValue, int.MaxValue);

    // ------------------------------------------------------------------ rectangles

    /// <summary><c>getClientRects()</c>: the border box of each fragment of the element in the viewport, in tree order; an inline box split across lines gives one per piece.</summary>
    /// <param name="element">The element.</param>
    /// <param name="rects">Receives the rectangles; extra ones are dropped.</param>
    /// <returns>The number written.</returns>
    public int GetClientRects(Node element, Span<Rect> rects)
    {
        StyledNode s = StyledOf(element);
        // CSSOM View, getClientRects step 2: an element with an SVG layout box has one rectangle, that of its bounding box.
        if (s.IsNull && rects.Length > 0 && TrySvgRect(element, out Rect svg, out _) && svg.X != double.MaxValue)
        {
            rects[0] = svg;
            return 1;
        }

        return GetClientRects(s, rects);
    }

    /// <summary><see cref="GetClientRects(Node, Span{Rect})"/> for a styled node.</summary>
    /// <param name="element">The styled element.</param>
    /// <param name="rects">Receives the rectangles.</param>
    /// <returns>The number written.</returns>
    public int GetClientRects(StyledNode element, Span<Rect> rects)
    {
        Sync();
        int n = 0;
        FragmentTree tree = _fragments;
        Box principal = BoxOf(element);
        if (!principal.IsNull && principal.Kind == BoxKind.Inline)
        {
            if ((principal.Flags & BoxTraits.Wbr) != 0)
            {
                return 0; // a wbr has a box (getBoundingClientRect) but no client rects, as in Chrome
            }

            // An empty inline has no leaves, and still has the one rectangle of its own box, as wide as nothing (CSSOM View, getClientRects).
            if (TryLeafRects(principal, rects, out int leaves) && leaves > 0)
            {
                return leaves;
            }
        }

        for (Box box = BoxOf(element); !box.IsNull && n < rects.Length; box = box.NextPiece)
        {
            for (Fragment f = tree.FragmentOf(box); !f.IsNull && n < rects.Length; f = f.NextOfBox)
            {
                rects[n++] = _hits.ToViewport(f, _hits.AbsoluteBox(f.Index));
                if (f.NextOfBox.IsNull && !box.NextPiece.IsNull)
                {
                    // CSSOM View: the blocks that split an inline are rectangles of it too, as wide as the container (CSS2 §9.2.1.1).
                    for (int i = 0; n < rects.Length && tree.TryGetBlockContinuation(f, i, out Rect continuation); i++)
                    {
                        rects[n++] = _hits.ToViewport(f, continuation);
                    }
                }
            }
        }

        if (n == 0 && rects.Length > 0 && TryLinelessInline(principal, out Rect lineless))
        {
            rects[n++] = lineless;
        }

        return n;
    }

    // An inline box with no border, padding, margin, background, positioning or opacity makes no fragment of its own in Chrome, so its client
    // rects are those of what it holds: one per run of text (the hyphen a break adds is a run of its own), one for each forced break and wbr,
    // and one for each inline box that is drawn. An inline holding something atomic or a block keeps one rectangle per line piece.
    private bool TryLeafRects(Box principal, Span<Rect> rects, out int count)
    {
        count = 0;
        int n = 0;
        FragmentTree tree = _fragments;
        for (Box box = principal; !box.IsNull; box = box.NextPiece)
        {
            if (!box.NextPiece.IsNull && tree.TryGetBlockContinuation(tree.FragmentOf(box), 0, out _))
            {
                return false;
            }

            for (Fragment f = tree.FragmentOf(box); !f.IsNull; f = f.NextOfBox)
            {
                if (!IsCulledInline(f) || !LeafRects(f, rects, ref n))
                {
                    return false;
                }
            }
        }

        count = n;
        return true;
    }

    private bool LeafRects(Fragment f, Span<Rect> rects, ref int n)
    {
        // By the fragments' own links, not by recursion: culled inline boxes can nest as deep as the document.
        Fragment c = f.FirstChild;
        while (!c.IsNull)
        {
            if (c.Kind == FragmentKind.Text)
            {
                if (n < rects.Length)
                {
                    rects[n++] = _hits.ToViewport(c, _hits.AbsoluteBox(c.Index));
                }
            }
            else if (c.Kind != FragmentKind.Box)
            {
                return false;
            }
            else
            {
                BoxKind kind = c.Box.Kind;
                if (kind == BoxKind.Inline && (c.Box.Flags & BoxTraits.Wbr) == 0 && IsCulledInline(c))
                {
                    // Text raised or lowered off the baseline is not where the element's own boxes are: it keeps those.
                    ComputedValues cv = c.Box.Values;
                    if (cv.VerticalAlign != VerticalAlignKind.Baseline || cv.VerticalAlignOffset.Value != 0)
                    {
                        return false;
                    }

                    if (!c.FirstChild.IsNull)
                    {
                        c = c.FirstChild;
                        continue;
                    }
                }
                else if (kind is BoxKind.Inline or BoxKind.LineBreak)
                {
                    if (n < rects.Length)
                    {
                        rects[n++] = _hits.ToViewport(c, _hits.AbsoluteBox(c.Index));
                    }
                }
                else
                {
                    return false;
                }
            }

            while (c.NextSibling.IsNull)
            {
                c = c.Parent;
                if (c.Index == f.Index)
                {
                    return true;
                }
            }

            c = c.NextSibling;
        }

        return true;
    }

    private static bool IsCulledInline(Fragment f)
    {
        ComputedValues v = f.Box.Values;
        return f.Border.Horizontal == 0 && f.Border.Vertical == 0 && f.Padding.Horizontal == 0 && f.Padding.Vertical == 0
            && v.MarginLeft.Value == 0 && v.MarginRight.Value == 0 && v.BackgroundColor.A == 0 && v.Position == PositionKind.Static && v.Opacity >= 1;
    }

    /// <summary>
    /// <c>getBoundingClientRect()</c>: the smallest rectangle in the viewport that contains the element's client rects, ignoring empty
    /// ones unless all are empty; all zero when the element has none.
    /// </summary>
    /// <param name="element">The element.</param>
    /// <returns>The rectangle.</returns>
    public Rect GetBoundingClientRect(Node element)
    {
        StyledNode s = StyledOf(element);
        return s.IsNull && TrySvgRect(element, out Rect svgRect, out _) ? svgRect : SyncedBoundingClientRect(s);
    }

    /// <summary>
    /// The border box of a pseudo-element's box, in viewport coordinates as <see cref="GetBoundingClientRect(Node)"/> gives an element's, with
    /// scrolling and transforms: the union of its fragments. For <c>::before</c>, <c>::after</c>, <c>::marker</c>, <c>::backdrop</c> and the
    /// <c>select</c> parts.
    /// </summary>
    /// <param name="element">The element the pseudo-element belongs to.</param>
    /// <param name="pseudo">Which pseudo-element.</param>
    /// <param name="rect">The rectangle; empty at the origin when there is no box.</param>
    /// <returns>False when the element has no such box, and for <see cref="PseudoElementTarget.None"/> and pseudo-elements that have no box here.</returns>
    public bool TryGetPseudoElementRect(Node element, PseudoElementTarget pseudo, out Rect rect)
    {
        rect = default;
        StyledNode s = StyledOf(element);
        if (s.IsNull || !Animation.AnimationKeys.HasBox(pseudo))
        {
            return false;
        }

        StyledNode box = _styled.FindPseudoBox(s, pseudo);
        if (box.IsNull || FirstFragment(box).IsNull)
        {
            return false;
        }

        rect = pseudo == PseudoElementTarget.Marker ? MarkerClientRect(box) : SyncedBoundingClientRect(box);
        return true;
    }

    // The rectangle of a ::marker box. CSS Lists 3 section 3: an outside marker is a box of its own as high as its line, so an image taller
    // than its text is inside it.
    internal Rect MarkerClientRect(StyledNode box)
    {
        Rect rect = GetBoundingClientRect(box);
        Box marker = BoxOf(box);
        if (!marker.IsNull && (marker.Flags & BoxTraits.OutsideRichMarker) != 0)
        {
            for (Box child = marker.FirstChild; !child.IsNull; child = child.NextSibling)
            {
                if (!_fragments.FragmentOf(child).IsNull)
                {
                    rect = rect.Union(BoundingUnion(child));
                }
            }
        }

        return rect;
    }

    /// <summary>
    /// The border box of an element's first fragment in viewport coordinates, with scrolling and sticky offsets but ignoring every
    /// transform: what CSSOM View's <c>HTMLImageElement.x</c> and <c>y</c> are measured from.
    /// </summary>
    /// <param name="element">The element.</param>
    /// <returns>The rectangle; empty at the origin when the element has no box.</returns>
    public Rect GetBorderBoxIgnoringTransforms(Node element)
    {
        StyledNode s = StyledOf(element);
        Fragment f = s.IsNull ? default : FirstFragment(s);
        return f.IsNull ? default : _hits.ToViewport(f, _hits.AbsoluteBox(f.Index), ownTransform: false, transforms: false);
    }

    // For a view timeline: the svg that draws an element, and the element's bounding box from that svg's border box.
    private bool TrySvgSubject(int element, out Fragment svg, out Rect within)
    {
        within = default;
        if (!TrySvgScene(_html!.Document.GetNode(element), out _, out svg, out SvgHitScene? scene, out double ox, out double oy))
        {
            return false;
        }

        double x, y, w, h;
        // A foreignObject draws no shape: its bounding box is its own rectangle, through the transforms down to it.
        if (scene.TryForeign(element, out SvgHitScene.ForeignPlacement foreign))
        {
            foreign.Bounds(out x, out y, out w, out h);
        }
        else if (!scene.TryBounds(_html!.Document.GetNode(element), out x, out y, out w, out h) || w < 0)
        {
            return false;
        }

        within = new Rect(ox + x, oy + y, w, h);
        return true;
    }

    // An element inside an inline svg has no box of its own: its rectangle is the bounding box of its shapes (SVG 2 §8.9, getBBox) carried
    // through the transforms down to the svg's content box, then into the viewport. A tspan is the box of the text it holds.
    private bool TrySvgRect(Node element, out Rect rect, out StyledNode owner, bool stroke = false, bool clip = false)
    {
        rect = default;
        if (!TrySvgScene(element, out owner, out Fragment first, out SvgHitScene? scene, out double ox, out double oy)
            || !scene.TryBounds(element, out double x, out double y, out double w, out double h))
        {
            owner = default;
            return false;
        }

        if (clip && !scene.TryClipBounds(element, out x, out y, out w, out h))
        {
            return false;
        }

        // Nothing of it shows: the caller gets a rectangle no other one meets.
        bool hidden = w < 0;
        if (hidden)
        {
            w = h = 0;
        }

        if (stroke)
        {
            scene.WidenToStroke(element, ref x, ref y, ref w, ref h);
        }

        Rect box = _hits.AbsoluteBox(first.Index);
        rect = _hits.ToViewport(first, new Rect(box.X + ox + x, box.Y + oy + y, w, h));
        // SVG geometry is single precision (SVG 2 section 4.5.4), so sums of doubles must not show digits it cannot hold.
        rect = new Rect((float)rect.X, (float)rect.Y, (float)rect.Width, (float)rect.Height);
        if (hidden)
        {
            rect = new Rect(double.MaxValue, double.MaxValue, 0, 0);
        }

        return true;
    }

    internal bool TryMeasureSvgText(Node element, List<SvgCharacterGeometry> into)
    {
        if (_hits.SvgGeometry is not { } geometry || !TrySvgScene(element, out _, out _, out SvgHitScene? scene, out _, out _))
        {
            return false;
        }

        int handle = scene.HandleOf(element);
        return handle >= 0 && geometry.TryMeasureText(scene.Markup, scene.Width, scene.Height, handle, into);
    }

    // A point of an element's content box where it shows in the viewport, through the scrolling and transforms around it.
    internal bool TryMapContentPoint(Node element, double x, double y, out double viewportX, out double viewportY)
    {
        viewportX = viewportY = 0;
        StyledNode s = StyledOf(element);
        Fragment f = s.IsNull ? default : FirstFragment(s);
        if (f.IsNull)
        {
            return false;
        }

        Rect box = _hits.AbsoluteBox(f.Index);
        Insets border = _fragments.BorderOf(f.Index), padding = _fragments.PaddingOf(f.Index);
        Rect at = _hits.ToViewport(f, new Rect(box.X + border.Left + padding.Left + x, box.Y + border.Top + padding.Top + y, 0, 0));
        (viewportX, viewportY) = (at.X, at.Y);
        return true;
    }

    // The scene of the inline svg an element is drawn by, with where that svg's content box starts.
    private bool TrySvgScene(Node element, out StyledNode owner, out Fragment first, [NotNullWhen(true)] out SvgHitScene? found, out double ox, out double oy)
    {
        owner = default;
        first = default;
        found = null;
        ox = oy = 0;
        if (element.IsNull || !element.IsElement || element.Namespace != ElementNamespace.Svg)
        {
            return false;
        }

        for (Node a = element.Parent; !a.IsNull; a = a.Parent)
        {
            if (!a.IsElement || a.Namespace != ElementNamespace.Svg || !a.LocalName.Equals("svg", StringComparison.Ordinal))
            {
                continue;
            }

            StyledNode svg = _styled.FindBySource(a.Index);
            if (svg.IsNull || svg.Replaced != ReplacedKind.Svg)
            {
                continue;
            }

            first = FirstFragment(svg);
            if (first.IsNull || _hits.SvgSceneOf(first.Index, svg, out ox, out oy) is not { } scene)
            {
                return false;
            }

            owner = svg;
            found = scene;
            return true;
        }

        return false;
    }

    // CSSOM section 9 with CSS Transforms 1 section 6: the reference box of an element inside an inline svg, for its resolved values.
    internal bool TrySvgReferenceBox(Node element, TransformBoxKind kind, out double width, out double height)
    {
        width = height = 0;
        for (Node a = element.Parent; !a.IsNull; a = a.Parent)
        {
            if (!a.IsElement || a.Namespace != ElementNamespace.Svg || !a.LocalName.Equals("svg", StringComparison.Ordinal))
            {
                continue;
            }

            StyledNode svg = _styled.FindBySource(a.Index);
            if (svg.IsNull || svg.Replaced != ReplacedKind.Svg)
            {
                continue;
            }

            Fragment first = FirstFragment(svg);
            return !first.IsNull && _hits.SvgSceneOf(first.Index, svg, out _, out _) is { } scene && scene.TryReferenceBox(element, kind, out width, out height);
        }

        return false;
    }

    /// <summary><see cref="GetBoundingClientRect(Node)"/> for a styled node.</summary>
    /// <param name="element">The styled element.</param>
    /// <returns>The rectangle.</returns>
    public Rect GetBoundingClientRect(StyledNode element)
    {
        Sync();
        return SyncedBoundingClientRect(element);
    }

    private Rect SyncedBoundingClientRect(StyledNode element)
    {
        FragmentTree tree = _fragments;
        Box principal = BoxOf(element);
        if (!principal.IsNull && principal.NextPiece.IsNull)
        {
            // One fragment, as most elements have: its rectangle is the answer.
            Fragment only = tree.FragmentOf(principal);
            if (!only.IsNull && only.NextOfBox.IsNull)
            {
                return _hits.ToViewport(only, _hits.AbsoluteBox(only.Index));
            }
        }

        return BoundingUnion(principal);
    }

    // A method of its own: what the union keeps is not set up for the single fragment above.
    private Rect BoundingUnion(Box principal)
    {
        bool any = false, anyNonEmpty = false;
        Rect all = default, nonEmpty = default;
        FragmentTree tree = _fragments;
        for (Box box = principal; !box.IsNull; box = box.NextPiece)
        {
            for (Fragment f = tree.FragmentOf(box); !f.IsNull; f = f.NextOfBox)
            {
                Add(_hits.ToViewport(f, _hits.AbsoluteBox(f.Index)));
                if (f.NextOfBox.IsNull && !box.NextPiece.IsNull)
                {
                    // The blocks that split an inline are rectangles of it too, as in getClientRects (CSS2 §9.2.1.1).
                    for (int i = 0; tree.TryGetBlockContinuation(f, i, out Rect continuation); i++)
                    {
                        Add(_hits.ToViewport(f, continuation));
                    }
                }
            }
        }

        if (!any)
        {
            return TryLinelessInline(principal, out Rect empty) ? empty : default;
        }

        return anyNonEmpty ? nonEmpty : all;

        void Add(Rect r)
        {
            // CSSOM View getBoundingClientRect: rectangles of no size do not stretch the union, and when all are such, the first is the answer.
            // As browsers do it, a rectangle counts when it has a height: a block of no height inside an inline does not give the inline its width.
            all = any ? all : r;
            any = true;
            if (r.Height > 0)
            {
                nonEmpty = anyNonEmpty ? nonEmpty.Union(r) : r;
                anyNonEmpty = true;
            }
        }
    }

    // An inline box in content that made no line (only out-of-flow boxes beside it) has no fragment, yet it exists and has one rectangle of no
    // size at the start of its container's content box, like the boxes of a phantom line (CSS Inline 3 section 2.2).
    private bool TryLinelessInline(Box box, out Rect rect)
    {
        rect = default;
        if (box.IsNull || box.Kind != BoxKind.Inline)
        {
            return false;
        }

        Box container = box.Parent;
        while (!container.IsNull && container.Kind == BoxKind.Inline)
        {
            container = container.Parent;
        }

        FragmentTree tree = _fragments;
        Fragment f = container.IsNull ? default : tree.FragmentOf(container);
        if (f.IsNull)
        {
            return false;
        }

        for (Fragment c = f.FirstChild; !c.IsNull; c = c.NextSibling)
        {
            if (c.Kind == FragmentKind.Line)
            {
                return false;
            }
        }

        Insets border = tree.BorderOf(f.Index), padding = tree.PaddingOf(f.Index);
        Rect outer = _hits.AbsoluteBox(f.Index);
        rect = _hits.ToViewport(f, new Rect(outer.X + border.Left + padding.Left, outer.Y + border.Top + padding.Top, 0, 0));
        return true;
    }

    internal Rect ViewportRectOf(Node element) => GetBoundingClientRect(StyledOf(element));

    // ------------------------------------------------------------------ offset*

    // The border boxes of all fragments of the principal box, in layout space, ignoring transforms and scrolling.
    private bool LayoutBox(StyledNode s, out Rect union)
    {
        union = default;
        bool any = false, anyNonEmpty = false;
        Rect nonEmpty = default;
        FragmentTree tree = _fragments;
        Box principal = BoxOf(s);
        for (Box box = principal; !box.IsNull; box = box.NextPiece)
        {
            for (Fragment f = tree.FragmentOf(box); !f.IsNull; f = f.NextOfBox)
            {
                Add(_hits.AbsoluteBox(f.Index), ref union, ref nonEmpty);
                if (f.NextOfBox.IsNull && !box.NextPiece.IsNull)
                {
                    for (int i = 0; tree.TryGetBlockContinuation(f, i, out Rect continuation); i++)
                    {
                        Add(continuation, ref union, ref nonEmpty);
                    }
                }
            }
        }

        // Every line piece counts, and an empty one does not stretch the box, as in getBoundingClientRect.
        if (anyNonEmpty)
        {
            union = nonEmpty;
        }

        return any;

        void Add(Rect r, ref Rect all, ref Rect filled)
        {
            // CSSOM View getBoundingClientRect: rectangles of no size do not stretch the union, and when all are such, the first is the answer.
            // As browsers do it, a rectangle counts when it has a height: a block of no height inside an inline does not give the inline its width.
            all = any ? all : r;
            any = true;
            if (r.Height > 0)
            {
                filled = anyNonEmpty ? filled.Union(r) : r;
                anyNonEmpty = true;
            }
        }
    }

    /// <summary>
    /// <c>Element.currentCSSZoom</c> (CSSOM View section 7.1): the element's effective zoom (CSS Viewport 1 section 4), the product of its own
    /// <c>zoom</c> and its ancestors'; 1 when it generates no box.
    /// </summary>
    /// <param name="element">The element.</param>
    public double CurrentCssZoom(Node element) => CurrentCssZoom(StyledOf(element), sync: false);

    /// <summary><see cref="CurrentCssZoom(Node)"/> for a styled node.</summary>
    /// <param name="element">The styled element.</param>
    public double CurrentCssZoom(StyledNode element) => CurrentCssZoom(element, sync: true);

    private double CurrentCssZoom(StyledNode element, bool sync)
    {
        if (sync)
        {
            Sync();
        }

        return LayoutBox(element, out _) ? Z(element) : 1;
    }

    /// <summary><c>offsetWidth</c>: the width of the border box in px, rounded; 0 without a box.</summary>
    /// <param name="element">The element.</param>
    public int OffsetWidth(Node element) => OffsetWidth(StyledOf(element), sync: false);

    /// <summary><see cref="OffsetWidth(Node)"/> for a styled node.</summary>
    /// <param name="element">The styled element.</param>
    public int OffsetWidth(StyledNode element) => OffsetWidth(element, sync: true);

    private int OffsetWidth(StyledNode element, bool sync)
    {
        if (sync)
        {
            Sync();
        }

        return LayoutBox(element, out Rect r) ? Round(r.Width / Z(element)) : 0;
    }

    /// <summary><see cref="OffsetHeight(Node)"/> for a styled node.</summary>
    /// <param name="element">The styled element.</param>
    public int OffsetHeight(StyledNode element)
    {
        Sync();
        return LayoutBox(element, out Rect r) ? Round(r.Height / Z(element)) : 0;
    }

    /// <summary><see cref="ClientWidth(Node)"/> for a styled node (the viewport width less a classic scrollbar for the root).</summary>
    /// <param name="element">The styled element.</param>
    public int ClientWidth(StyledNode element)
    {
        Sync();
        if (!element.IsNull && IsRoot(element))
        {
            return Round(ViewportRect().Width);
        }

        return HasClientBox(element, out Fragment f) ? Round(ClientExtent(f, horizontal: true) / Z(element)) : 0;
    }

    /// <summary><see cref="ClientHeight(Node)"/> for a styled node (the viewport height for the root).</summary>
    /// <param name="element">The styled element.</param>
    public int ClientHeight(StyledNode element)
    {
        Sync();
        if (!element.IsNull && IsRoot(element))
        {
            return Round(ViewportRect().Height);
        }

        return HasClientBox(element, out Fragment f) ? Round(ClientExtent(f, horizontal: false) / Z(element)) : 0;
    }

    /// <summary><c>offsetHeight</c>: the height of the border box in px, rounded; 0 without a box.</summary>
    /// <param name="element">The element.</param>
    public int OffsetHeight(Node element)
    {
        StyledNode s = StyledOf(element);
        return LayoutBox(s, out Rect r) ? Round(r.Height / Z(s)) : 0;
    }

    /// <summary>
    /// <c>offsetParent</c>: the nearest ancestor that is positioned, is the <c>body</c>, or (for a statically positioned element) is a
    /// <c>td</c>, <c>th</c> or <c>table</c>; null for the root element, the body, elements in the top layer, fixed positioned elements with no containing block above, and elements without a box.
    /// </summary>
    /// <param name="element">The element.</param>
    /// <returns>The ancestor, or the null node.</returns>
    public Node OffsetParent(Node element)
    {
        StyledNode s = StyledOf(element);
        if (s.IsNull || FirstFragment(s).IsNull || IsRoot(s) || FocusRules.IsHtml(element, "body"))
        {
            return default;
        }

        // Chrome 156: an element in the top layer has no offsetParent, wherever it sits in the tree; its offsets count from the initial
        // containing block.
        if (s.Values.TopLayerOrder > 0)
        {
            return default;
        }

        bool isStatic = s.Values.Position == PositionKind.Static;
        bool isFixed = s.Values.Position == PositionKind.Fixed;
        // CSSOM View §7.1 offsetParent: a fixed element with no ancestor that is a containing block for fixed descendants has none.
        if (isFixed && FixedContainingBlockAbove(element).IsNull)
        {
            return default;
        }

        // The ancestors are found through the flat tree, so a box inside a shadow root sees its host and slots. An ancestor that is not a
        // shadow-including ancestor of the element (the shadow tree an assigned element is slotted into) is hidden from it: it is never the
        // answer, and does not make the element sit in a fixed containing block. The shadow-including ancestors lie on the flat chain in their
        // own order (the host of a slotted node is above its slot), so `seen`, the next of them, is followed up along with the walk.
        bool inFixedCb = false;
        Node seen = ShadowIncludingParentElement(element);
        for (Node a = element.FlatParent; isFixed && a.IsElement; a = a.FlatParent)
        {
            if (!a.Equals(seen))
            {
                continue;
            }

            seen = ShadowIncludingParentElement(a);
            StyledNode sa = SyncedStyledOf(a);
            // SVG 2 section 13.5: a foreignObject holds its fixed descendants too.
            if (IsForeignObject(a) || !sa.IsNull && (!IsRoot(sa) || sa.Values.HasLayoutOrPaintContainment) && (sa.Values.CreatesTransformContext || sa.Values.CreatesFilterContainingBlock))
            {
                inFixedCb = true;
                break;
            }
        }

        seen = ShadowIncludingParentElement(element);
        // The containing block for fixed boxes last found above a hidden fixed ancestor: it is above the ones further up too, until the walk
        // passes it, so they need no walk of their own.
        Node found = default;
        for (Node a = element.FlatParent; a.IsElement; a = a.FlatParent)
        {
            if (a.Equals(found))
            {
                found = default;
            }

            StyledNode sa = SyncedStyledOf(a);
            if (!a.Equals(seen))
            {
                if (!sa.IsNull && sa.Values.Position == PositionKind.Fixed && found.IsNull)
                {
                    found = FixedContainingBlockAbove(a);
                    if (found.IsNull)
                    {
                        return default;
                    }
                }

                continue;
            }

            seen = ShadowIncludingParentElement(a);
            bool root = !sa.IsNull && IsRoot(sa);
            if (inFixedCb)
            {
                if (IsForeignObject(a) || !sa.IsNull && !root && (sa.Values.CreatesTransformContext || sa.Values.CreatesFilterContainingBlock))
                {
                    return a;
                }
            }
            else if ((!sa.IsNull && (sa.Values.Position != PositionKind.Static || !root && (sa.Values.CreatesTransformContext || sa.Values.CreatesFilterContainingBlock)))
                || FocusRules.IsHtml(a, "body")
                // SVG 2 section 13.5: a foreignObject is the containing block of everything in it.
                || IsForeignObject(a)
                || (isStatic && (FocusRules.IsHtml(a, "td") || FocusRules.IsHtml(a, "th") || FocusRules.IsHtml(a, "table"))))
            {
                return a;
            }
        }

        return default;
    }

    // The nearest ancestor of the node in the flat tree that is a containing block for fixed-positioned descendants (a foreignObject, a
    // transform, perspective or filter; the root element is excepted unless it has layout or paint containment), or the null node.
    private Node FixedContainingBlockAbove(Node n)
    {
        for (Node a = n.FlatParent; a.IsElement; a = a.FlatParent)
        {
            StyledNode sa = SyncedStyledOf(a);
            if (IsForeignObject(a) || !sa.IsNull && (!IsRoot(sa) || sa.Values.HasLayoutOrPaintContainment) && (sa.Values.CreatesTransformContext || sa.Values.CreatesFilterContainingBlock))
            {
                return a;
            }
        }

        return default;
    }

    // DOM §4.8 shadow-including ancestors: the node's parents, with a shadow root's parent being its host. The nearest of them that is an
    // element, or the null node.
    private static Node ShadowIncludingParentElement(Node node)
    {
        Node p = node.Parent;
        while (!p.IsNull && !p.IsElement)
        {
            p = p.Parent.IsNull && p.IsShadowRoot ? p.Host : p.Parent;
        }

        return p;
    }

    /// <summary><c>offsetLeft</c>: the distance from the padding edge of <see cref="OffsetParent(Node)"/> (or from the page origin when it is null) to the left border edge of the element's first box, rounded; 0 for the body and elements without a box.</summary>
    /// <param name="element">The element.</param>
    public int OffsetLeft(Node element) => Offset(element, vertical: false);

    /// <summary><c>offsetTop</c>: like <see cref="OffsetLeft(Node)"/> for the top edge.</summary>
    /// <param name="element">The element.</param>
    public int OffsetTop(Node element) => Offset(element, vertical: true);

    private int Offset(Node element, bool vertical)
    {
        StyledNode s = StyledOf(element);
        Fragment f = FirstFragment(s);
        if (f.IsNull || FocusRules.IsHtml(element, "body"))
        {
            return 0;
        }

        Rect r = _hits.AbsoluteBox(f.Index);
        _hits.ShiftOf(f.Index, out double sdx, out double sdy);
        double v = (vertical ? r.Y + sdy : r.X + sdx);
        Node parent = OffsetParent(element);
        // CSSOM View offsetLeft: a null or body offsetParent leaves the value relative to the initial containing block origin.
        if (!parent.IsNull && IsForeignObject(parent))
        {
            // It has no box of the page's own: its place is that of its svg geometry.
            Rect outer = GetBoundingClientRect(parent), own = GetBoundingClientRect(element);
            return Round((vertical ? own.Y - outer.Y : own.X - outer.X) / Z(s));
        }

        if (!parent.IsNull && !FocusRules.IsHtml(parent, "body"))
        {
            Fragment pf = FirstFragment(SyncedStyledOf(parent));
            if (!pf.IsNull)
            {
                pf = SpannedFrom(f, pf);
                Rect pr = _hits.AbsoluteBox(pf.Index);
                _hits.ShiftOf(pf.Index, out double pdx, out double pdy);
                v -= vertical ? pr.Y + pdy + pf.Border.Top : pr.X + pdx + pf.Border.Left;
            }
        }

        return Round(v / Z(s));
    }

    // A spanner's containing block is the multi-column container (CSS Multicol 1 section 6), so for the spanner, and for a box positioned
    // against the container from inside it, a positioned ancestor between the two is no origin: the offsets count from the container,
    // as Chrome 156 reports them.
    private Fragment SpannedFrom(Fragment element, Fragment parent)
    {
        Box own = element.Box;
        bool positioned = own.Values.Position == PositionKind.Absolute;
        bool passed = false;
        for (Box x = own; !x.IsNull; x = x.Parent)
        {
            passed |= x.Index == parent.Box.Index;
            if (x.Kind == BoxKind.Container && x.Level == BoxLevel.Block && (x.Flags & BoxTraits.OutOfFlow) == 0 && x.Values.ColumnSpan == ColumnSpanKind.All
                && !passed && (positioned || x.Index == own.Index))
            {
                bool between = false;
                for (Box m = x.Parent; !m.IsNull; m = m.Parent)
                {
                    if (m.Values.IsMulticol)
                    {
                        return between && _fragments.FragmentOf(m) is { IsNull: false } container ? container : parent;
                    }

                    // A box that positions its own descendants holds them inside the spanner's subtree only when it is inside it.
                    between |= m.Index == parent.Box.Index;
                }

                break;
            }

            if (positioned && x.Index != own.Index && x.Values.Position != PositionKind.Static && !x.Parent.IsNull && x.Values.ColumnSpan != ColumnSpanKind.All)
            {
                break;
            }
        }

        return parent;
    }

    private static bool IsForeignObject(Node node) =>
        node.Namespace == ElementNamespace.Svg && node.LocalName.Equals("foreignObject", StringComparison.Ordinal);

    // ------------------------------------------------------------------ client*

    private bool HasClientBox(StyledNode s, out Fragment f)
    {
        f = FirstFragment(s);
        if (f.IsNull)
        {
            return false;
        }

        // CSSOM View: no CSS layout box, or an inline box that is not replaced, gives zero.
        Box box = f.Box;
        return !(box.Kind == BoxKind.Inline);
    }

    // CSSOM View §6: clientWidth and clientHeight are the padding box less the scroll bars, which a classic bar takes from the padding box
    // (CSS Overflow 3 §3), so a box that has bars, or keeps a gutter for them with `scrollbar-gutter`, reports what is left.
    private double ClientExtent(Fragment f, bool horizontal)
    {
        if (f.Box.Context == FormattingContext.Table)
        {
            // CSS Tables 3 §2: the table wrapper box, which is the element's principal box for CSSOM View, has no border or padding of its own
            // (those belong to the table grid box inside it), so its padding box is its border box.
            return horizontal ? f.BorderBox.Width : f.BorderBox.Height;
        }

        double extent = horizontal ? f.BorderBox.Width - f.Border.Horizontal : f.BorderBox.Height - f.Border.Vertical;
        extent -= ClipInset(f, !horizontal, trailing: false) + ClipInset(f, !horizontal, trailing: true);
        Box box = f.Box;
        if (ScrollbarBits.Applies(in box.Values))
        {
            ScrollbarBits.PhysicalGuttersOf(_boxes, box.Index, in box.Values, out double left, out double right, out double bottom);
            extent -= horizontal ? left + right : bottom;
        }

        return Math.Max(0, extent);
    }

    // CSSOM View §6 (client*): a single-line text field clips its text at the content box in the inline axis, so the inline padding is
    // outside what client* reports: it moves clientLeft/clientTop in and narrows clientWidth/clientHeight. The block axis keeps the padding box.
    private static double ClipInset(Fragment f, bool vertical, bool trailing)
    {
        Box box = f.Box;
        if (box.Values.Control is not (Forms.ControlKind.TextField or Forms.ControlKind.Password))
        {
            return 0;
        }

        bool verticalMode = box.Values.WritingMode is not WritingModeKind.HorizontalTb;
        if (verticalMode != vertical)
        {
            return 0;
        }

        Insets p = f.Padding;
        return vertical ? (trailing ? p.Bottom : p.Top) : (trailing ? p.Right : p.Left);
    }

    /// <summary><c>clientTop</c>: the top border width, rounded; 0 for inline boxes and elements without a box.</summary>
    /// <param name="element">The element.</param>
    public int ClientTop(Node element)
    {
        StyledNode s = StyledOf(element);
        return HasClientBox(s, out Fragment f) && f.Box.Context != FormattingContext.Table ? Round((f.Border.Top + ClipInset(f, vertical: true, trailing: false)) / Z(s)) : 0;
    }

    /// <summary><c>clientLeft</c>: the left border width, rounded.</summary>
    /// <param name="element">The element.</param>
    public int ClientLeft(Node element)
    {
        StyledNode s = StyledOf(element);
        return HasClientBox(s, out Fragment f) && f.Box.Context != FormattingContext.Table ? Round((f.Border.Left + ClipInset(f, vertical: false, trailing: false)) / Z(s)) : 0;
    }

    /// <summary>
    /// <c>clientWidth</c>: the width of the padding box (no scroll bars are drawn), rounded; the viewport width for the root element
    /// and, in quirks mode, for the body; 0 for inline boxes and elements without a box.
    /// </summary>
    /// <param name="element">The element.</param>
    public int ClientWidth(Node element)
    {
        StyledNode s = StyledOf(element);
        if (IsViewportElement(element, s))
        {
            return Round(ViewportRect().Width);
        }

        return HasClientBox(s, out Fragment f) ? Round(ClientExtent(f, horizontal: true) / Z(s)) : 0;
    }

    /// <summary><c>clientHeight</c>: see <see cref="ClientWidth(Node)"/>.</summary>
    /// <param name="element">The element.</param>
    public int ClientHeight(Node element)
    {
        StyledNode s = StyledOf(element);
        if (IsViewportElement(element, s))
        {
            return Round(ViewportRect().Height);
        }

        return HasClientBox(s, out Fragment f) ? Round(ClientExtent(f, horizontal: false) / Z(s)) : 0;
    }

    // CSSOM View §6: the root element stands for the viewport in standards mode, the body in quirks mode, where the root is a box like any other.
    private bool IsViewportElement(Node element, StyledNode s) =>
        !s.IsNull && (_html is { Document.Mode: QuirksMode.Quirks } ? FocusRules.IsHtml(element, "body") : IsRoot(s));

    // ------------------------------------------------------------------ scroll*

    // CSSOM View §6: in quirks mode a body that does not scroll by itself (is not potentially scrollable) reports the viewport's scrolling area.
    private bool IsQuirksViewportBody(Node element, StyledNode s, Fragment f) => !IsRoot(s) && IsViewportElement(element, s) && !_hits.IsScrollContainer(f.Index);

    // The least a scrolling area measures. The root's is the viewport's in either mode; a quirks-mode body that scrolls by itself
    // (potentially scrollable) has its own box's, not the viewport's.
    private int ScrollingClient(Node element, StyledNode s, Fragment f, bool horizontal)
    {
        if (IsRoot(s))
        {
            Rect viewport = ViewportRect();
            return Round(horizontal ? viewport.Width : viewport.Height);
        }

        if (IsViewportElement(element, s) && _hits.IsScrollContainer(f.Index))
        {
            return Round(ClientExtent(f, horizontal) / Z(s));
        }

        return horizontal ? ClientWidth(element) : ClientHeight(element);
    }

    /// <summary>
    /// <c>scrollWidth</c>: the width of the scrollable overflow area measured from the padding edge, at least <see cref="ClientWidth(Node)"/>, rounded.
    /// For the root element it is at least the viewport width.
    /// </summary>
    /// <param name="element">The element.</param>
    public int ScrollWidth(Node element)
    {
        StyledNode s = StyledOf(element);
        Fragment f = FirstFragment(_styled.ScrollBox(s));
        // CSSOM View: an inline box has no scrolling area, whatever it holds.
        if (f.IsNull || f.Box.Kind == BoxKind.Inline)
        {
            return 0;
        }

        if (IsQuirksViewportBody(element, s, f))
        {
            return ScrollWidth(_html!.Document.DocumentElement);
        }

        int client = ScrollingClient(element, s, f, horizontal: true);
        // CSSOM View §6: a replaced element has no scrolling box (the clip the user agent sheet gives svg is not one), so its area is its padding box.
        if (!IsRoot(s) && (f.Box.Kind == BoxKind.Replaced || s.Replaced == ReplacedKind.Svg))
        {
            return client;
        }

        if (TryFieldExtent(s, f, horizontal: true, out double text))
        {
            return Math.Max(client, Round(text / Z(s)));
        }

        if (!IsRoot(s) && s.Values.SkipsContents)
        {
            // CSS Containment 2 §4: there is nothing in the box to scroll to, though its contents are laid out so that they can be measured.
            return client;
        }

        if (IsRoot(s))
        {
            ScrollRange vr = _hits.ViewportRange;
            if (vr.MinX < 0)
            {
                // The page starts at the right edge: the area runs from the viewport's right edge to the furthest reachable point on the left.
                return Math.Max(client, Round(client - vr.MinX));
            }

            return Math.Max(client, Round(_fragments.OverflowOf(0).Right + _fragments.BorderBoxOf(0).X));
        }

        if (_hits.IsScrollContainer(f.Index))
        {
            ScrollRange.Origin(in f.Box.Values, f.Box.Context == FormattingContext.Flex, out bool startsRight, out _);
            if (startsRight && f.Box.Values.OverflowX == OverflowKind.Clip)
            {
                // A clipped axis has no scroll range, yet the area still extends as far as the content does (CSSOM View §6).
                ScrollbarBits.PhysicalGuttersOf(_boxes, f.Box.Index, in f.Box.Values, out _, out double rightGutter, out _);
                return Math.Max(client, Round((f.BorderBox.Width - f.Border.Right - rightGutter - f.ScrollableOverflow.X) / Z(s)));
            }

            if (startsRight)
            {
                // CSSOM View §6: the scroll origin is the right edge, so what lies past it cannot be reached and only the overflow toward the
                // left makes the area wider (CSS Overflow 3 §2.2).
                return Math.Max(client, Round(client - ScrollRange.Of(_fragments, f.Index, in f.Box.Values).MinX / Z(s)));
            }
        }

        // The overflow rect always includes the border box; only content past it extends the padding-edge-based scroll area.
        // A scroll container's overflow area starts from its padding box and never counts its own border (CSS Overflow 3 §2.2), so it is read
        // as it stands; for other boxes the stored area includes the border box, and only what lies past it counts.
        double reach = f.ScrollableOverflow.Right;
        if (!_hits.IsScrollContainer(f.Index))
        {
            reach = ReachOf(f, horizontal: true, IsViewportElement(element, s));
        }

        double leftGutter = 0;
        if (_hits.IsScrollContainer(f.Index) && ScrollbarBits.Applies(in s.Values))
        {
            Box sb = f.Box;
            ScrollbarBits.PhysicalGuttersOf(_boxes, sb.Index, in sb.Values, out leftGutter, out double besideGutter, out _);
            if (sb.Values.WritingMode is WritingModeKind.VerticalRl or WritingModeKind.SidewaysRl)
            {
                // The content of a vertical right-to-left frame stands beside the right-hand scrollbar; the recorded overflow does not.
                reach -= besideGutter;
            }
        }

        double zoom = Z(s);
        if (!_hits.IsScrollContainer(f.Index))
        {
            // CSSOM View §6 and CSS Overflow 3 §2.2: the area reaches past the padding box only away from the scroll origin, so on a box
            // whose content starts at its right edge it is what lies past the left edge that makes it wider.
            // Only the writing mode and direction turn it: a reversed flex container that does not scroll keeps the usual side.
            ScrollRange.Origin(in s.Values, flexContainer: false, out bool flowsLeft, out _);
            if (flowsLeft)
            {
                double near = f.ScrollableOverflow.X < 0 ? f.ScrollableOverflow.X : ChildStart(f, 0, 0);
                int leftwards = client + Math.Max(0, Round((f.Border.Left - near) / zoom));
                if (TryColumnReach(f, horizontal: true, out double joined))
                {
                    // Measured from the block start, which is the right edge here.
                    leftwards = Math.Max(leftwards, Round((joined - f.Border.Right) / zoom));
                }

                return leftwards;
            }
        }

        int width = Math.Max(client, Round((reach - f.Border.Left - leftGutter) / zoom));
        if (!_hits.IsScrollContainer(f.Index) && TryColumnReach(f, horizontal: true, out double stitched))
        {
            width = Math.Max(width, Round((stitched - f.Border.Left) / zoom));
        }

        return width;
    }

    /// <summary><c>scrollHeight</c>: see <see cref="ScrollWidth(Node)"/>.</summary>
    /// <param name="element">The element.</param>
    public int ScrollHeight(Node element)
    {
        StyledNode s = StyledOf(element);
        Fragment f = FirstFragment(_styled.ScrollBox(s));
        if (f.IsNull || f.Box.Kind == BoxKind.Inline)
        {
            return 0;
        }

        if (IsQuirksViewportBody(element, s, f))
        {
            return ScrollHeight(_html!.Document.DocumentElement);
        }

        int client = ScrollingClient(element, s, f, horizontal: false);
        // CSSOM View §6: a replaced element has no scrolling box (the clip the user agent sheet gives svg is not one), so its area is its padding box.
        if (!IsRoot(s) && (f.Box.Kind == BoxKind.Replaced || s.Replaced == ReplacedKind.Svg))
        {
            return client;
        }

        if (TryFieldExtent(s, f, horizontal: false, out double text))
        {
            return Math.Max(client, Round(text / Z(s)));
        }

        if (!IsRoot(s) && s.Values.SkipsContents)
        {
            return client;
        }

        if (IsRoot(s))
        {
            return Math.Max(client, Round(_fragments.OverflowOf(0).Bottom + _fragments.BorderBoxOf(0).Y));
        }

        if (_hits.IsScrollContainer(f.Index))
        {
            ScrollRange.Origin(in f.Box.Values, f.Box.Context == FormattingContext.Flex, out _, out bool startsBottom);
            if (startsBottom)
            {
                return Math.Max(client, Round(client - ScrollRange.Of(_fragments, f.Index, in f.Box.Values).MinY / Z(s)));
            }
        }

        double reach = f.ScrollableOverflow.Bottom;
        if (!_hits.IsScrollContainer(f.Index))
        {
            reach = ReachOf(f, horizontal: false, IsViewportElement(element, s));
        }

        if (s.Values.WritingMode == WritingModeKind.SidewaysLr && _hits.IsScrollContainer(f.Index) && ScrollbarBits.Applies(in s.Values))
        {
            // The content stands above the bottom scrollbar; the recorded overflow does not.
            Box sb = f.Box;
            ScrollbarBits.PhysicalGuttersOf(_boxes, sb.Index, in sb.Values, out _, out _, out double bottomGutter);
            reach -= bottomGutter;
        }

        // HTML §15.5.14: a textarea scrolls its text, and an empty one still has the line its caret stands on.
        if (f.Box.Values.Control == Forms.ControlKind.TextArea)
        {
            double line = Forms.FormMetrics.UsedLineHeight(_styled.Styles.Fonts, in f.Box.Values);
            reach = Math.Max(reach, f.Border.Top + f.Padding.Vertical + line);
        }

        double zoom = Z(s);
        int height = Math.Max(client, Round((reach - f.Border.Top) / zoom));
        if (!_hits.IsScrollContainer(f.Index) && TryColumnReach(f, horizontal: false, out double stitched))
        {
            height = Math.Max(height, Round((stitched - f.Border.Top) / zoom));
        }

        return height;
    }

    // HTML §15.5.1: a single-line text field scrolls its text along the line inside its content box, so in that axis its scrolling area is
    // the text alone, without the padding, wherever alignment or direction put it.
    private static bool TryFieldExtent(StyledNode control, Fragment f, bool horizontal, out double extent)
    {
        extent = 0;
        Box box = f.Box;
        if (box.Values.Control is not (Forms.ControlKind.TextField or Forms.ControlKind.Password)
            || (box.Values.WritingMode is WritingModeKind.HorizontalTb) != horizontal)
        {
            return false;
        }

        // A placeholder is not part of the value and cannot be scrolled to.
        for (StyledNode c = control.FirstChild; !c.IsNull; c = c.NextSibling)
        {
            if (c.Kind == StyledNodeKind.Text)
            {
                if (c.Text.IsEmpty)
                {
                    return true;
                }

                break;
            }
        }

        double start = double.MaxValue, end = double.MinValue;
        TextSpan(f, 0, 0, horizontal, 0, ref start, ref end);
        extent = Math.Max(0, end - start);
        return true;
    }

    // A field's content is a line box holding its text, a few levels at most.
    private static void TextSpan(Fragment f, double ox, double oy, bool horizontal, int depth, ref double start, ref double end)
    {
        for (Fragment c = f.FirstChild; !c.IsNull; c = c.NextSibling)
        {
            Rect r = c.BorderBox;
            if (c.Kind == FragmentKind.Text)
            {
                start = Math.Min(start, horizontal ? ox + r.X : oy + r.Y);
                end = Math.Max(end, horizontal ? ox + r.Right : oy + r.Bottom);
            }
            else if (depth < 8)
            {
                TextSpan(c, ox + r.X, oy + r.Y, horizontal, depth + 1, ref start, ref end);
            }
        }
    }

    // How far the content of a box that does not scroll reaches. Measuring it reads the box's subtree, so the answer is kept until layout or
    // styles change.
    private double ReachOf(Fragment f, bool horizontal, bool viewportElement)
    {
        int key = (f.Index * 4) + (horizontal ? 2 : 0) + (viewportElement ? 1 : 0);
        if (_hits.TryGetReach(key, out double reach))
        {
            return reach;
        }

        reach = horizontal ? f.ScrollableOverflow.Right : f.ScrollableOverflow.Bottom;
        if (!viewportElement && TryReachWithoutEscaping(f, horizontal, out double contained))
        {
            reach = contained;
        }
        else if (reach <= (horizontal ? f.BorderBox.Width : f.BorderBox.Height))
        {
            reach = ChildReach(f, 0, 0, horizontal, 0);
        }

        _hits.KeepReach(key, reach);
        return reach;
    }

    // The far edge, in the box's own border-box space, of the border boxes of its box children (through line boxes). The stored overflow area
    // of a box that is not a scroll container starts from its border box, so a child that a negative margin pulls into the border would
    // otherwise vanish into it; CSS Overflow 3 §2.2 measures the area from the padding box.
    private static double ChildReach(Fragment f, double ox, double oy, bool horizontal, int depth)
    {
        double reach = 0;
        int seen = 0;
        for (Fragment c = f.FirstChild; !c.IsNull && seen++ < 100_000; c = c.NextSibling)
        {
            Rect r = c.BorderBox;
            if (c.Kind == FragmentKind.Line && depth < 2)
            {
                reach = Math.Max(reach, ChildReach(c, ox + r.X, oy + r.Y, horizontal, depth + 1));
            }
            else if (c.Kind == FragmentKind.Box && !IsPoint(c))
            {
                reach = Math.Max(reach, horizontal ? ox + r.Right : oy + r.Bottom);
            }
        }

        return reach;
    }

    // The left edge, in the box's own border-box space, of the border boxes of its box children (through line boxes): ChildReach's other side.
    private static double ChildStart(Fragment f, double ox, int depth)
    {
        double start = double.PositiveInfinity;
        int seen = 0;
        for (Fragment c = f.FirstChild; !c.IsNull && seen++ < 100_000; c = c.NextSibling)
        {
            Rect r = c.BorderBox;
            if (c.Kind == FragmentKind.Line && depth < 2)
            {
                start = Math.Min(start, ChildStart(c, ox + r.X, depth + 1));
            }
            else if (c.Kind == FragmentKind.Box && !IsPoint(c))
            {
                start = Math.Min(start, ox + r.X);
            }
        }

        return start;
    }

    // CSS Overflow 3 §2.2: a border box with no area does not extend the scrollable overflow. As browsers do, a box that is flat in one
    // direction only still reaches along the other.
    private static bool IsPoint(Fragment f) => f.BorderBox.Width <= 0 && f.BorderBox.Height <= 0;

    // CSS Overflow 3 §2.2: the scrollable overflow of a box holds the boxes it is in the containing block chain of. The stored area also
    // takes in the absolutely positioned descendants that are placed against a box further out, so where there are such boxes the reach is
    // measured without them. False when there are none.
    private static bool TryReachWithoutEscaping(Fragment f, bool horizontal, out double reach)
    {
        bool escaped = false;
        int seen = 0;
        reach = ContainedReach(f, f.Box, 0, 0, horizontal, 0, ref seen, ref escaped);
        return escaped;
    }

    private static double ContainedReach(Fragment f, Box element, double ox, double oy, bool horizontal, int depth, ref int seen, ref bool escaped)
    {
        double reach = 0;
        for (Fragment c = f.FirstChild; !c.IsNull && seen++ < 100_000; c = c.NextSibling)
        {
            bool box = c.Kind == FragmentKind.Box;
            if (!box && c.Kind != FragmentKind.Line)
            {
                continue;
            }

            if (box && c.Box.IsPositionedOutside(element))
            {
                escaped = true;
                continue;
            }

            Rect r = c.BorderBox;
            if (box)
            {
                reach = IsPoint(c) ? reach : Math.Max(reach, horizontal ? ox + r.Right : oy + r.Bottom);
                if ((horizontal ? c.Box.Values.OverflowX : c.Box.Values.OverflowY) != OverflowKind.Visible)
                {
                    continue;
                }
            }

            bool inner = false;
            double within = depth < 64 ? ContainedReach(c, element, ox + r.X, oy + r.Y, horizontal, depth + 1, ref seen, ref inner) : 0;
            escaped |= inner;
            Rect own = c.ScrollableOverflow;
            reach = Math.Max(reach, inner ? within : horizontal ? ox + r.X + own.Right : oy + r.Y + own.Bottom);
        }

        return reach;
    }

    /// <summary><c>scrollLeft</c>: the horizontal scroll offset of a scroll container, or of the viewport for the root element; 0 otherwise.</summary>
    /// <param name="element">The element.</param>
    public double ScrollLeft(Node element) => ScrollOffset(element).X;

    /// <summary><c>scrollTop</c>: the vertical scroll offset; see <see cref="ScrollLeft(Node)"/>.</summary>
    /// <param name="element">The element.</param>
    public double ScrollTop(Node element) => ScrollOffset(element).Y;

    private (double X, double Y) ScrollOffset(Node element)
    {
        StyledNode s = StyledOf(element);
        if (s.IsNull)
        {
            return default;
        }

        if (IsRoot(s))
        {
            ScrollRange r = _hits.ViewportRange;
            return (r.ClampX(_scroll.ViewportX), r.ClampY(_scroll.ViewportY));
        }

        s = _styled.ScrollBox(s);
        if (_owner is not null && !element.IsNull)
        {
            // A single-line field being edited scrolls its text inside itself (HTML §15.5.1); that offset is its scrollLeft.
            if (_owner.FieldScrollLeft(element) is { } editing)
            {
                return (editing / Z(s), 0);
            }
        }

        Box box = BoxOf(s);
        Fragment f = FirstFragment(s);
        if (f.IsNull)
        {
            return default;
        }

        if (!_hits.IsScrollContainer(f.Index))
        {
            return default;
        }

        (double x, double y) = _scroll.GetOffset(_fragments, box);
        double z = Z(s);
        return (x / z, y / z);
    }
}

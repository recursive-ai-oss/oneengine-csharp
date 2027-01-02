using System;
using System.Collections.Generic;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Css;

namespace OneRender.Tree;

/// <summary>
/// Where the page reads computed styles from: an immutable <see cref="DocumentStyles"/> view, or a <see cref="LiveDocumentStyles"/> that
/// moves in place when the interaction or form state changes. Both answer the same questions, so the incremental restyle does not care
/// which one the host page holds.
/// </summary>
internal readonly struct StyleSource
{
    private readonly DocumentStyles? _snapshot;
    private readonly LiveDocumentStyles? _live;

    public StyleSource(DocumentStyles snapshot)
    {
        _snapshot = snapshot;
        _live = null;
    }

    public StyleSource(LiveDocumentStyles live)
    {
        _snapshot = null;
        _live = live;
    }

    public static implicit operator StyleSource(DocumentStyles snapshot) => new(snapshot);

    public bool IsNull => _snapshot is null && _live is null;

    public Style.ColorSchemes PageSchemes => _live is not null ? _live.PageSchemes : _snapshot!.PageSchemes;

    public bool HasScopedCounterStyles => _live is not null ? _live.HasScopedCounterStyles : _snapshot!.HasScopedCounterStyles;

    public Document Document => _live is not null ? _live.Document : _snapshot!.Document;

    public bool HasInteractivePseudoElementRules => _live is not null ? _live.HasInteractivePseudoElementRules : _snapshot!.HasInteractivePseudoElementRules;

    /// <summary>The query container sizes the cascade was given.</summary>
    public ContainerSizes ContainerSizes => _live is not null ? _live.GetContext().ContainerSizes : _snapshot!.Context.ContainerSizes;

    public ComputedStyle? GetStartingStyle(Node element, PseudoElementKind? pseudo) =>
        _live is not null ? _live.GetStartingStyle(element, pseudo) : _snapshot!.GetStartingStyle(element, pseudo);

    /// <summary>
    /// The style of an element in the instance a use element makes of <paramref name="root"/> (SVG 2 section 5.6): selectors see the root as the
    /// top of a tree of its own, and it inherits from <paramref name="parent"/>.
    /// </summary>
    public ComputedStyle GetInstanceStyle(Node element, Node root, ComputedStyle parent, Node hover = default, Node active = default) =>
        _live is not null ? _live.GetInstanceStyle(element, root, parent, hover, active) : _snapshot!.GetInstanceStyle(element, root, parent, hover, active);

    /// <summary>The elements the pointer is over and presses.</summary>
    public (Node Hover, Node Active) Pointer => _live is not null ? (_live.Hover, _live.Active) : (_snapshot!.Context.Hover, _snapshot.Context.Active);

    public ComputedStyle GetRevertedStyle(Node element) =>
        _live is not null ? _live.GetRevertedStyle(element) : _snapshot!.GetRevertedStyle(element);

    public ComputedStyle GetStyle(Node element) => _live is not null ? _live.GetStyle(element) : _snapshot!.GetStyle(element);

    /// <summary>The style of an element when the caller supplies values for some custom properties (animation and transition origins).</summary>
    public ComputedStyle GetStyle(Node element, CustomPropertyOverrides overrides) =>
        _live is not null ? _live.GetStyle(element, overrides) : _snapshot!.GetStyle(element, overrides);

    /// <summary>The elements whose state pseudo-element rules may answer otherwise since the last change, when the cascade can name them.</summary>
    public bool TryGetPseudoElementReach(out ReadOnlySpan<int> elements)
    {
        elements = default;
        return _live is not null && _live.TryGetPseudoElementReach(out elements);
    }

    /// <summary>Whether any rule can give an element a <c>::scroll-button()</c> box.</summary>
    public bool MayHaveScrollButtons => _live is not null ? _live.MayHaveScrollButtons : _snapshot!.MayHaveScrollButtons;

    public ComputedStyle? GetPseudoStyle(Node element, PseudoElementKind kind) =>
        _live is not null ? _live.GetPseudoStyle(element, kind) : _snapshot!.GetPseudoStyle(element, kind);

    public ComputedStyle GetViewTransitionStyle(Node origin, ViewTransitionPseudoElement pseudo, ComputedStyle parent, string userAgent) =>
        _live is not null ? _live.GetViewTransitionStyle(origin, pseudo, parent, userAgent) : _snapshot!.GetViewTransitionStyle(origin, pseudo, parent, userAgent);

    public ResolvedKeyframes? ResolveKeyframes(ComputedStyle style, string name, int index) =>
        _live is not null ? _live.ResolveKeyframes(style, name, index) : _snapshot!.ResolveKeyframes(style, name, index);

    /// <summary>Whether a ::before or ::after of the element declares content, without computing its style.</summary>
    public bool HasGeneratedContent(Node element, PseudoElementKind kind) =>
        _live is not null ? _live.HasGeneratedContent(element, kind) : _snapshot!.HasGeneratedContent(element, kind);

    /// <summary>The style of one box of an element's custom scrollbar, or null when no rule styles it.</summary>
    public ComputedStyle? GetPseudoStyle(Node element, PseudoElementKind kind, ScrollbarState state) =>
        _live is not null ? _live.GetPseudoStyle(element, kind, state) : _snapshot!.GetPseudoStyle(element, kind, state);

    /// <summary>
    /// The style of the container's <c>::column::scroll-marker</c> as a marker before (-1), at (0) or after (1) the current one: the cascade has one
    /// style per container, so the variant of another relation is read from the same cascade with the container moved between the sets that match
    /// <c>:target-before</c>, <c>:target-current</c> and <c>:target-after</c>.
    /// </summary>
    public ComputedStyle? GetColumnMarkerStyle(Node container, int relation)
    {
        StyleContext context = _live is not null ? _live.GetContext() : _snapshot!.Context;
        bool same = true;
        IReadOnlyCollection<Node> With(IReadOnlyCollection<Node> set, bool member)
        {
            var nodes = new List<Node>();
            bool had = false;
            foreach (Node n in set)
            {
                if (n.Index == container.Index)
                {
                    had = true;
                }
                else
                {
                    nodes.Add(n);
                }
            }

            if (member)
            {
                nodes.Add(container);
            }

            same &= had == member;
            return nodes;
        }

        IReadOnlyCollection<Node> current = With(context.TargetCurrentSet, relation == 0);
        IReadOnlyCollection<Node> before = With(context.TargetBeforeSet, relation < 0);
        IReadOnlyCollection<Node> after = With(context.TargetAfterSet, relation > 0);
        return same
            ? GetPseudoStyle(container, PseudoElementKind.ColumnScrollMarker)
            : ToSnapshot().WithContext(context with { TargetCurrentSet = current, TargetBeforeSet = before, TargetAfterSet = after }).GetPseudoStyle(container, PseudoElementKind.ColumnScrollMarker);
    }

    /// <summary>The keyframes of each animation in the style's <c>animation-name</c> list (see OneHtml's <c>GetAnimationKeyframes</c>).</summary>
    public IReadOnlyList<ResolvedKeyframes?> GetAnimationKeyframes(ComputedStyle style) =>
        _live is not null ? _live.GetAnimationKeyframes(style) : _snapshot!.GetAnimationKeyframes(style);

    /// <summary>The style the element paints its colors with where the host's visited links match <c>:visited</c>; read only the visited color properties from it.</summary>
    public ComputedStyle GetVisitedStyle(Node element) => ToSnapshot().GetVisitedStyle(element);

    /// <summary>Whether the host has said this scroll button is disabled (CSS Overflow 5 section 3.4).</summary>
    public bool IsScrollButtonDisabled(Node element, PseudoElementKind kind)
    {
        if (IsNull)
        {
            return false;
        }

        StyleContext context = _live is not null ? _live.GetContext() : _snapshot!.Context;
        foreach ((Node n, PseudoElementKind k) in context.DisabledScrollButtons)
        {
            if (k == kind && n.Index == element.Index)
            {
                return true;
            }
        }

        return false;
    }

    // Read for the @property registrations, without making a snapshot.
    internal object Sheets => _live is not null ? _live.Sheets : _snapshot!.Sheets;

    internal object RegisteredProperties => _live is not null ? _live.RegisteredProperties : _snapshot!.Context.RegisteredProperties;

    /// <summary>An immutable view of the current state; allocates when the source is live.</summary>
    public DocumentStyles ToSnapshot() => _live is not null ? _live.ToSnapshot() : _snapshot!;
}

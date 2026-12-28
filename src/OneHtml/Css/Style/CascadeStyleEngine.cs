using System;
using System.Collections.Generic;
using System.Threading;
using OneRender.Style;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Mutation;

namespace RecursiveAI.OneEngine;

/// <summary>
/// The computed style of a document's nodes, by slot: <see cref="EnsureStyle"/> brings an element's style up to date and
/// records it in <see cref="NodeStore.Style"/>. Page thread only.
/// </summary>
/// <remarks>
/// It cascades a snapshot of the document and restyles the snapshot after a change, so a change of the DOM that is still
/// pending is committed (<see cref="MutableDocument.Commit"/>) by the first read that needs it. Reading a style that is
/// already current allocates nothing.
/// </remarks>
public sealed class CascadeStyleEngine : IStyleEngine, IStyleHolder, IDisposable
{
    private readonly MutableDocument _document;
    private readonly StyleContext _context;
    private readonly StyleSourceOptions? _options;
    // Reads a cascaded style as the declarations the computed values are made from.
    private readonly OneHtmlSource _source = new();

    // The computed values of each cascaded style, which elements with the same parent and rules share.
    private readonly Dictionary<OneHtml.Css.ComputedStyle, StyleId> _typed = new(ReferenceEqualityComparer.Instance);

    private readonly List<OneHtml.Css.ComputedStyle> _chain = [];

    // The generation of the styles a slot's style was taken from.
    private readonly NodeColumn<int> _current;
    private int _generation = 1;

    private WorkingSnapshot? _snapshot;
    private DocumentStyles? _styles;

    /// <summary>Creates the style engine of a document.</summary>
    /// <param name="document">The document.</param>
    /// <param name="context">The media environment and element states.</param>
    /// <param name="options">Where style sheets come from.</param>
    public CascadeStyleEngine(MutableDocument document, StyleContext? context = null, StyleSourceOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        _document = document;
        _context = context ?? new StyleContext();
        _options = options;
        document.Store.Styles.AddHolder(this);
        _current = document.Store.CreateColumn<int>();
    }

    /// <summary>The store whose <see cref="NodeStore.Style"/> this engine writes.</summary>
    public NodeStore Store => _document.Store;

    /// <inheritdoc/>
    public void Flush(int slot) => EnsureStyle(slot);

    /// <summary>
    /// The current style of an element, computing it and what it inherits from if needed. No style for a slot that is not an
    /// element of the document's tree.
    /// </summary>
    public StyleId EnsureStyle(int slot)
    {
        if (IsStale)
        {
            Update();
        }

        if (_current[slot] == _generation)
        {
            return Store.Style(slot);
        }

        Node node = NodeOf(slot);
        if (node.IsNull || !node.IsElement)
        {
            return default;
        }

        StyleId id = Typed(node);
        Store.SetStyle(slot, id);
        _current[slot] = _generation;
        return id;
    }

    /// <summary>
    /// The style of a pseudo-element of an element, or no style when nothing styles it. A <c>::before</c> or <c>::after</c>
    /// that generates no box has none either.
    /// </summary>
    /// <param name="slot">The originating element.</param>
    /// <param name="kind">The pseudo-element.</param>
    /// <param name="state">For a scrollbar part, the state of the box asked about.</param>
    /// <remarks>The id is good until the next change of the document's styles; a holder that keeps it adds a reference.</remarks>
    public StyleId GetPseudoStyle(int slot, PseudoElementKind kind, ScrollbarState state = ScrollbarState.None)
    {
        OneHtml.Css.ComputedStyle? style = PseudoCascade(slot, kind, state, out Node element);
        return style is null ? default : Convert(style, Typed(element));
    }

    /// <summary>
    /// Whether a declaration gave the property of an element (or of its pseudo-element) its value: what tells a
    /// value an author or the user-agent sheet set from an initial or inherited one.
    /// </summary>
    /// <param name="slot">The element.</param>
    /// <param name="propertyId">An id from <see cref="PropertyTable.IdOf"/>.</param>
    /// <param name="pseudo">The pseudo-element, or null for the element itself.</param>
    public bool IsDeclared(int slot, int propertyId, PseudoElementKind? pseudo = null)
    {
        if (pseudo is { } kind)
        {
            return PseudoCascade(slot, kind, ScrollbarState.None, out _)?.IsDeclared(propertyId) ?? false;
        }

        if (IsStale)
        {
            Update();
        }

        Node node = NodeOf(slot);
        return !node.IsNull && node.IsElement && _styles!.GetStyle(node).IsDeclared(propertyId);
    }

    /// <summary>Releases the styles the engine holds.</summary>
    public void Dispose()
    {
        Forget();
        _current.Dispose();
    }

    private bool IsStale => _styles is null || _document.HasPendingChanges || _snapshot!.Version != _document.Version;

    private OneHtml.Css.ComputedStyle? PseudoCascade(int slot, PseudoElementKind kind, ScrollbarState state, out Node element)
    {
        if (IsStale)
        {
            Update();
        }

        element = NodeOf(slot);
        if (element.IsNull || !element.IsElement)
        {
            return null;
        }

        if (kind is PseudoElementKind.Before or PseudoElementKind.After && !_styles!.HasGeneratedContent(element, kind))
        {
            return null;
        }

        return state == ScrollbarState.None ? _styles!.GetPseudoStyle(element, kind) : _styles!.GetPseudoStyle(element, kind, state);
    }

    private Node NodeOf(int slot) => _snapshot!.ToNode(_document.Make(slot));

    private void Update()
    {
        if (_document.HasPendingChanges)
        {
            _document.Commit();
        }

        WorkingSnapshot? from = _snapshot;
        if (_styles is not null && from!.Version == _document.Version)
        {
            return;
        }

        WorkingSnapshot to = _document.Snapshot();
        if (_styles is null)
        {
            _styles = DocumentStyles.Create(to.Document, _context, to.Source.CreateStyleSourceOptions(to, _options));
        }
        else
        {
            _styles = _styles.Restyle(_document.ChangesSince(from!), from!, to).Styles;
        }

        _snapshot = to;
        Forget();

        // No id is held here now but the nodes' own, so rows no node has any more can go.
        Store.Styles.ReclaimIfNeeded();
        SetEnvironment(to.Document);
    }

    private void Forget()
    {
        _generation++;
        _typed.Clear();
    }

    void IStyleHolder.MarkStyles(StyleTable table)
    {
        foreach (StyleId id in _typed.Values)
        {
            table.Mark(id.Index);
        }
    }

    // The viewport and preferences the computed values are made under. A change empties the table.
    private void SetEnvironment(Document tree)
    {
        StyleTable table = Store.Styles;
        table.SetViewport(_context.Media.Width, _context.Media.Height);
        table.PrefersDarkScheme = _context.Media.ColorScheme == PrefersColorScheme.Dark;
        table.ForcedColors = _context.Media.ForcedColors;
        table.DevicePixelRatio = _context.Media.DevicePixelRatio;
        table.QuirkyLengths = tree.Mode == QuirksMode.Quirks;
    }

    // Converts the element's style, converting first those it inherits from that are not yet. A loop: a page sets the depth.
    private StyleId Typed(Node element)
    {
        _chain.Clear();
        StyleId above = default;
        for (Node at = element; !at.IsNull && at.IsElement; at = ParentOf(at))
        {
            OneHtml.Css.ComputedStyle style = _styles!.GetStyle(at);
            if (_typed.TryGetValue(style, out above))
            {
                break;
            }

            _chain.Add(style);
        }

        for (int i = _chain.Count - 1; i >= 0; i--)
        {
            above = Convert(_chain[i], above);
        }

        return above;
    }

    // The element whose style an element inherits from: its flat-tree parent, or its parent where it is not in the flat tree.
    private static Node ParentOf(Node element) => element.FlatParent is { IsNull: false } flat ? flat : element.Parent;

    private StyleId Convert(OneHtml.Css.ComputedStyle style, StyleId parent)
    {
        if (_typed.TryGetValue(style, out StyleId held))
        {
            return held;
        }

        StyleTable table = Store.Styles;
        if (!table.TryGetCached(style, 0, parent, out StyleId id))
        {
            _source.Reset(style);
            id = table.Compute(style, 0, _source, parent, !parent.IsNone, parent.IsNone);
        }
        else if (parent.IsNone)
        {
            table.NoteRoot(id);
        }

        _typed.Add(style, id);
        return id;
    }
}

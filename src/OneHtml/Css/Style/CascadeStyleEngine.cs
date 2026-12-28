using System;
using System.Collections.Generic;
using System.Threading;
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
public sealed partial class CascadeStyleEngine : IStyleEngine, IDisposable
{
    private readonly MutableDocument _document;
    private readonly StyleContext _context;
    private readonly StyleSourceOptions? _options;
    private readonly StyleBuilder _builder = new();

    // One typed style for each cascaded style, which elements with the same parent and rules share. Holds a reference on each.
    private readonly Dictionary<OneHtml.Css.ComputedStyle, StyleId> _typed = new(ReferenceEqualityComparer.Instance);

    private readonly List<OneHtml.Css.ComputedStyle> _chain = [];

    // The generation of the styles a slot's style was taken from.
    private readonly NodeColumn<int> _current;
    private int _generation = 1;

    private WorkingSnapshot? _snapshot;
    private DocumentStyles? _styles;
    private StyleEnvironment _environment;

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
        _environment = new StyleEnvironment();
        _current = document.Store.CreateColumn<int>();
        document.Store.StyleEngine = this;
    }

    /// <summary>The store whose <see cref="NodeStore.Style"/> this engine writes.</summary>
    public NodeStore Store => _document.Store;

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
        SyncPseudo(slot, node, id, mark: false);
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
        return !node.IsNull && node.IsElement && StyleOf(node).IsDeclared(propertyId);
    }

    /// <summary>Releases the styles the engine holds.</summary>
    public void Dispose()
    {
        Forget();
        _current.Dispose();
        if (ReferenceEquals(Store.StyleEngine, this))
        {
            Store.StyleEngine = null;
        }
    }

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

        return PseudoStyleOf(element, kind, state);
    }

    // The cascade's answers, from the live view once an element has had a state.
    private OneHtml.Css.ComputedStyle StyleOf(Node element) => _live?.GetStyle(element) ?? _styles!.GetStyle(element);

    private OneHtml.Css.ComputedStyle? PseudoStyleOf(Node element, PseudoElementKind kind, ScrollbarState state)
    {
        if (kind is PseudoElementKind.Before or PseudoElementKind.After && !(_live?.HasGeneratedContent(element, kind) ?? _styles!.HasGeneratedContent(element, kind)))
        {
            return null;
        }

        if (state == ScrollbarState.None)
        {
            return _live is not null ? _live.GetPseudoStyle(element, kind) : _styles!.GetPseudoStyle(element, kind);
        }

        return _live is not null ? _live.GetPseudoStyle(element, kind, state) : _styles!.GetPseudoStyle(element, kind, state);
    }

    private Node NodeOf(int slot) => _snapshot!.ToNode(_document.Make(slot));

    // A restyle may have replaced any style, and a root font or viewport change alters what the typed values resolve to.
    private void Forget()
    {
        _generation++;
        foreach (StyleId id in _typed.Values)
        {
            Store.Styles.Release(id);
        }

        _typed.Clear();
        SetEnvironment();
    }

    private void SetEnvironment()
    {
        if (_styles is not null)
        {
            _environment = new StyleEnvironment { Lengths = _styles.Engine.BaseLength };
        }
    }

    private void ReleaseTyped()
    {
        foreach (StyleId id in _typed.Values)
        {
            Store.Styles.Release(id);
        }

        _typed.Clear();
    }

    // Converts the element's style, converting first those it inherits from that are not yet. A loop: a page sets the depth.
    private StyleId Typed(Node element)
    {
        _chain.Clear();
        StyleId above = default;
        for (Node at = element; !at.IsNull && at.IsElement; at = ParentOf(at))
        {
            // An element above whose style is current gives it: converting stops there.
            int slot = at.Equals(element) ? -1 : _snapshot!.ToMutable(at).Slot;
            if (slot >= 0 && _current[slot] == _generation && !Store.Style(slot).IsNone)
            {
                above = Store.Style(slot);
                break;
            }

            OneHtml.Css.ComputedStyle style = StyleOf(at);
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

        _builder.Start(parent.IsNone ? ComputedStyle.Initial : Store.Styles[parent], parent.IsNone, _environment);
        foreach (StyleProperty property in StyleProperties.All)
        {
            if (style.IsDeclared(property.Id) && style.GetValue(property.Id) is { } value)
            {
                _builder.Declare(value);
            }
        }

        StyleId id = Store.Styles.Intern(_builder.Build());
        Store.Styles.AddRef(id);
        _typed.Add(style, id);
        return id;
    }
}

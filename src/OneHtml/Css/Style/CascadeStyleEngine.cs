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
/// It matches and cascades over the store itself, pending changes included, and computes what a read needs: an element and
/// those it inherits from. After a change it computes again the elements the change record names and those the rules derive
/// from them. Reading a style that is current allocates nothing.
/// </remarks>
public sealed partial class CascadeStyleEngine : IStyleEngine, IStyleHolder, IDisposable
{
    private readonly MutableDocument _document;
    private StyleContext _context;
    private readonly StyleSourceOptions? _options;
    // Reads a cascaded style as the declarations the computed values are made from.
    private readonly OneHtmlSource _source = new();

    // The computed values of each cascaded style, which elements with the same parent and rules share.
    // The parent is part of the key only where there are query container sizes: they are not in the cascaded style, so equal
    // styles under containers of different sizes convert differently.
    private readonly Dictionary<(OneHtml.Css.ComputedStyle Style, StyleId Parent), StyleId> _typed = [];
    private readonly Dictionary<(StyleId Plain, double Width, double Height), StyleId> _containers = [];

    private readonly List<(Node Element, OneHtml.Css.ComputedStyle Style)> _chain = [];

    // Non-zero while the slot's style is current.
    private readonly NodeColumn<int> _current;
    private int _generation = 1;

    private readonly Atom _style, _link, _base;
    // What the computed values were last made under: the root's units, and the table's own generation (a new one empties it).
    private ComputeEnvironment _root;
    private long _tableGeneration;

    // Where the change record and the tree stood when the styles were last dropped.
    private long _cursor;
    private long _treeVersion;

    // The style, link and base elements the rules were gathered from.
    private readonly List<NodeId> _sources = [];

    private Document? _tree;
    private DocumentStyles? _styles;

    /// <summary>Creates the style engine of a document.</summary>
    /// <param name="document">The document.</param>
    /// <param name="context">The media environment and element states.</param>
    /// <param name="options">Where style sheets come from.</param>
    public CascadeStyleEngine(MutableDocument document, StyleContext? context = null, StyleSourceOptions? options = null)
        : this(document, context, options, ownsStore: true)
    {
    }

    // Only the engine that owns the store's styles writes them and is told to keep them.
    private CascadeStyleEngine(MutableDocument document, StyleContext? context, StyleSourceOptions? options, bool ownsStore)
    {
        ArgumentNullException.ThrowIfNull(document);
        _document = document;
        _context = context ?? new StyleContext();
        _options = options;
        _current = document.Store.CreateColumn<int>();
        _style = document.Store.Atoms.Intern("style");
        _link = document.Store.Atoms.Intern("link");
        _base = document.Store.Atoms.Intern("base");
        _cascaded = document.Store.CreateColumn<OneHtml.Css.ComputedStyle?>();
        _kept = document.Store.CreateColumn<int>();
        if (ownsStore)
        {
            document.Store.Styles.AddHolder(this);
            document.Store.StyleEngine = this;
        }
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
        if (node.IsNull)
        {
            return default;
        }

        Cascaded(node);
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
    /// <remarks>The id is good until the next change of the document's styles; a holder that keeps it marks it when the table asks.</remarks>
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
        return !node.IsNull && Cascaded(node).IsDeclared(propertyId);
    }

    /// <summary>Releases the styles the engine holds.</summary>
    public void Dispose()
    {
        ForgetTyped();
        _current.Dispose();
        _cascaded.Dispose();
        _kept.Dispose();
        if (ReferenceEquals(Store.StyleEngine, this))
        {
            Store.StyleEngine = null;
        }
    }

    private bool IsStale => _styles is null || Store.Changes.Version != _cursor || _document.TreeVersion != _treeVersion || _resized.Count > 0 || _hostChanged;

    private OneHtml.Css.ComputedStyle? PseudoCascade(int slot, PseudoElementKind kind, ScrollbarState state, out Node element)
    {
        if (IsStale)
        {
            Update();
        }

        element = NodeOf(slot);
        if (element.IsNull)
        {
            return null;
        }

        Cascaded(element);
        return PseudoStyleOf(element, kind, state);
    }

    private OneHtml.Css.ComputedStyle? PseudoStyleOf(Node element, PseudoElementKind kind, ScrollbarState state)
    {
        if (_live is not null)
        {
            if (kind is PseudoElementKind.Before or PseudoElementKind.After && !_live.HasGeneratedContent(element, kind))
            {
                return null;
            }

            return state == ScrollbarState.None ? _live.GetPseudoStyle(element, kind) : _live.GetPseudoStyle(element, kind, state);
        }

        if (kind is PseudoElementKind.Before or PseudoElementKind.After && !_styles!.HasGeneratedContent(element, kind))
        {
            return null;
        }

        return state == ScrollbarState.None ? _styles!.GetPseudoStyle(element, kind) : _styles!.GetPseudoStyle(element, kind, state);
    }

    // The element in the tree at a slot; the null node for anything else.
    private Node NodeOf(int slot)
    {
        if (!Store.IsElement(slot) || !_document.IsConnectedSlot(slot))
        {
            return default;
        }

        int index = _indexOfSlot is null ? slot : slot < _indexOfSlot.Length ? _indexOfSlot[slot] : -1;
        return index < 0 ? default : _tree!.GetNode(index);
    }

    /// <summary>For a host that edited the rules of an adopted or element sheet in place: they are gathered again.</summary>
    public void SheetsChanged() => Store.NoteSheets(0);

    private bool IsSource(int slot) => Store.IsElement(slot) && Store.Name(slot) is Atom name && (name == _style || name == _link || name == _base);

    private bool HasSource(int slot)
    {
        for (int at = slot; at >= 0; at = Next(at, slot))
        {
            if (IsSource(at))
            {
                return true;
            }
        }

        return false;
    }

    // The next node of a subtree in tree order, or -1.
    private int Next(int at, int root)
    {
        if (Store.FirstChild(at) is >= 0 and int child)
        {
            return child;
        }

        for (; at != root && at >= 0; at = Store.Parent(at))
        {
            if (Store.NextSibling(at) is >= 0 and int next)
            {
                return next;
            }
        }

        return -1;
    }

    private void FindSources()
    {
        _sources.Clear();
        var trees = new Stack<int>();
        trees.Push(0);
        while (trees.TryPop(out int root))
        {
            for (int at = root; at >= 0; at = Next(at, root))
            {
                if (!Store.IsElement(at))
                {
                    continue;
                }

                if (IsSource(at))
                {
                    _sources.Add(Store.IdOf(at));
                }

                if (Store.ShadowRoot(at) is >= 0 and int shadow)
                {
                    trees.Push(shadow);
                }
            }
        }
    }

    private void ForgetTyped()
    {
        _typed.Clear();
        _containers.Clear();
    }

    void IStyleHolder.MarkStyles(StyleTable table)
    {
        foreach (StyleId id in _typed.Values)
        {
            table.Mark(id.Index);
        }

        foreach (StyleId id in _containers.Values)
        {
            table.Mark(id.Index);
        }
    }

    // Converts the element's style, converting first those it inherits from that are not yet. A loop: a page sets the depth.
    private StyleId Typed(Node element)
    {
        // Styles of dropped states pile up in the map: past a point they cost more than converting again.
        if (_typed.Count > 4096 + (Store.Count * 2))
        {
            ForgetTyped();
        }

        _chain.Clear();
        StyleId above = default;
        // Only the document element is computed as the root. One outside the flat tree has no parent style and is not one.
        bool root = false;
        for (Node at = element; !at.IsNull && at.IsElement; at = ParentOf(at))
        {
            OneHtml.Css.ComputedStyle style = _live?.GetStyle(at) ?? _styles!.GetStyle(at);
            if (_sizes.Count == 0 && _typed.TryGetValue((style, default), out above))
            {
                break;
            }

            _chain.Add((at, style));
            root = at == _tree!.DocumentElement;
        }

        for (int i = _chain.Count - 1; i >= 0; i--)
        {
            above = WithOwnContainer(Convert(_chain[i].Style, above, root && i == _chain.Count - 1), _chain[i].Element);
        }

        return above;
    }

    // The element whose style an element inherits from, as the cascade has it: its flat-tree parent. Where there are shadow
    // trees, one outside the flat tree inherits from none.
    private Node ParentOf(Node element) => _tree!.Shadow.HasRoots ? element.FlatParent : element.Parent;

    private StyleId Convert(OneHtml.Css.ComputedStyle style, StyleId parent, bool isRoot = false)
    {
        (OneHtml.Css.ComputedStyle, StyleId) key = (style, _sizes.Count == 0 ? default : parent);
        if (_typed.TryGetValue(key, out StyleId held))
        {
            return held;
        }

        _source.Reset(style);
        StyleId id = Store.Styles.Compute(style, 0, _source, parent, !parent.IsNone, isRoot);
        _typed.Add(key, id);
        return id;
    }

    // CSS Containment 3 section 4.1: what the descendants of a query container resolve cq units against is the content box the
    // host measured for it. The cascaded style does not carry that, so it is put on the container's computed style.
    private StyleId WithOwnContainer(StyleId id, Node element)
    {
        if (_sizes.Count == 0 || !_sizes.TryGetValue(Store.IdOf(element.Index), out ContainerSize size) || !Store.Styles[id].IsQueryContainer)
        {
            return id;
        }

        ComputedValues values = Store.Styles[id];
        bool both = values.Ext.ContainerType == 2;
        bool horizontal = values.WritingMode == WritingModeKind.HorizontalTb;
        (double width, double height) = (both || horizontal ? size.Width : -1, both || !horizontal ? size.Height : -1);
        if (!_containers.TryGetValue((id, width, height), out StyleId held))
        {
            values.OwnContainerW = width;
            values.OwnContainerH = height;
            held = Store.Styles.Derive(id, in values);
            _containers.Add((id, width, height), held);
        }

        return held;
    }
}

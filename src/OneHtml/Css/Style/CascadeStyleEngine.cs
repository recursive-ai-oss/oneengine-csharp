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
/// those it inherits from. After a change every style is computed again when next read; elements whose parent style and rules
/// are those of an element cascaded before share its style. Reading a style that is current allocates nothing.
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

    private readonly Atom _style, _link, _base;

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
    {
        ArgumentNullException.ThrowIfNull(document);
        _document = document;
        _context = context ?? new StyleContext();
        _options = options;
        document.Store.Styles.AddHolder(this);
        _current = document.Store.CreateColumn<int>();
        _style = document.Store.Atoms.Intern("style");
        _link = document.Store.Atoms.Intern("link");
        _base = document.Store.Atoms.Intern("base");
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
        if (node.IsNull)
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
        return !node.IsNull && _styles!.GetStyle(node).IsDeclared(propertyId);
    }

    /// <summary>Releases the styles the engine holds.</summary>
    public void Dispose()
    {
        _typed.Clear();
        _current.Dispose();
    }

    private bool IsStale => _styles is null || Store.Changes.Version != _cursor || _document.TreeVersion != _treeVersion;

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

        if (kind is PseudoElementKind.Before or PseudoElementKind.After && !_styles!.HasGeneratedContent(element, kind))
        {
            return null;
        }

        return state == ScrollbarState.None ? _styles!.GetPseudoStyle(element, kind) : _styles!.GetPseudoStyle(element, kind, state);
    }

    // The element in the tree at a slot; the null node for anything else.
    private Node NodeOf(int slot) => Store.IsElement(slot) && _document.IsConnectedSlot(slot) ? _tree!.GetNode(slot) : default;

    /// <summary>For a host that edited the rules of an adopted or element sheet in place: they are gathered again.</summary>
    public void SheetsChanged() => Store.NoteSheets(0);

    private void Update()
    {
        bool gather = ReadRecord() || _styles is null;
        DocumentStyles? earlier = _styles;
        Document tree = _document.CascadeDocument();
        StyleContext context = _document.CascadeContext(tree, _context);
        OneHtml.Css.ComputedStyle? root = null;
        if (!gather && !_tree!.DocumentElement.IsNull && tree.DocumentElement.Index == _tree.DocumentElement.Index)
        {
            root = earlier!.GetStyle(_tree.DocumentElement);
        }

        _tree = tree;
        _styles = gather
            ? DocumentStyles.Gathered(tree, context, _document.CascadeSourceOptions(tree, _options ?? new StyleSourceOptions()), earlier)
            : earlier!.Over(tree, context);
        _styles.SetCustomElementProbe(_document.CascadeProbe);
        if (gather)
        {
            FindSources();
            _typed.Clear();
        }

        _generation++;
        _cursor = Store.StyleCursor = Store.Changes.Version;
        _treeVersion = _document.TreeVersion;

        // No id is held here now but the nodes' own, so rows no node has any more can go.
        Store.Styles.ReclaimIfNeeded();
        SetEnvironment(tree);
        SetRoot(root);
    }

    // Whether what happened since the last read can have changed the rules.
    private bool ReadRecord()
    {
        bool gather = false, moved = false;
        while (true)
        {
            ChangeRead read = Store.Changes.Read(ref _cursor, out Change change);
            if (read == ChangeRead.End)
            {
                break;
            }

            if (read == ChangeRead.Lost)
            {
                return true;
            }

            switch (change.Kind)
            {
                case ChangeKind.Sheets or ChangeKind.Environment:
                    gather = true;
                    break;
                // The parent too: replacing a style element's text takes a node out and puts one in.
                case ChangeKind.Inserted:
                    moved = true;
                    gather = gather || IsGathered(change.Parent) || (Store.IsAlive(change.Node) && HasSource(change.Node.Slot));
                    break;
                case ChangeKind.Removed:
                    moved = true;
                    gather = gather || IsGathered(change.Parent);
                    break;
                case ChangeKind.Attribute:
                    gather = gather || _sources.Contains(change.Node);
                    break;
                case ChangeKind.Text:
                    gather = gather || (Store.IsAlive(change.Node) && IsGathered(Store.Parent(change.Node.Slot)));
                    break;
                default:
                    break;
            }
        }

        if (gather || _styles is null)
        {
            return true;
        }

        // Trees of shadow roots are named by the rules, so a change of shape gathers them again. So does the loss of a source.
        if (moved && (_tree!.Shadow.HasRoots || _document.HasShadowRoots))
        {
            return true;
        }

        foreach (NodeId source in _sources)
        {
            if (moved && (!Store.IsAlive(source) || !_document.IsConnectedSlot(source.Slot)))
            {
                return true;
            }
        }

        return false;
    }

    private bool IsGathered(int slot) => slot >= 0 && _sources.Contains(Store.IdOf(slot));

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

    // The root's values decide what rem and the other root units mean, so they are made first.
    private void SetRoot(OneHtml.Css.ComputedStyle? earlier)
    {
        Node root = _tree!.DocumentElement;
        if (!root.IsNull)
        {
            _styles!.Keep(root.Index, earlier);
            Typed(root);
        }
    }

    void IStyleHolder.MarkStyles(StyleTable table)
    {
        foreach (StyleId id in _typed.Values)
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
            _typed.Clear();
        }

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

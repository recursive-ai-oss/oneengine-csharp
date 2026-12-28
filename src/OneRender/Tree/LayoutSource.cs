using System.Runtime.CompilerServices;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Selectors;

namespace OneRender.Tree;

/// <summary>The reads of the tree that box building makes, by node slot. -1 is no node.</summary>
internal interface ILayoutSource
{
    NodeKind Kind(int slot);

    ElementNamespace Namespace(int slot);

    string LocalName(int slot);

    string QualifiedName(int slot);

    int Parent(int slot);

    int FirstChild(int slot);

    int NextSibling(int slot);

    int FlatParent(int slot);

    int FlatFirstChild(int slot);

    int FlatNextSibling(int slot);

    int ShadowRoot(int slot);

    bool IsSlotElement(int slot);

    ReadOnlySpan<char> Text(int slot);

    string? TextContent(int slot);

    string? GetAttribute(int slot, string name);

    AttributeList Attributes(int slot);

    /// <summary>The node as the parts that have not moved to slots take it: the cascade, selectors, forms and serialization.</summary>
    Node Dom(int slot);
}

/// <summary>A node of a <see cref="ILayoutSource"/>.</summary>
internal readonly struct LayoutNode : IEquatable<LayoutNode>
{
    private readonly ILayoutSource? _source;

    public LayoutNode(ILayoutSource source, int slot)
    {
        _source = slot < 0 ? null : source;
        Index = slot < 0 ? -1 : slot;
    }

    /// <summary>The node's slot.</summary>
    public int Index { get; }

    public bool IsNull => _source is null;

    public Node Dom => _source is null ? default : _source.Dom(Index);

    public NodeKind Kind => _source is null ? default : _source.Kind(Index);

    public bool IsElement => _source is not null && _source.Kind(Index) == NodeKind.Element;

    public ElementNamespace Namespace => _source is null ? default : _source.Namespace(Index);

    public string LocalName => _source is null ? string.Empty : _source.LocalName(Index);

    public string QualifiedName => _source is null ? string.Empty : _source.QualifiedName(Index);

    public LayoutNode Parent => At(_source?.Parent(Index));

    public LayoutNode FirstChild => At(_source?.FirstChild(Index));

    public LayoutNode NextSibling => At(_source?.NextSibling(Index));

    public LayoutNode FlatParent => At(_source?.FlatParent(Index));

    public LayoutNode FlatFirstChild => At(_source?.FlatFirstChild(Index));

    public LayoutNode FlatNextSibling => At(_source?.FlatNextSibling(Index));

    public LayoutNode ShadowRoot => At(_source?.ShadowRoot(Index));

    public bool IsShadowHost => !ShadowRoot.IsNull;

    public bool IsSlot => _source is not null && _source.IsSlotElement(Index);

    /// <summary>The data of a text node.</summary>
    public ReadOnlySpan<char> Data => _source is null ? default : _source.Text(Index);

    public string? TextContent => _source?.TextContent(Index);

    public string? GetAttribute(string name) => _source?.GetAttribute(Index, name);

    public bool HasAttribute(string name) => GetAttribute(name) is not null;

    public AttributeList Attributes => _source is null ? default : _source.Attributes(Index);

    // Not yet reads by slot: they go to the document until selectors, language and id lookup are the store's.
    public bool Matches(SelectorList selectors) => Dom.Matches(selectors);

    public bool Matches(string selectors) => Dom.Matches(selectors);

    public string Language => Dom.Language;

    public LayoutNode ContainingShadowRoot => Dom.ContainingShadowRoot;

    public Document? Document => Dom.Document;

    public LayoutNode GetElementById(string id) => Dom.GetElementById(id);

    public bool Equals(LayoutNode other) => Index == other.Index && ReferenceEquals(_source, other._source);

    public override bool Equals(object? obj) => obj is LayoutNode other && Equals(other);

    public override int GetHashCode() => Index;

    public static bool operator ==(LayoutNode left, LayoutNode right) => left.Equals(right);

    public static bool operator !=(LayoutNode left, LayoutNode right) => !left.Equals(right);

    public static implicit operator LayoutNode(Node node) => SnapshotSource.Of(node);

    public static implicit operator Node(LayoutNode node) => node.Dom;

    private LayoutNode At(int? slot) => slot is int s && s >= 0 ? new LayoutNode(_source!, s) : default;
}

/// <summary>The tree of a OneHtml document; the slot is the node's index.</summary>
internal sealed class SnapshotSource : ILayoutSource
{
    private static readonly ConditionalWeakTable<Document, SnapshotSource> Sources = [];
    private static SnapshotSource? s_last;
    private readonly Document _document;

    private SnapshotSource(Document document) => _document = document;

    public static LayoutNode Of(Node node)
    {
        if (node.IsNull)
        {
            return default;
        }

        Document document = node.Document!;
        SnapshotSource? source = Volatile.Read(ref s_last);
        if (source is null || !ReferenceEquals(source._document, document))
        {
            source = Sources.GetValue(document, static d => new SnapshotSource(d));
            Volatile.Write(ref s_last, source);
        }

        return new LayoutNode(source, node.Index);
    }

    public Node Dom(int slot) => _document.GetNode(slot);

    public NodeKind Kind(int slot) => Dom(slot).Kind;

    public ElementNamespace Namespace(int slot) => Dom(slot).Namespace;

    public string LocalName(int slot) => Dom(slot).LocalName;

    public string QualifiedName(int slot) => Dom(slot).QualifiedName;

    public int Parent(int slot) => Index(Dom(slot).Parent);

    public int FirstChild(int slot) => Index(Dom(slot).FirstChild);

    public int NextSibling(int slot) => Index(Dom(slot).NextSibling);

    public int FlatParent(int slot) => Index(Dom(slot).FlatParent);

    public int FlatFirstChild(int slot) => Index(Dom(slot).FlatFirstChild);

    public int FlatNextSibling(int slot) => Index(Dom(slot).FlatNextSibling);

    public int ShadowRoot(int slot) => Index(Dom(slot).ShadowRoot);

    public bool IsSlotElement(int slot) => Dom(slot).IsSlot;

    public ReadOnlySpan<char> Text(int slot) => Dom(slot).Data;

    public string? TextContent(int slot) => Dom(slot).TextContent;

    public string? GetAttribute(int slot, string name) => Dom(slot).GetAttribute(name);

    public AttributeList Attributes(int slot) => Dom(slot).Attributes;

    private static int Index(Node node) => node.IsNull ? -1 : node.Index;
}

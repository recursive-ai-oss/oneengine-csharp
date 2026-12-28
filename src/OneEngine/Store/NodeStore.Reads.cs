using System;

namespace RecursiveAI.OneEngine;

/// <summary>The pseudo-elements that have slots.</summary>
public enum PseudoKind : byte
{
    /// <summary>::before</summary>
    Before,

    /// <summary>::after</summary>
    After,

    /// <summary>::marker</summary>
    Marker,
}

/// <summary>One attribute. The value is good until the next mutation.</summary>
public readonly ref struct AttributeRead
{
    /// <summary>Creates an attribute.</summary>
    public AttributeRead(Atom name, byte ns, ReadOnlySpan<char> value) 
    {
        Name = name;
        Namespace = ns;
        Value = value;
    }

    /// <summary>The name.</summary>
    public Atom Name { get; }

    /// <summary>The namespace, with the values of <c>OneHtml.Dom.AttributeNamespace</c>.</summary>
    public byte Namespace { get; }

    /// <summary>The value.</summary>
    public ReadOnlySpan<char> Value { get; }
}

/// <summary>The children of a node in the flat tree, in order, for <c>foreach</c>. Good until the next mutation.</summary>
public struct FlatChildEnumerator
{
    internal FlatChildEnumerator(NodeStore store, int parent) => (Store, Parent, Current) = (store, parent, -1);

    private NodeStore Store { get; }

    private int Parent { get; }

    /// <summary>The child's slot.</summary>
    public int Current { get; private set; }

    /// <summary>Returns this enumerator.</summary>
    public readonly FlatChildEnumerator GetEnumerator() => this;

    /// <summary>Moves to the next child.</summary>
    public bool MoveNext() => throw new NotImplementedException($"Flat children of slot {Parent} of {Store.SlotCapacity}.");
}

public sealed partial class NodeStore
{
    /// <summary>True for an element.</summary>
    public bool IsElement(int slot) => _kind[slot] == 3;

    /// <summary>The data of a text, comment or processing-instruction node. Good until the next mutation.</summary>
    public ReadOnlySpan<char> Text(int slot) => throw new NotImplementedException();

    /// <summary>The value of an element's attribute in no namespace. Good until the next mutation.</summary>
    public bool TryGetAttribute(int slot, Atom name, out ReadOnlySpan<char> value) => throw new NotImplementedException();

    /// <summary>The number of attributes of an element.</summary>
    public int AttributeCount(int slot) => throw new NotImplementedException();

    /// <summary>An element's attribute by position.</summary>
    public AttributeRead AttributeAt(int slot, int index) => throw new NotImplementedException();

    /// <summary>The shadow root of an element, or -1.</summary>
    public int ShadowRoot(int slot) => throw new NotImplementedException();

    /// <summary>The flat-tree children: shadow tree for a host, assigned nodes for a slot element.</summary>
    public FlatChildEnumerator FlatChildren(int slot) => new(this, slot);

    /// <summary>The slot of an element's pseudo-element, or -1.</summary>
    public int PseudoElement(int slot, PseudoKind kind) => throw new NotImplementedException();
}

using System;

namespace RecursiveAI.OneEngine;

/// <summary>The pseudo-elements that can have a slot. The values are those of OneHtml's <c>PseudoElementKind</c>.</summary>
public enum PseudoKind : byte
{
    /// <summary><c>::before</c>.</summary>
    Before = 0,

    /// <summary><c>::after</c>.</summary>
    After = 1,

    /// <summary><c>::marker</c>.</summary>
    Marker = 2,

    /// <summary><c>::placeholder</c>.</summary>
    Placeholder = 4,

    /// <summary><c>::slider-thumb</c>.</summary>
    SliderThumb = 5,

    /// <summary><c>::slider-track</c>.</summary>
    SliderTrack = 6,

    /// <summary><c>::slider-fill</c>.</summary>
    SliderFill = 7,

    /// <summary><c>::first-line</c>.</summary>
    FirstLine = 8,

    /// <summary><c>::first-letter</c>.</summary>
    FirstLetter = 9,

    /// <summary><c>::scroll-marker-group</c>.</summary>
    ScrollMarkerGroup = 10,

    /// <summary><c>::file-selector-button</c>.</summary>
    FileSelectorButton = 13,

    /// <summary><c>::scroll-button(up)</c>.</summary>
    ScrollButtonUp = 14,

    /// <summary><c>::scroll-button(down)</c>.</summary>
    ScrollButtonDown = 15,

    /// <summary><c>::scroll-button(left)</c>.</summary>
    ScrollButtonLeft = 16,

    /// <summary><c>::scroll-button(right)</c>.</summary>
    ScrollButtonRight = 17,

    /// <summary><c>::scroll-button(block-start)</c>.</summary>
    ScrollButtonBlockStart = 18,

    /// <summary><c>::scroll-button(block-end)</c>.</summary>
    ScrollButtonBlockEnd = 19,

    /// <summary><c>::scroll-button(inline-start)</c>.</summary>
    ScrollButtonInlineStart = 20,

    /// <summary><c>::scroll-button(inline-end)</c>.</summary>
    ScrollButtonInlineEnd = 21,

    /// <summary><c>::scroll-button(prev)</c>.</summary>
    ScrollButtonPrev = 22,

    /// <summary><c>::scroll-button(next)</c>.</summary>
    ScrollButtonNext = 23,

    /// <summary><c>::details-content</c>.</summary>
    DetailsContent = 24,

    /// <summary><c>::backdrop</c>.</summary>
    Backdrop = 25,

    /// <summary><c>::before::marker</c>.</summary>
    BeforeMarker = 26,

    /// <summary><c>::after::marker</c>.</summary>
    AfterMarker = 27,

    /// <summary><c>::scroll-marker</c>.</summary>
    ScrollMarker = 28,

    /// <summary><c>::column</c>.</summary>
    Column = 29,

    /// <summary><c>::column::scroll-marker</c>.</summary>
    ColumnScrollMarker = 30,

    /// <summary><c>::column::scroll-marker-group</c>.</summary>
    ColumnScrollMarkerGroup = 31,

    /// <summary><c>::-webkit-scrollbar</c>.</summary>
    WebkitScrollbar = 32,

    /// <summary><c>::-webkit-scrollbar-thumb</c>.</summary>
    WebkitScrollbarThumb = 33,

    /// <summary><c>::-webkit-scrollbar-track</c>.</summary>
    WebkitScrollbarTrack = 34,

    /// <summary><c>::-webkit-scrollbar-track-piece</c>.</summary>
    WebkitScrollbarTrackPiece = 35,

    /// <summary><c>::-webkit-scrollbar-button</c>.</summary>
    WebkitScrollbarButton = 36,

    /// <summary><c>::-webkit-scrollbar-corner</c>.</summary>
    WebkitScrollbarCorner = 37,

    /// <summary><c>::-webkit-resizer</c>.</summary>
    WebkitResizer = 38,

    /// <summary><c>::-webkit-color-swatch-wrapper</c>.</summary>
    WebkitColorSwatchWrapper = 39,

    /// <summary><c>::-webkit-color-swatch</c>.</summary>
    WebkitColorSwatch = 40,

    /// <summary><c>::-webkit-inner-spin-button</c>.</summary>
    WebkitInnerSpinButton = 41,

    /// <summary><c>::-webkit-search-cancel-button</c>.</summary>
    WebkitSearchCancelButton = 42,

    /// <summary><c>::picker(select)</c>.</summary>
    Picker = 43,

    /// <summary><c>::picker-icon</c>.</summary>
    PickerIcon = 44,

    /// <summary><c>::checkmark</c>.</summary>
    Checkmark = 45,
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

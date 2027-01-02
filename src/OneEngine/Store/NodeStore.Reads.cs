using System;
using System.Collections.Generic;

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

    /// <summary><c>::details-content::before</c>.</summary>
    DetailsContentBefore = 46,

    /// <summary><c>::details-content::after</c>.</summary>
    DetailsContentAfter = 47,

    /// <summary><c>::details-content::first-letter</c>.</summary>
    DetailsContentFirstLetter = 48,

    /// <summary><c>::details-content::first-line</c>.</summary>
    DetailsContentFirstLine = 49,

    /// <summary><c>::picker(select)::before</c>.</summary>
    PickerBefore = 50,

    /// <summary><c>::picker(select)::after</c>.</summary>
    PickerAfter = 51,

    /// <summary><c>::picker(select)::first-letter</c>.</summary>
    PickerFirstLetter = 52,

    /// <summary><c>::picker(select)::first-line</c>.</summary>
    PickerFirstLine = 53,

    /// <summary><c>::picker(select)::backdrop</c>.</summary>
    PickerBackdrop = 54,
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

    /// <summary>The local name.</summary>
    public Atom Name { get; }

    /// <summary>The namespace, with the values of <c>OneHtml.Dom.AttributeNamespace</c>.</summary>
    public byte Namespace { get; }

    /// <summary>The value.</summary>
    public ReadOnlySpan<char> Value { get; }
}

/// <summary>The children of a node in the flat tree, in order, for <c>foreach</c>. Good until the next mutation.</summary>
public struct FlatChildEnumerator
{
    private readonly List<int>? _assigned;
    private readonly int[]? _next;
    private int _at;

    internal FlatChildEnumerator(List<int> assigned)
    {
        _assigned = assigned;
        Current = -1;
    }

    internal FlatChildEnumerator(int[] next, int first)
    {
        _next = next;
        _at = first;
        Current = -1;
    }

    /// <summary>The child's slot.</summary>
    public int Current { get; private set; }

    /// <summary>Returns this enumerator.</summary>
    public readonly FlatChildEnumerator GetEnumerator() => this;

    /// <summary>Moves to the next child.</summary>
    public bool MoveNext()
    {
        if (_assigned is not null)
        {
            if (_at >= _assigned.Count)
            {
                return false;
            }

            Current = _assigned[_at++];
            return true;
        }

        if (_next is null || _at < 0)
        {
            return false;
        }

        Current = _at;
        _at = _next[_at];
        return true;
    }
}

public sealed partial class NodeStore
{
    private static readonly System.Buffers.SearchValues<char> Uppercase = System.Buffers.SearchValues.Create("ABCDEFGHIJKLMNOPQRSTUVWXYZ");

    // An element's id and class list, as last read from its attributes.
    private struct NameEntry
    {
        public int Id;
        public int Start;
        public int Count; // one more than the number of classes; 0 until read
        public int Room;
    }

    // The values of OneHtml.Dom.NodeKind, and the bits of an attribute row that hold its namespace.
    private const byte KindDocumentType = 2;
    private const byte KindElement = 3;
    private const byte KindText = 4;
    private const byte KindComment = 5;
    private const byte KindProcessingInstruction = 6;
    private const byte KindShadowRoot = 7;
    private const byte AttrNamespaceBits = (3 << 2) | 32;

    private readonly int _idName;
    private readonly int _className;
    private readonly Column<NameEntry> _names = new();
    private Atom[] _classes = new Atom[16];
    private int _classLength;
    private Dictionary<long, int>? _pseudoSlots; // by owner and kind
    private Dictionary<int, long>? _pseudoOwners; // the same key, by pseudo-element slot
    private Dictionary<int, ulong>? _pseudoKinds; // by owner, a bit for each kind it has

    // Quirks mode: ids and classes match ASCII case-insensitively, so their atoms are lower-cased.
    internal bool LowercaseNames { get; set; }

    /// <summary>The node in a slot.</summary>
    public NodeId IdOf(int slot) => slot < 0 ? default : new NodeId(slot, Gens[slot]);

    /// <summary>True while the node has not been released.</summary>
    public bool IsAlive(NodeId id) => (uint)id.Slot < (uint)Count && !id.IsNone && Gens[id.Slot] == id.Generation;

    /// <summary>The node kind, with the values of <c>OneHtml.Dom.NodeKind</c>. A pseudo-element's slot reads as a comment.</summary>
    public byte Kind(int slot) => Kinds[slot];

    /// <summary>True for an element.</summary>
    public bool IsElement(int slot) => Kinds[slot] == KindElement;

    /// <summary>The element namespace, with the values of <c>OneHtml.Dom.ElementNamespace</c>.</summary>
    public byte Namespace(int slot) => Namespaces[slot];

    /// <summary>The local name of an element, or the name of a doctype or processing instruction.</summary>
    public Atom Name(int slot) => Kinds[slot] is KindElement or KindDocumentType or KindProcessingInstruction ? new Atom(Names[slot] + 1) : default;

    /// <summary>The DOM parent.</summary>
    public int Parent(int slot) => Parents[slot];

    /// <summary>The first DOM child.</summary>
    public int FirstChild(int slot) => Firsts[slot];

    /// <summary>The last DOM child.</summary>
    public int LastChild(int slot) => Lasts[slot];

    /// <summary>The next DOM sibling.</summary>
    public int NextSibling(int slot) => Nexts[slot];

    /// <summary>The previous DOM sibling.</summary>
    public int PreviousSibling(int slot) => Prevs[slot];

    /// <summary>The shadow root of an element, or -1.</summary>
    public int ShadowRoot(int slot)
    {
        int aux = Kinds[slot] == KindElement ? Auxes[slot] : -1;
        return aux >= 0 && Kinds[aux] == KindShadowRoot ? aux : -1;
    }

    /// <summary>
    /// What style and layout inherit along: the assigned slot, the shadow host for a child of a shadow root, the
    /// originating element of a pseudo-element, else the parent. A host's child that no slot takes is not in the flat
    /// tree; its parent is given so that its style can still be computed.
    /// </summary>
    public int FlatParent(int slot)
    {
        int p = Parents[slot];
        if (p < 0)
        {
            if (Kinds[slot] == KindShadowRoot)
            {
                return Owners[slot];
            }

            return _pseudoOwners is not null && _pseudoOwners.TryGetValue(slot, out long key) ? (int)(key >> 8) : -1;
        }

        if (Kinds[p] == KindShadowRoot)
        {
            return Owners[p];
        }

        if (ShadowRoot(p) >= 0)
        {
            int assigned = Assignment?.AssignedSlot(slot) ?? -1;
            return assigned >= 0 ? assigned : p;
        }

        return p;
    }

    /// <summary>The flat-tree children: the shadow tree of a host, the assigned nodes of a slot element, else the children.</summary>
    public FlatChildEnumerator FlatChildren(int slot)
    {
        int root = ShadowRoot(slot);
        if (root >= 0)
        {
            return new FlatChildEnumerator(Nexts, Firsts[root]);
        }

        return Assignment?.AssignedNodes(slot) is { Count: > 0 } assigned
            ? new FlatChildEnumerator(assigned)
            : new FlatChildEnumerator(Nexts, Firsts[slot]);
    }

    /// <summary>The data of a text, comment or processing-instruction node; empty for other nodes.</summary>
    public ReadOnlySpan<char> Text(int slot) =>
        Kinds[slot] is KindText or KindComment or KindProcessingInstruction ? Pool.AsSpan(DataOffs[slot], DataLens[slot]) : default;

    /// <summary>The number of attributes of an element.</summary>
    public int AttributeCount(int slot) => Kinds[slot] == KindElement ? AttrCounts[slot] : 0;

    /// <summary>An element's attribute by position.</summary>
    public AttributeRead AttributeAt(int slot, int index)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)index, (uint)AttributeCount(slot));
        int row = AttrStarts[slot] + index;
        byte flags = AttrFlags[row];
        byte ns = (flags & 32) != 0 ? (byte)4 : (byte)((flags >> 2) & 3);
        return new AttributeRead(new Atom(AttrNames[row] + 1), ns, Pool.AsSpan(AttrValueOffs[row], AttrValueLens[row]));
    }

    /// <summary>The value of an element's attribute in no namespace.</summary>
    public bool TryGetAttribute(int slot, Atom name, out ReadOnlySpan<char> value)
    {
        int row = FindRow(slot, name.Value - 1);
        value = row < 0 ? default : Pool.AsSpan(AttrValueOffs[row], AttrValueLens[row]);
        return row >= 0;
    }

    /// <summary>The id attribute.</summary>
    public Atom Id(int slot)
    {
        ReadNames(slot);
        return new Atom(_names[slot].Id);
    }

    /// <summary>The class list, split and without duplicates.</summary>
    public ReadOnlySpan<Atom> Classes(int slot)
    {
        ReadNames(slot);
        ref NameEntry e = ref _names[slot];
        return _classes.AsSpan(e.Start, e.Count - 1);
    }

    // ---- pseudo-elements ----

    /// <summary>The slot of an element's pseudo-element, or -1.</summary>
    public int PseudoElement(int slot, PseudoKind kind) =>
        _pseudoSlots is not null && _pseudoSlots.TryGetValue(PseudoKey(slot, kind), out int pseudo) ? pseudo : -1;

    /// <summary>What a slot is the pseudo-element of: false for a slot that is none.</summary>
    public bool TryGetPseudoElement(int slot, out int owner, out PseudoKind kind)
    {
        long key = 0;
        bool found = _pseudoOwners is not null && _pseudoOwners.TryGetValue(slot, out key);
        owner = found ? (int)(key >> 8) : -1;
        kind = (PseudoKind)(key & 0xFF);
        return found;
    }

    /// <summary>The slot of an element's pseudo-element, made if it has none. It is outside the child list. For style engines.</summary>
    public int AddPseudoElement(int slot, PseudoKind kind)
    {
        int pseudo = PseudoElement(slot, kind);
        if (pseudo >= 0)
        {
            return pseudo;
        }

        // Reads to the DOM as a free slot does, so nothing that walks every slot takes it for a node.
        pseudo = AllocateSlot();
        MarkSlot(pseudo);
        Kinds[pseudo] = KindComment;
        Flags[pseudo] = 0;
        Parents[pseudo] = Firsts[pseudo] = Lasts[pseudo] = Nexts[pseudo] = Prevs[pseudo] = Auxes[pseudo] = Owners[pseudo] = -1;
        AttrCounts[pseudo] = DataLens[pseudo] = 0;
        long key = PseudoKey(slot, kind);
        _pseudoKinds ??= [];
        _pseudoKinds[slot] = _pseudoKinds.GetValueOrDefault(slot) | (1UL << (int)kind);
        (_pseudoSlots ??= []).Add(key, pseudo);
        (_pseudoOwners ??= []).Add(pseudo, key);
        return pseudo;
    }

    /// <summary>Releases an element's pseudo-element. For style engines.</summary>
    public void RemovePseudoElement(int slot, PseudoKind kind)
    {
        if (_pseudoSlots is not null && _pseudoSlots.Remove(PseudoKey(slot, kind), out int pseudo))
        {
            ulong kinds = _pseudoKinds![slot] & ~(1UL << (int)kind);
            if (kinds == 0)
            {
                _pseudoKinds.Remove(slot);
            }
            else
            {
                _pseudoKinds[slot] = kinds;
            }

            _pseudoOwners!.Remove(pseudo);
            ClearSlot(pseudo);
            Gens[pseudo]++;
            MarkSlot(pseudo);
            Free.Push(pseudo);
        }
    }

    private static long PseudoKey(int owner, PseudoKind kind) => ((long)owner << 8) | (byte)kind;

    private void RemovePseudoElements(int slot)
    {
        if (_pseudoKinds is not null && _pseudoKinds.TryGetValue(slot, out ulong kinds))
        {
            for (; kinds != 0; kinds &= kinds - 1)
            {
                RemovePseudoElement(slot, (PseudoKind)System.Numerics.BitOperations.TrailingZeroCount(kinds));
            }
        }
    }

    // ---- ids and classes ----

    // Every write of an element's attributes calls this.
    internal void AttributesChanged(int slot) => _names[slot].Count = 0;

    private int FindRow(int slot, int name)
    {
        if (Kinds[slot] == KindElement)
        {
            for (int row = AttrStarts[slot], end = row + AttrCounts[slot]; row < end; row++)
            {
                if (AttrNames[row] == name && (AttrFlags[row] & AttrNamespaceBits) == 0)
                {
                    return row;
                }
            }
        }

        return -1;
    }

    private void ReadNames(int slot)
    {
        ref NameEntry e = ref _names[slot];
        if (e.Count != 0)
        {
            return;
        }

        int row = FindRow(slot, _idName);
        e.Id = row < 0 || AttrValueLens[row] == 0 ? 0 : InternName(Pool.AsSpan(AttrValueOffs[row], AttrValueLens[row])).Value;
        row = FindRow(slot, _className);
        ReadOnlySpan<char> rest = row < 0 ? default : Pool.AsSpan(AttrValueOffs[row], AttrValueLens[row]);
        if (e.Room == 0)
        {
            e.Start = _classLength;
        }

        int start = e.Start;
        int count = 0;
        while (true)
        {
            rest = rest.TrimStart(" \t\n\f\r");
            if (rest.IsEmpty)
            {
                break;
            }

            int end = rest.IndexOfAny(" \t\n\f\r");
            Atom atom = InternName(end < 0 ? rest : rest[..end]);
            rest = end < 0 ? default : rest[end..];
            if (_classes.AsSpan(start, count).Contains(atom))
            {
                continue;
            }

            if (count == e.Room)
            {
                // No room where the list is: move it to the end, with some to spare when it has grown before.
                int room = Math.Max(count + 1, count * 2);
                if (_classLength + room > _classes.Length)
                {
                    Array.Resize(ref _classes, Math.Max(_classLength + room, _classes.Length * 2));
                }

                _classes.AsSpan(start, count).CopyTo(_classes.AsSpan(_classLength));
                start = e.Start = _classLength;
                e.Room = room;
                _classLength += room;
            }

            _classes[start + count++] = atom;
        }

        e.Count = count + 1;
    }

    private Atom InternName(ReadOnlySpan<char> name)
    {
        if (!LowercaseNames || !name.ContainsAny(Uppercase))
        {
            return Atoms.Intern(name);
        }

        char[] lower = new char[name.Length];
        for (int i = 0; i < name.Length; i++)
        {
            lower[i] = char.IsAsciiLetterUpper(name[i]) ? (char)(name[i] | 0x20) : name[i];
        }

        return Atoms.Intern(lower);
    }
}

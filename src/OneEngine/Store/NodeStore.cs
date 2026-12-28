using System;
using System.Collections.Generic;

namespace RecursiveAI.OneEngine;

/// <summary>Brings computed style up to date. The cascade implements it.</summary>
public interface IStyleEngine
{
    /// <summary>
    /// Makes <see cref="NodeStore.Style"/> of a slot current. It may do no more than that node depends on.
    /// Reads the change record from <see cref="NodeStore.StyleCursor"/> and moves it.
    /// </summary>
    void Flush(int slot);
}

/// <summary>
/// The nodes of one document in columns indexed by slot. A node keeps its slot from creation to release; slot 0 is the
/// document. All members are for the document's page thread.
/// </summary>
/// <remarks>
/// Tree links are -1 where there is no node. The tree is written only by the DOM implementation in this assembly, which
/// runs the DOM Standard's mutation algorithms, appends to <see cref="Changes"/> and calls <see cref="Invalidate"/>.
/// </remarks>
public sealed partial class NodeStore
{
    private readonly List<IColumn> _columns = [];
    private readonly Column<byte> _kind;
    private readonly Column<byte> _ns;
    private readonly Column<ushort> _flags;
    private readonly Column<int> _name;
    private readonly Column<int> _parent;
    private readonly Column<int> _first;
    private readonly Column<int> _last;
    private readonly Column<int> _next;
    private readonly Column<int> _prev;
    private readonly Column<int> _flatParent;
    private readonly Column<int> _gen;
    private readonly Column<int> _idAtom;
    private readonly Column<int> _classStart;
    private readonly Column<int> _classCount;
    private readonly Column<uint> _state;
    private readonly Column<uint> _dirty;
    private readonly Column<int> _style;
    private Atom[] _classes = new Atom[16];
    private readonly Stack<int> _free = new();
    private int _count;

    /// <summary>Creates a store holding the document node.</summary>
    public NodeStore(AtomTable? atoms = null)
    {
        Atoms = atoms ?? new AtomTable();
        _kind = Add<byte>();
        _ns = Add<byte>();
        _flags = Add<ushort>();
        _name = Add<int>();
        _parent = Add<int>();
        _first = Add<int>();
        _last = Add<int>();
        _next = Add<int>();
        _prev = Add<int>();
        _flatParent = Add<int>();
        _gen = Add<int>();
        _idAtom = Add<int>();
        _classStart = Add<int>();
        _classCount = Add<int>();
        _state = Add<uint>();
        _dirty = Add<uint>();
        _style = Add<int>();
        NewSlot(0, 0, default);
    }

    /// <summary>The atoms names, ids and classes are interned in.</summary>
    public AtomTable Atoms { get; }

    /// <summary>The computed styles <see cref="Style"/> refers to.</summary>
    public StyleTable Styles { get; } = new();

    /// <summary>The change record.</summary>
    public ChangeRecord Changes { get; } = new();

    /// <summary>One more than the largest slot handed out.</summary>
    public int SlotCapacity => _count;

    // ---- reads ----

    /// <summary>The node in a slot.</summary>
    public NodeId IdOf(int slot) => slot < 0 ? default : new NodeId(slot, _gen[slot]);

    /// <summary>True while the node has not been released.</summary>
    public bool IsAlive(NodeId id) => (uint)id.Slot < (uint)_count && !id.IsNone && _gen[id.Slot] == id.Generation;

    /// <summary>The node kind, with the values of <c>OneHtml.Dom.NodeKind</c>.</summary>
    public byte Kind(int slot) => _kind[slot];

    /// <summary>The element namespace, with the values of <c>OneHtml.Dom.ElementNamespace</c>.</summary>
    public byte Namespace(int slot) => _ns[slot];

    /// <summary>The local name of an element.</summary>
    public Atom Name(int slot) => new(_name[slot]);

    /// <summary>The DOM parent.</summary>
    public int Parent(int slot) => _parent[slot];

    /// <summary>The first DOM child.</summary>
    public int FirstChild(int slot) => _first[slot];

    /// <summary>The last DOM child.</summary>
    public int LastChild(int slot) => _last[slot];

    /// <summary>The next DOM sibling.</summary>
    public int NextSibling(int slot) => _next[slot];

    /// <summary>The previous DOM sibling.</summary>
    public int PreviousSibling(int slot) => _prev[slot];

    /// <summary>The parent in the flat tree (slot, shadow host, or originating element of a pseudo-element): what style and layout inherit along.</summary>
    public int FlatParent(int slot) => _flatParent[slot];

    /// <summary>The id attribute.</summary>
    public Atom Id(int slot) => new(_idAtom[slot]);

    /// <summary>The class list, split and de-duplicated when written. Good until the next mutation.</summary>
    public ReadOnlySpan<Atom> Classes(int slot) => _classes.AsSpan(_classStart[slot], _classCount[slot]);

    /// <summary>The selector-visible state.</summary>
    public ElementState State(int slot) => (ElementState)_state[slot];

    /// <summary>The computed style, default if the node has none. It is current only after <see cref="EnsureStyle"/>.</summary>
    public StyleId Style(int slot) => new(_style[slot]);

    // ---- writes open to other components ----

    /// <summary>Gives a node a style and keeps the table's reference counts. For style engines.</summary>
    public void SetStyle(int slot, StyleId style)
    {
        Styles.AddRef(style);
        Styles.Release(new StyleId(_style[slot]));
        _style[slot] = style.Value;
    }

    /// <summary>Sets or clears state bits and records the change.</summary>
    public void SetState(int slot, ElementState bits, bool on)
    {
        uint old = _state[slot];
        uint now = on ? old | (uint)bits : old & ~(uint)bits;
        if (now != old)
        {
            _state[slot] = now;
            Changes.Append(new Change(ChangeKind.State, IdOf(slot), detail: (int)old));
        }
    }

    // ---- columns ----

    /// <summary>A new column on this store's slots.</summary>
    public NodeColumn<T> CreateColumn<T>()
    {
        Column<T> column = Add<T>();
        column.Grow(_count);
        return new NodeColumn<T>(this, column);
    }

    /// <summary>A new sparse table on this store's slots.</summary>
    public SideTable<T> CreateSideTable<T>()
    {
        var table = new SideTable<T>(this);
        _columns.Add(table);
        return table;
    }

    internal void Detach(IColumn column) => _columns.Remove(column);

    private Column<T> Add<T>()
    {
        var column = new Column<T>();
        _columns.Add(column);
        return column;
    }

    // ---- slots ----

    internal int NewSlot(byte kind, byte ns, Atom name)
    {
        if (!_free.TryPop(out int s))
        {
            s = _count++;
            foreach (IColumn c in _columns)
            {
                c.Grow(_count);
            }

            _gen[s] = 1;
        }

        _kind[s] = kind;
        _ns[s] = ns;
        _name[s] = name.Value;
        _parent[s] = _first[s] = _last[s] = _next[s] = _prev[s] = _flatParent[s] = -1;
        return s;
    }

    // The caller has unlinked the node. Its id stops being alive at once.
    internal void ReleaseSlot(int slot)
    {
        Styles.Release(new StyleId(_style[slot]));
        int gen = _gen[slot] + 1;
        foreach (IColumn c in _columns)
        {
            c.Release(slot);
        }

        _gen[slot] = gen == 0 ? 1 : gen;
        _free.Push(slot);
    }

    // Appends to the tree and to the flat tree. Insertion at a position, shadow trees and slot assignment come with the DOM implementation.
    internal void AppendChild(int parent, int child)
    {
        _parent[child] = _flatParent[child] = parent;
        int last = _last[parent];
        _prev[child] = last;
        if (last < 0)
        {
            _first[parent] = child;
        }
        else
        {
            _next[last] = child;
        }

        _last[parent] = child;
        Changes.Append(new Change(ChangeKind.Inserted, IdOf(child), parent, last));
        uint carried = (_dirty[child] | (_dirty[child] >> 16)) & SelfMask;
        Invalidate(parent, Dirt.Boxes);
        MarkAncestors(child, carried | (uint)Dirt.StyleSubtree);
        _dirty[child] |= (uint)Dirt.StyleSubtree;
    }
}

using System;
using System.Collections.Generic;
using OneRender.Style;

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

// What the DOM implementation knows about slot assignment and the flat tree reads.
internal interface ISlotAssignment
{
    int AssignedSlot(int node);

    List<int>? AssignedNodes(int slotElement);
}

/// <summary>
/// The nodes of one document in columns indexed by slot. A node keeps its slot from creation to release; slot 0 is the
/// document. All members are for the document's page thread.
/// </summary>
/// <remarks>
/// Tree links are -1 where there is no node. The tree is written only by the DOM implementation, which runs the DOM
/// Standard's mutation algorithms, appends to <see cref="Changes"/> and calls <see cref="Invalidate"/>. Spans returned
/// here are good until the next mutation.
/// </remarks>
public sealed partial class NodeStore : IStyleHolder
{
    private struct StageEntry
    {
        public uint Dirty;
        public uint State;
        public int Style;
    }

    private readonly List<IColumn> _columns = [];
    // What the stages keep per node. In pages, so that a growing document allocates each entry once.
    private readonly Column<StageEntry> _stage = new();

    // The DOM columns. The DOM implementation reads and writes them directly; a grown column is a new array.
    internal byte[] Kinds;
    internal byte[] Namespaces;
    internal ushort[] Flags;
    internal int[] Names;
    internal int[] Parents;
    internal int[] Firsts;
    internal int[] Lasts;
    internal int[] Nexts;
    internal int[] Prevs;
    internal int[] AttrStarts;
    internal int[] AttrCounts;
    internal int[] AttrCaps;
    internal int[] DataOffs;
    internal int[] DataLens;
    internal int[] Auxes;
    internal int[] Owners;
    internal int[] Gens;
    internal int[] Heights;
    internal int[] Borns;
    internal int[]? NodeUris;
    internal int[]? NodePrefixes;

    // Attribute rows and the character pool.
    internal int[] AttrNames = new int[16];
    internal byte[] AttrFlags = new byte[16];
    internal int[]? AttrExts;
    internal int[]? AttrUris;
    internal int[]? AttrPrefixes;
    internal int[] AttrValueOffs = new int[16];
    internal int[] AttrValueLens = new int[16];
    internal CharPool Pool = new();

    // Which blocks of slots, and of attribute rows, were written since the DOM implementation last asked (see Tracked).
    internal byte[] Written = [];
    internal byte[] RowsWritten = new byte[1];

    // The columns a page's version copies, as the DOM implementation writes them. Wrap and WrapRows follow the arrays when they are replaced.
    internal Tracked<byte> TrackedKinds;
    internal Tracked<byte> TrackedNamespaces;
    internal Tracked<ushort> TrackedFlags;
    internal Tracked<int> TrackedNames;
    internal Tracked<int> TrackedParents;
    internal Tracked<int> TrackedFirsts;
    internal Tracked<int> TrackedLasts;
    internal Tracked<int> TrackedNexts;
    internal Tracked<int> TrackedPrevs;
    internal Tracked<int> TrackedAttrStarts;
    internal Tracked<int> TrackedAttrCounts;
    internal Tracked<int> TrackedDataOffs;
    internal Tracked<int> TrackedDataLens;
    internal Tracked<int> TrackedAuxes;
    internal Tracked<int> TrackedOwners;
    internal Tracked<int> TrackedGens;
    internal Tracked<int> TrackedAttrNames;
    internal Tracked<byte> TrackedAttrFlags;
    internal Tracked<int> TrackedAttrValueOffs;
    internal Tracked<int> TrackedAttrValueLens;

    private void Wrap()
    {
        TrackedKinds = new(Kinds, Written);
        TrackedNamespaces = new(Namespaces, Written);
        TrackedFlags = new(Flags, Written);
        TrackedNames = new(Names, Written);
        TrackedParents = new(Parents, Written);
        TrackedFirsts = new(Firsts, Written);
        TrackedLasts = new(Lasts, Written);
        TrackedNexts = new(Nexts, Written);
        TrackedPrevs = new(Prevs, Written);
        TrackedAttrStarts = new(AttrStarts, Written);
        TrackedAttrCounts = new(AttrCounts, Written);
        TrackedDataOffs = new(DataOffs, Written);
        TrackedDataLens = new(DataLens, Written);
        TrackedAuxes = new(Auxes, Written);
        TrackedOwners = new(Owners, Written);
        TrackedGens = new(Gens, Written);
    }

    internal void WrapRows()
    {
        if (RowsWritten.Length < Tracked<int>.Blocks(AttrNames.Length))
        {
            Array.Resize(ref RowsWritten, Tracked<int>.Blocks(AttrNames.Length));
        }

        TrackedAttrNames = new(AttrNames, RowsWritten);
        TrackedAttrFlags = new(AttrFlags, RowsWritten);
        TrackedAttrValueOffs = new(AttrValueOffs, RowsWritten);
        TrackedAttrValueLens = new(AttrValueLens, RowsWritten);
    }

    internal int Count;
    internal readonly Stack<int> Free = new();
    internal ISlotAssignment? Assignment;
    private bool _trimmed;

    /// <summary>Creates a store holding the document node.</summary>
    public NodeStore(AtomTable? atoms = null)
        : this(atoms ?? new OneHtml.Dom.NameTable().Atoms, 16)
    {
        int root = AllocateSlot();
        Parents[root] = Firsts[root] = Lasts[root] = Nexts[root] = Prevs[root] = Auxes[root] = Owners[root] = -1;
    }

    // Holds no node yet: the DOM implementation allocates them.
    internal NodeStore(AtomTable atoms, int capacity)
    {
        Atoms = atoms;
        _idName = atoms.Intern("id").Value - 1;
        _className = atoms.Intern("class").Value - 1;
        capacity = Math.Max(capacity, 16);
        Kinds = new byte[capacity];
        Namespaces = new byte[capacity];
        Flags = new ushort[capacity];
        Names = new int[capacity];
        Parents = new int[capacity];
        Firsts = new int[capacity];
        Lasts = new int[capacity];
        Nexts = new int[capacity];
        Prevs = new int[capacity];
        AttrStarts = new int[capacity];
        AttrCounts = new int[capacity];
        AttrCaps = new int[capacity];
        DataOffs = new int[capacity];
        DataLens = new int[capacity];
        Auxes = new int[capacity];
        Owners = new int[capacity];
        Gens = new int[capacity];
        Heights = new int[capacity];
        Borns = new int[capacity];
        Written = new byte[Tracked<int>.Blocks(capacity)];
        Wrap();
        WrapRows();
    }

    /// <summary>The atoms names, ids and classes are interned in.</summary>
    public AtomTable Atoms { get; }

    /// <summary>The computed styles <see cref="Style"/> refers to.</summary>
    public StyleTable Styles => _styles ?? MakeStyles();

    // Made on first use: a document that no style engine is attached to holds no table.
    private StyleTable? _styles;

    private StyleTable MakeStyles()
    {
        var styles = new StyleTable();
        styles.AddHolder(this);
        return _styles = styles;
    }

    /// <summary>The change record.</summary>
    public ChangeRecord Changes { get; } = new();

    /// <summary>One more than the largest slot handed out.</summary>
    public int SlotCapacity => Count;

    /// <summary>The selector-visible state.</summary>
    public ElementState State(int slot) => (ElementState)_stage[slot].State;

    /// <summary>The computed style, default if the node has none. It is current only after <see cref="EnsureStyle"/>.</summary>
    public StyleId Style(int slot) => new(_stage[slot].Style);

    // ---- writes open to other components ----

    /// <summary>Gives a node a style, an id of <see cref="Styles"/>. For style engines.</summary>
    public void SetStyle(int slot, StyleId style) => _stage[slot].Style = style.Index;

    // The table frees the rows no holder marks.
    void IStyleHolder.MarkStyles(StyleTable table)
    {
        for (int slot = 0; slot < Count; slot++)
        {
            table.Mark(_stage[slot].Style);
        }
    }

    /// <summary>Sets or clears state bits and records the change.</summary>
    public void SetState(int slot, ElementState bits, bool on)
    {
        uint old = _stage[slot].State;
        uint now = on ? old | (uint)bits : old & ~(uint)bits;
        if (now != old)
        {
            _stage[slot].State = now;
            Changes.Append(new Change(ChangeKind.State, IdOf(slot), detail: (int)old));
        }
    }

    // ---- columns ----

    /// <summary>A new column on this store's slots.</summary>
    public NodeColumn<T> CreateColumn<T>()
    {
        var column = new Column<T>();
        column.Grow(Count);
        _columns.Add(column);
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

    // ---- slots ----

    // For a write of a slot's columns made past Tracked.
    internal void MarkSlot(int slot) => Written[slot >> Tracked<int>.Shift] = 1;

    // A free slot, or a new one. The caller writes every DOM column; the rest is clear.
    internal int AllocateSlot()
    {
        if (Free.TryPop(out int s))
        {
            MarkSlot(s);
            return s;
        }

        s = Count;
        if (s == Kinds.Length)
        {
            // Doubling while a document is built. The first growth after its columns were trimmed is by a quarter, which is all a few
            // late nodes need; a document that grows again is being added to, and doubles: by quarters it would allocate and copy
            // every column several times over.
            int more = _trimmed ? Kinds.Length / 4 : Kinds.Length;
            _trimmed = false;
            Grow((int)Math.Min((long)Kinds.Length + more, Array.MaxLength));
        }

        Count = s + 1;
        Gens[s] = 1;
        MarkSlot(s);
        _stage.Grow(Count);
        _names.Grow(Count);
        foreach (IColumn c in _columns)
        {
            c.Grow(Count);
        }

        return s;
    }

    // Sets the number of slots of a store filled from a parsed document: all new, generation 1.
    internal void Fill(int count)
    {
        if (count > Kinds.Length)
        {
            Grow(count);
        }

        Gens.AsSpan(0, count).Fill(1);
        Tracked<int>.Mark(Written, 0, count);
        Count = count;
        _stage.Grow(count);
        _names.Grow(count);
        foreach (IColumn c in _columns)
        {
            c.Grow(count);
        }
    }

    // For the DOM implementation, when a document is built: gives back what doubling left unused in the DOM columns, keeping
    // a sixteenth for what scripts add. A small document is left alone.
    internal void TrimExcess()
    {
        int capacity = Count + (Count / 16);
        if (Count >= 1024 && Kinds.Length - capacity > Count / 8)
        {
            _trimmed = true;
            Grow(capacity);
        }
    }

    private void Grow(int capacity)
    {
        Array.Resize(ref Kinds, capacity);
        Array.Resize(ref Namespaces, capacity);
        Array.Resize(ref Flags, capacity);
        Array.Resize(ref Names, capacity);
        Array.Resize(ref Parents, capacity);
        Array.Resize(ref Firsts, capacity);
        Array.Resize(ref Lasts, capacity);
        Array.Resize(ref Nexts, capacity);
        Array.Resize(ref Prevs, capacity);
        Array.Resize(ref AttrStarts, capacity);
        Array.Resize(ref AttrCounts, capacity);
        Array.Resize(ref AttrCaps, capacity);
        Array.Resize(ref DataOffs, capacity);
        Array.Resize(ref DataLens, capacity);
        Array.Resize(ref Auxes, capacity);
        Array.Resize(ref Owners, capacity);
        Array.Resize(ref Gens, capacity);
        Array.Resize(ref Heights, capacity);
        Array.Resize(ref Borns, capacity);
        Array.Resize(ref Written, Tracked<int>.Blocks(capacity));
        Wrap();
        if (NodeUris is not null)
        {
            Array.Resize(ref NodeUris, capacity);
            Array.Resize(ref NodePrefixes, capacity);
        }

    }

    // The node is gone: drops what the engine and other components keep on the slot. The caller bumps the generation and
    // returns the slot to Free when it may be used again.
    internal void ClearSlot(int slot)
    {
        RemovePseudoElements(slot);
        _stage[slot] = default;
        AttributesChanged(slot);
        foreach (IColumn c in _columns)
        {
            c.Release(slot);
        }
    }
}

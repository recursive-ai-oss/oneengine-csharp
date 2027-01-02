using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using RecursiveAI.OneEngine;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Editing;
using RecursiveAI.OneHtml.Encodings;
using RecursiveAI.OneHtml.Parsing;

namespace RecursiveAI.OneHtml.Mutation;

/// <summary>
/// A mutable DOM over the immutable snapshots: nodes are created, inserted, moved and removed with the DOM Standard's
/// mutation methods, edits batch into transactions that <see cref="Commit"/> closes, and each commit reports its net
/// effect and can produce an immutable <see cref="Document"/> snapshot.
/// </summary>
/// <remarks>
/// <para>Reads through <see cref="MutableNode"/> see pending edits; snapshots show only committed state. The document and its nodes are
/// for one writer thread at a time. Commits, change sets and snapshots are immutable and may be read from any thread.</para>
/// <para>A node keeps its identity (<see cref="MutableNode.Key"/>) from creation until it is released, whatever commits happen.
/// Its index in a snapshot changes from snapshot to snapshot; <see cref="WorkingSnapshot"/> converts between the two.</para>
/// </remarks>
public sealed partial class MutableDocument : OneEngine.ISlotAssignment
{
    /// <summary>The document's nodes as the engine's stages read them.</summary>
    public OneEngine.NodeStore Store => _store;

    int OneEngine.ISlotAssignment.AssignedSlot(int node) => AssignedSlotOf(node);

    List<int>? OneEngine.ISlotAssignment.AssignedNodes(int slotElement) => _assignedLists?.GetValueOrDefault(slotElement);

    private struct AttrRec
    {
        public int Name;
        public AttributeNamespace Ns;
        public int Off;
        public int Len;

        // Zero, or an index into the attribute-extension table: the row has a namespace URI and prefix beyond the parser's three, or an Attr handle was given out for it.
        public int Ext;

        // The namespace URI index and the prefix (name atom plus one) of an attribute in AttributeNamespace.Other.
        public int Uri;
        public int Pfx;
    }

    private AttrRec AttrRecAt(int row) => new() { Name = _aName[row], Ns = AttrNs(row), Off = _aOff[row], Len = _aLen[row], Ext = _aExt is null ? 0 : _aExt[row], Uri = _aExt is null ? 0 : _aUri![row], Pfx = _aExt is null ? 0 : _aPfx![row] };

    // An attribute in a namespace beyond the parser's three has the AF.Ext flag; its URI index and prefix are in the _aUri and _aPfx columns, which exist only once one is made.
    private AttributeNamespace AttrNs(int row) => (_aFlags[row] & AF.Ext) != 0 ? AttributeNamespace.Other : (AttributeNamespace)((_aFlags[row] & AF.NsMask) >> AF.NsShift);

    private void SetAttrRow(int row, int name, AttributeNamespace ns, int off, int len, int uriIdx = 0, int prefixPlus1 = 0)
    {
        _aName[row] = name;
        _aFlags[row] = (byte)(AF.ValueSide | (ns == AttributeNamespace.Other ? AF.Ext : (byte)ns << AF.NsShift) | (byte)AttributeQuote.DoubleQuoted);
        _aOff[row] = off;
        _aLen[row] = len;
        if (_aExt is not null)
        {
            _aExt[row] = 0;
            _aUri![row] = uriIdx;
            _aPfx![row] = prefixPlus1;
        }
        else if (ns == AttributeNamespace.Other)
        {
            EnsureAttrExtColumns();
            _aUri![row] = uriIdx;
            _aPfx![row] = prefixPlus1;
        }
    }

    // The columns of attribute identity and namespaces: allocated with the first need and kept in step with the other attribute columns.
    private void EnsureAttrExtColumns()
    {
        if (_aExt is null)
        {
            _aExt = new int[_aName.Length];
            _aUri = new int[_aName.Length];
            _aPfx = new int[_aName.Length];
        }
    }

    private void CopyAttrRows(int from, int to, int count)
    {
        Array.Copy(_aName.Read, from, _aName.Read, to, count);
        Array.Copy(_aFlags.Read, from, _aFlags.Read, to, count);
        Array.Copy(_aOff.Read, from, _aOff.Read, to, count);
        Array.Copy(_aLen.Read, from, _aLen.Read, to, count);
        OneEngine.Tracked<int>.Mark(_store.RowsWritten, to, count);
        if (_aExt is not null)
        {
            Array.Copy(_aExt, from, _aExt, to, count);
            Array.Copy(_aUri!, from, _aUri!, to, count);
            Array.Copy(_aPfx!, from, _aPfx!, to, count);
        }
    }

    private const ushort FLive = 0x4000;
    private const ushort FIntegration = F.IntegrationPoint;

    // A CDATA section is a text node with this flag; the arena's flag bits do not use it.
    private const ushort FCData = 0x1000;

    private readonly MutableDocumentOptions _opt;
    private readonly NameTable _names;
    private QuirksMode _mode;
    private bool _scripting;

    /// <summary>
    /// Whether scripting is enabled for this document: what <c>innerHTML</c> and fragment parsing make of <c>noscript</c>, and how it is
    /// written back. Starts as the parser's flag; a host that turns script off or on for a document already parsed sets it. Nodes already
    /// parsed keep their shape.
    /// </summary>
    public bool ScriptingEnabled
    {
        get => _scripting;
        set
        {
            if (_scripting != value)
            {
                _scripting = value;
                _fragmentOptions = null;
                _fragmentOptionsDeclarative = null;
            }
        }
    }
    private string _publicId = string.Empty;
    private string _systemId = string.Empty;
    private readonly int _atomStyle;
    private readonly int _atomLink;
    private readonly int _atomBase;
    private readonly int _atomMeta;
    private readonly int _atomHead;

    // The language that applies when no content-language pragma is in the tree: the transport's, replaced by the value of a pragma
    // that has been removed, since removal does not unset it (HTML 4.2.5.3).
    private string? _contentLanguage;

    // The transport's Content-Language, for a document a parser builds; before its first version.
    internal void SetTransportLanguage(string? value) => _contentLanguage = RecursiveAI.OneHtml.Document.NormalizeContentLanguage(value);

    // The tree's columns, attribute rows and character pool are the store's; these are views of them.
    private readonly OneEngine.NodeStore _store;

    private ref OneEngine.Tracked<byte> _kind => ref _store.TrackedKinds;

    private ref OneEngine.Tracked<byte> _ns => ref _store.TrackedNamespaces;

    private ref OneEngine.Tracked<ushort> _flags => ref _store.TrackedFlags;

    private ref OneEngine.Tracked<int> _name => ref _store.TrackedNames;

    private ref OneEngine.Tracked<int> _parent => ref _store.TrackedParents;

    private ref OneEngine.Tracked<int> _first => ref _store.TrackedFirsts;

    private ref OneEngine.Tracked<int> _last => ref _store.TrackedLasts;

    private ref OneEngine.Tracked<int> _next => ref _store.TrackedNexts;

    private ref OneEngine.Tracked<int> _prev => ref _store.TrackedPrevs;

    private ref OneEngine.Tracked<int> _attrStart => ref _store.TrackedAttrStarts;

    private ref OneEngine.Tracked<int> _attrCount => ref _store.TrackedAttrCounts;

    private int[] _attrCap => _store.AttrCaps;

    private ref OneEngine.Tracked<int> _dataOff => ref _store.TrackedDataOffs;

    private ref OneEngine.Tracked<int> _dataLen => ref _store.TrackedDataLens;

    private ref OneEngine.Tracked<int> _aux => ref _store.TrackedAuxes;

    private ref OneEngine.Tracked<int> _owner => ref _store.TrackedOwners;

    private ref OneEngine.Tracked<int> _gen => ref _store.TrackedGens;

    private int[] _height => _store.Heights;

    private int[] _born => _store.Borns;

    private int _count => _store.Count;

    private int _live;
    private Stack<int> _free => _store.Free;

    private readonly List<int> _pendingFree = [];
    private readonly HashSet<ulong> _releasedWithSheet = [];
    private int _sheetNodes;

    private ref OneEngine.Tracked<int> _aName => ref _store.TrackedAttrNames;

    private ref OneEngine.Tracked<byte> _aFlags => ref _store.TrackedAttrFlags;

    private int[]? _aExt
    {
        get => _store.AttrExts;
        set => _store.AttrExts = value;
    }

    private int[]? _aUri
    {
        get => _store.AttrUris;
        set => _store.AttrUris = value;
    }

    private int[]? _aPfx
    {
        get => _store.AttrPrefixes;
        set => _store.AttrPrefixes = value;
    }

    private ref OneEngine.Tracked<int> _aOff => ref _store.TrackedAttrValueOffs;

    private ref OneEngine.Tracked<int> _aLen => ref _store.TrackedAttrValueLens;

    private int _attrLen;

    // Counts the compactions of the attribute rows.
    private int _rowsEpoch;
    private long _attrDead;
    private int _attrLive;
    private CharPool _pool
    {
        get => _store.Pool;
        set => _store.Pool = value;
    }

    // Counts the compactions: after one, the offsets a snapshot holds are not the working tree's.
    private int _poolEpoch;
    private long _liveChars;
    private long _deadChars;

    private static readonly SourceText s_emptySource = SourceText.FromString(string.Empty);

    private MutableDocument(MutableDocumentOptions options, NameTable names, QuirksMode mode, bool scripting, int capacity)
    {
        _opt = options;
        _specifierResolver = options.AdoptedSheetSpecifierResolver;
        _resolveSpecs = options.ResolveSpecs;
        _names = names;
        _mode = mode;
        _scripting = scripting;
        _store = new OneEngine.NodeStore(names.Atoms, capacity) { LowercaseNames = mode == QuirksMode.Quirks, Assignment = this };
        _atomStyle = names.Intern("style");
        _atomLink = names.Intern("link");
        _atomBase = names.Intern("base");
        _atomMeta = names.Intern("meta");
        _atomHead = names.Intern("head");
        _atomSlot = names.Intern("slot");
        _atomNameAttr = names.Intern("name");
        _atomSlotAttr = _atomSlot;
        _atomPart = names.Intern("part");
        _atomChecked = names.Intern("checked");
    }

    /// <summary>Starts a working document from a parsed document; node <c>i</c> of <paramref name="source"/> gets the slot <c>i</c>, and version 0 of <see cref="Snapshot"/> is <paramref name="source"/> itself.</summary>
    /// <param name="source">The document to start from. It is not changed.</param>
    /// <param name="options">Limits; <see langword="null"/> for the defaults.</param>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is null.</exception>
    /// <exception cref="DomException"><paramref name="source"/> is larger than a limit of <paramref name="options"/> (kind <see cref="DomExceptionKind.LimitExceeded"/>).</exception>
    public static MutableDocument Create(Document source, MutableDocumentOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        options ??= new MutableDocumentOptions();
        Arena a = source.Arena;
        if (a.Count > options.MaxNodes || a.AttrTotal - a.MovedAttributeRows > options.MaxTotalAttributes)
        {
            throw new DomException(DomExceptionKind.LimitExceeded, "The document is larger than MaxNodes or MaxTotalAttributes.");
        }

        var d = new MutableDocument(options, source.Names.Clone(), source.Mode, source.ScriptingEnabled, a.Count + 16);
        d._store.Fill(a.Count);
        d._contentLanguage = source.ContentLanguage;
        d._live = a.Count;
        for (int i = 0; i < a.Count; i++)
        {
            d._kind[i] = a.Kind[i];
            d._ns[i] = a.Ns[i];
            d._flags[i] = (ushort)(FLive | (a.Flags[i] & (F.IntegrationPoint | F.DuplicateAttribute)) | (a.Kind[i] is (byte)NodeKind.Text or (byte)NodeKind.Comment or (byte)NodeKind.ProcessingInstruction ? F.DataSide : 0));
            d._name[i] = a.Name[i];
            d._parent[i] = a.Parent[i];
            d._first[i] = a.First[i];
            d._last[i] = a.Last[i];
            d._next[i] = a.Next[i];
            d._prev[i] = a.Prev[i];
            d._aux[i] = a.Kind[i] is (byte)NodeKind.Element or (byte)NodeKind.ShadowRoot ? a.Aux[i] : -1;
            d._owner[i] = -1;
            if (a.Kind[i] == (byte)NodeKind.DocumentType)
            {
                (d._doctypeIds ??= [])[i] = (source.DoctypePublicId, source.DoctypeSystemId);
            }
            if (a.Kind[i] == (byte)NodeKind.ShadowRoot)
            {
                d._dataOff[i] = a.DataOff[i];
                d.SetRefTarget(i, a.RefTargetOf(i));
                d.SetAdoptedSpecs(i, a.AdoptedSpecsOf(i));
            }

            if (a.Kind[i] is (byte)NodeKind.Text or (byte)NodeKind.Comment or (byte)NodeKind.ProcessingInstruction)
            {
                ReadOnlySpan<char> data = new Node(source, i).Data;
                d._dataOff[i] = d.PoolAdd(data);
                d._dataLen[i] = data.Length;
            }

            int ac = a.AttrCount[i];
            d._attrStart[i] = d._attrLen;
            d._attrCount[i] = ac;
            d._attrCap[i] = ac;
            d.EnsureAttrs(ac);
            for (int k = 0; k < ac; k++)
            {
                var at = new Attr(source, a.AttrStart[i] + k);
                ReadOnlySpan<char> v = at.Value;
                d.SetAttrRow(d._attrLen++, a.AName[a.AttrStart[i] + k], at.Namespace, d.PoolAdd(v), v.Length);
            }

            d._attrLive += ac;
            if (a.Kind[i] == (byte)NodeKind.DocumentType || (a.Kind[i] == (byte)NodeKind.Element && (a.Name[i] == d._atomStyle || a.Name[i] == d._atomLink || a.Name[i] == d._atomBase)))
            {
                d._sheetNodes++;
            }

            if (a.Kind[i] == (byte)NodeKind.Element && a.Ns[i] == (byte)ElementNamespace.Html && a.Name[i] == N.Selectedcontent)
            {
                d._scEver = true;
            }
        }

        for (int i = 0; i < a.Count; i++)
        {
            if (d._aux[i] >= 0 && a.Kind[i] == (byte)NodeKind.Element)
            {
                d._owner[d._aux[i]] = i;
            }
        }

        d.LoadNamespacesFrom(source);
        d.ComputeHeights();
        d.InitializeShadowState();
        d._latest = WorkingSnapshot.Initial(d, source);
        d._lastNamesClone = null;
        return d;
    }

    /// <summary>The same as <c>Create(Document.Parse(html, parse), options)</c>.</summary>
    /// <param name="html">The markup.</param>
    /// <param name="parse">Parse options, or <see langword="null"/>.</param>
    /// <param name="options">Limits, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="html"/> is null.</exception>
    public static MutableDocument Parse(string html, ParseOptions? parse = null, MutableDocumentOptions? options = null) => Create(Document.Parse(html, parse), options);

    /// <summary>The options this document was made with.</summary>
    public MutableDocumentOptions Options => _opt;

    /// <summary>The document node, or the document fragment of a fragment document.</summary>
    public MutableNode Root => new(this, 0, _gen[0]);

    /// <summary>The first element child of the root, or the null node.</summary>
    public MutableNode DocumentElement
    {
        get
        {
            for (int c = _first[0]; c >= 0; c = _next[c])
            {
                if (_kind[c] == (byte)NodeKind.Element)
                {
                    return Make(c);
                }
            }

            return default;
        }
    }

    /// <summary>One more than the largest slot ever handed out. Size slot-indexed side arrays to this and grow them when it changes; it only grows.</summary>
    public int SlotCapacity => _count;

    /// <summary>The live slots: attached and detached nodes.</summary>
    public int NodeCount => _live;

    /// <summary>The nodes reachable from <see cref="Root"/>.</summary>
    public int AttachedNodeCount
    {
        get
        {
            int n = 0;
            var stack = new Stack<int>();
            stack.Push(0);
            while (stack.Count > 0)
            {
                int s = stack.Pop();
                n++;
                for (int c = _first[s]; c >= 0; c = _next[c])
                {
                    stack.Push(c);
                }
            }

            return n;
        }
    }

    /// <summary>The number of live nodes with no parent, other than the root and template content (the subtrees <see cref="Release"/> can free).</summary>
    public int DetachedRootCount
    {
        get
        {
            int n = 0;
            for (int i = 1; i < _count; i++)
            {
                if ((_flags[i] & FLive) != 0 && _parent[i] < 0 && _owner[i] < 0)
                {
                    n++;
                }
            }

            return n;
        }
    }

    /// <summary>The node a change record entry names, or the null node when it has been released since.</summary>
    public MutableNode NodeAt(OneEngine.NodeId id) => IsLiveSlot(id.Slot, id.Generation) ? Make(id.Slot) : default;

    /// <summary>The node in a slot now, such as an entry's parent, or the null node.</summary>
    public MutableNode NodeAt(int slot) => (uint)slot < (uint)_count && IsLiveSlot(slot, _gen[slot]) ? Make(slot) : default;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal MutableNode Make(int slot) => slot < 0 ? default : new MutableNode(this, slot, _gen[slot]);

    internal static ulong Pack(int slot, int gen) => ((ulong)(uint)gen << 32) | (uint)slot;

    internal bool Alive(ulong key)
    {
        int slot = (int)(uint)key;
        return key != 0 && slot < _count && _gen[slot] == (int)(key >> 32) && (_flags[slot] & FLive) != 0;
    }

    internal ulong KeyOf(int slot) => slot < 0 ? 0 : Pack(slot, _gen[slot]);

    // ---- slots ----

    private int NewSlot(NodeKind kind, ElementNamespace ns, int name)
    {
        if ((long)_live + _pendingFree.Count >= _opt.MaxNodes)
        {
            throw new DomException(DomExceptionKind.LimitExceeded, "MaxNodes (" + _opt.MaxNodes + ") would be exceeded.");
        }

        int s = _store.AllocateSlot();
        // A new node's columns are written to the arrays themselves: AllocateSlot has marked the slot for the next page version.
        OneEngine.NodeStore store = _store;
        store.Borns[s] = _txn;
        store.Kinds[s] = (byte)kind;
        store.Namespaces[s] = (byte)ns;
        store.Flags[s] = (ushort)(FLive | (kind is NodeKind.Text or NodeKind.Comment or NodeKind.ProcessingInstruction ? F.DataSide : 0));
        store.Names[s] = name;
        store.Parents[s] = -1;
        store.Firsts[s] = -1;
        store.Lasts[s] = -1;
        store.Nexts[s] = -1;
        store.Prevs[s] = -1;
        store.AttrStarts[s] = 0;
        store.AttrCounts[s] = 0;
        store.AttrCaps[s] = 0;
        store.DataOffs[s] = 0;
        store.DataLens[s] = 0;
        store.Auxes[s] = -1;
        store.Owners[s] = -1;
        store.Heights[s] = 0;
        if (ns == ElementNamespace.Other && _uriOf is null)
        {
            // "Some other namespace" with no URI given is no namespace (URI index 0), which needs the column.
            EnsureNodeExt();
        }

        if (_uriOf is not null)
        {
            _uriOf[s] = 0;
            _pfxOf![s] = 0;
        }

        // Only a doctype has identifiers, and a slot is used again as whatever comes next.
        if (kind == NodeKind.DocumentType)
        {
            _doctypeIds?.Remove(s);
        }

        if (_refTargets is { Count: > 0 })
        {
            _refTargets.Remove(s);
        }

        if (_adoptedSpecs is { Count: > 0 })
        {
            _adoptedSpecs.Remove(s);
        }

        _live++;
        if (kind == NodeKind.Element && ns == ElementNamespace.Html && name == N.Selectedcontent)
        {
            _scEver = true;
        }

        if (kind == NodeKind.DocumentType || (kind == NodeKind.Element && (name == _atomStyle || name == _atomLink || name == _atomBase)))
        {
            _sheetNodes++;
        }

        if (_search is not null && kind == NodeKind.Element)
        {
            SearchElementCreated(s, name);
        }

        return s;
    }

    private void ComputeHeights()
    {
        var order = new List<int>(_count);
        var stack = new Stack<int>();
        stack.Push(0);
        for (int i = 1; i < _count; i++)
        {
            if (_parent[i] < 0 && _owner[i] < 0)
            {
                stack.Push(i);
            }
        }

        for (int i = 0; i < _count; i++)
        {
            if (_owner[i] >= 0)
            {
                stack.Push(i);
            }
        }

        while (stack.Count > 0)
        {
            int n = stack.Pop();
            order.Add(n);
            for (int c = _first[n]; c >= 0; c = _next[c])
            {
                stack.Push(c);
            }
        }

        for (int i = order.Count - 1; i >= 0; i--)
        {
            int n = order[i];
            int p = _parent[n];
            if (p >= 0 && _height[p] < _height[n] + 1)
            {
                _height[p] = _height[n] + 1;
            }
        }
    }

    // ---- the character pool ----

    private int PoolAdd(ReadOnlySpan<char> text)
    {
        if (_deadChars > _liveChars + PoolSlack)
        {
            CompactPool();
        }

        if (_liveChars + _detachedChars + text.Length > _opt.MaxValueStoreChars)
        {
            throw new DomException(DomExceptionKind.LimitExceeded, "MaxValueStoreChars (" + _opt.MaxValueStoreChars + ") would be exceeded.");
        }

        int off = _pool.TryReserve(text.Length);
        if (off < 0)
        {
            CompactPool();
            off = ReservePool(_pool, text.Length);
        }

        text.CopyTo(_pool.Writable(off, text.Length));
        _liveChars += text.Length;
        return off;
    }

    private static int ReservePool(CharPool pool, int length) =>
        pool.TryReserve(length) is >= 0 and int off ? off : throw new DomException(DomExceptionKind.LimitExceeded, "The character pool is full.");

    // The one value with room reserved behind it in the pool (see PoolAppend). The room counts as live while it is reserved.
    private int _growSlot = -1;
    private int _growOffset;
    private int _growLength;
    private int _growSpare;
    private int _growEpoch;

    // Appends to a node's character data in amortized constant time per character. A value at the end of the pool is extended
    // in place. One that something was stored after (parser text before a table, with a comment inside the table in between)
    // moves to the end once and takes as much spare room as it is long, so later appends do not copy it again.
    private void PoolAppend(int slot, ReadOnlySpan<char> data)
    {
        int oldLen = _dataLen[slot];
        int newLen = checked(oldLen + data.Length);
        if (_growSlot == slot && _growEpoch == _poolEpoch && _growOffset == _dataOff[slot] && _growLength == oldLen && data.Length <= _growSpare)
        {
            data.CopyTo(_pool.Writable(_dataOff[slot], newLen)[oldLen..]);
            _growLength = newLen;
            _growSpare -= data.Length;
            _dataLen[slot] = newLen;
            return;
        }

        if (_pool.CanExtend(_dataOff[slot], oldLen, data.Length))
        {
            // PoolAdd may compact the pool, which keeps values in slot order, so the new characters may not follow the old ones.
            int off = PoolAdd(data);
            if (CharPool.Follows(_dataOff[slot], oldLen, off))
            {
                _dataLen[slot] = newLen;
                return;
            }

            PoolKill(data.Length);
        }

        ReleaseSpare();
        if (_deadChars > _liveChars + PoolSlack)
        {
            CompactPool();
        }

        long room = (long)_opt.MaxValueStoreChars - _liveChars - _detachedChars - data.Length;
        if (room < 0)
        {
            throw new DomException(DomExceptionKind.LimitExceeded, "MaxValueStoreChars (" + _opt.MaxValueStoreChars + ") would be exceeded.");
        }

        int spare = (int)Math.Min(Math.Min(newLen, Math.Max(0, room - oldLen)), Array.MaxLength - (long)newLen);
        int moved = ReservePool(_pool, newLen + spare);
        Span<char> to = _pool.Writable(moved, newLen);
        _pool.AsSpan(_dataOff[slot], oldLen).CopyTo(to);
        data.CopyTo(to[oldLen..]);
        _liveChars += data.Length + spare;
        _deadChars += oldLen;
        _dataOff[slot] = moved;
        _dataLen[slot] = newLen;
        _growSlot = slot;
        _growOffset = moved;
        _growLength = newLen;
        _growSpare = spare;
        _growEpoch = _poolEpoch;
    }

    private void ReleaseSpare()
    {
        if (_growSlot >= 0 && _growEpoch == _poolEpoch)
        {
            _liveChars -= _growSpare;
            _deadChars += _growSpare;
        }

        _growSlot = -1;
    }

    // How many dead entries a store may hold on top of as many as are live before it is compacted. A compaction walks every slot, so the
    // allowance grows with their number: the walk then costs a constant amount per character or row that died, however small the live part is.
    private long PoolSlack => Math.Max(4096L, _count);

    private long AttrSlack => Math.Max(1024L, _count);

    // How often the character store was compacted; for tests that count the work.
    internal int PoolCompactions => _poolEpoch;

    private void PoolKill(int length)
    {
        _liveChars -= length;
        _deadChars += length;
    }

    // Copies the live values into a fresh pool; snapshots keep the old one.
    private void CompactPool()
    {
        var fresh = new CharPool();
        long len = 0;
        for (int s = 0; s < _count; s++)
        {
            if ((_flags[s] & FLive) == 0)
            {
                continue;
            }

            if (_kind[s] is (byte)NodeKind.Text or (byte)NodeKind.Comment or (byte)NodeKind.ProcessingInstruction)
            {
                _dataOff[s] = Move(fresh, _dataOff[s], _dataLen[s]);
                len += _dataLen[s];
            }

            int st = _attrStart[s];
            for (int k = 0; k < _attrCount[s]; k++)
            {
                int row = st + k;
                _aOff[row] = Move(fresh, _aOff[row], _aLen[row]);
                len += _aLen[row];
            }
        }

        _pool = fresh;
        _poolEpoch++;
        _liveChars = len;
        _deadChars = 0;
    }

    private int Move(CharPool to, int off, int length)
    {
        int moved = ReservePool(to, length);
        _pool.AsSpan(off, length).CopyTo(to.Writable(moved, length));
        return moved;
    }

    // ---- attribute rows ----

    private void EnsureAttrs(int extra)
    {
        long need = (long)_attrLen + extra;
        if (need > _aName.Length)
        {
            int cap = (int)Math.Min(Math.Max(need, (long)_aName.Length * 2), Array.MaxLength);
            Array.Resize(ref _store.AttrNames, cap);
            Array.Resize(ref _store.AttrFlags, cap);
            Array.Resize(ref _store.AttrValueOffs, cap);
            Array.Resize(ref _store.AttrValueLens, cap);
            if (_aExt is not null)
            {
                Array.Resize(ref _store.AttrExts, cap);
                Array.Resize(ref _store.AttrUris, cap);
                Array.Resize(ref _store.AttrPrefixes, cap);
            }

            _store.WrapRows();
        }
    }

    private void CompactAttrs()
    {
        int freshCap = (int)Math.Min(2L * _attrLive + AttrSlack + 16, Array.MaxLength);
        var freshName = new int[freshCap];
        var freshFlags = new byte[freshCap];
        var freshOff = new int[freshCap];
        var freshLen = new int[freshCap];
        int[]? freshExt = _aExt is null ? null : new int[freshCap];
        int[]? freshUri = _aExt is null ? null : new int[freshCap];
        int[]? freshPfx = _aExt is null ? null : new int[freshCap];
        int len = 0;
        for (int s = 0; s < _count; s++)
        {
            if ((_flags[s] & FLive) == 0 || _attrCount[s] == 0)
            {
                if ((_flags[s] & FLive) != 0)
                {
                    _attrStart[s] = len;
                    _attrCap[s] = 0;
                }

                continue;
            }

            Array.Copy(_aName.Read, _attrStart[s], freshName, len, _attrCount[s]);
            Array.Copy(_aFlags.Read, _attrStart[s], freshFlags, len, _attrCount[s]);
            Array.Copy(_aOff.Read, _attrStart[s], freshOff, len, _attrCount[s]);
            Array.Copy(_aLen.Read, _attrStart[s], freshLen, len, _attrCount[s]);
            if (freshExt is not null)
            {
                Array.Copy(_aExt!, _attrStart[s], freshExt, len, _attrCount[s]);
                Array.Copy(_aUri!, _attrStart[s], freshUri!, len, _attrCount[s]);
                Array.Copy(_aPfx!, _attrStart[s], freshPfx!, len, _attrCount[s]);
            }

            _attrStart[s] = len;
            _attrCap[s] = _attrCount[s];
            len += _attrCount[s];
        }

        _store.AttrNames = freshName;
        _store.AttrFlags = freshFlags;
        _store.AttrValueOffs = freshOff;
        _store.AttrValueLens = freshLen;
        _aExt = freshExt;
        _aUri = freshUri;
        _aPfx = freshPfx;
        _attrLen = len;
        _attrDead = 0;

        // Every row moved: no earlier version's rows stand.
        _store.RowsWritten = new byte[OneEngine.Tracked<int>.Blocks(freshCap)];
        _store.WrapRows();
        _rowsEpoch++;
    }

    // ---- names ----

    private int InternName(ReadOnlySpan<char> name)
    {
        int id = _names.Find(name);
        if (id >= 0)
        {
            return id;
        }

        if (_names.DynamicCount >= _opt.MaxNames)
        {
            throw new DomException(DomExceptionKind.LimitExceeded, "MaxNames (" + _opt.MaxNames + ") would be exceeded.");
        }

        return _names.Intern(name);
    }

    // ---- factories ----

    /// <summary>Makes a detached element. In the HTML namespace the name is lower-cased with ASCII case folding, as <c>createElement</c> does in an HTML document.</summary>
    /// <param name="localName">The element name.</param>
    /// <param name="ns">The namespace; HTML by default.</param>
    /// <exception cref="ArgumentNullException"><paramref name="localName"/> is null.</exception>
    /// <exception cref="DomException"><see cref="DomExceptionKind.InvalidCharacter"/> for an empty or malformed name; <see cref="DomExceptionKind.LimitExceeded"/>.</exception>
    public MutableNode CreateElement(string localName, ElementNamespace ns = ElementNamespace.Html)
    {
        ArgumentNullException.ThrowIfNull(localName);
        CheckElementName(localName);
        string n = ns == ElementNamespace.Html && !_xml ? AsciiLower(localName) : localName;
        if (CeActive)
        {
            return CreateElement(n, ns, null);
        }

        int atom = InternName(n);
        int s = NewSlot(NodeKind.Element, ns, atom);
        if (ns == ElementNamespace.Html && atom == N.Template)
        {
            int c = NewSlot(NodeKind.DocumentFragment, ElementNamespace.Html, 0);
            _aux[s] = c;
            _owner[c] = s;
        }

        return Make(s);
    }

    /// <summary>Makes a detached text node.</summary>
    /// <param name="data">The characters.</param>
    /// <exception cref="ArgumentNullException"><paramref name="data"/> is null.</exception>
    /// <exception cref="DomException"><see cref="DomExceptionKind.LimitExceeded"/>.</exception>
    public MutableNode CreateTextNode(string data) => CreateData(NodeKind.Text, data);

    /// <summary>Makes a detached comment.</summary>
    /// <param name="data">The comment's data.</param>
    /// <exception cref="ArgumentNullException"><paramref name="data"/> is null.</exception>
    /// <exception cref="DomException"><see cref="DomExceptionKind.LimitExceeded"/>.</exception>
    public MutableNode CreateComment(string data) => CreateData(NodeKind.Comment, data);

    /// <summary>Makes an empty detached document fragment.</summary>
    /// <exception cref="DomException"><see cref="DomExceptionKind.LimitExceeded"/>.</exception>
    public MutableNode CreateDocumentFragment() => Make(NewSlot(NodeKind.DocumentFragment, ElementNamespace.Html, 0));

    private MutableNode CreateData(NodeKind kind, string data)
    {
        ArgumentNullException.ThrowIfNull(data);
        CheckValue(data.Length);
        int s = NewSlot(kind, ElementNamespace.Html, 0);
        try
        {
            _dataOff[s] = PoolAdd(data);
        }
        catch
        {
            ReleaseSlotNow(s);
            throw;
        }

        _dataLen[s] = data.Length;
        return Make(s);
    }

    // A dead slot reads as an empty comment with no links, so tables the live view builds over every slot never follow stale pointers into
    // slots that have since been reused.
    private void ClearDeadSlot(int s)
    {
        OneEngine.NodeStore store = _store;
        store.MarkSlot(s);
        store.Kinds[s] = (byte)NodeKind.Comment;
        store.Parents[s] = -1;
        store.Firsts[s] = -1;
        store.Lasts[s] = -1;
        store.Nexts[s] = -1;
        store.Prevs[s] = -1;
        store.AttrCounts[s] = 0;
        store.DataLens[s] = 0;
        store.Auxes[s] = -1;
        store.Owners[s] = -1;
        _idIndexes?.Remove(s);
        _scriptPositions?.Remove(s);
        _parserScriptTexts?.Remove(s);
        _liveEpoch++;
        _structVersion++;
    }

    private void ReleaseSlotNow(int s)
    {
        ForgetFormSlot(s);
        if (HasShadowSlotState)
        {
            ForgetShadowSlot(s);
        }

        _store.ClearSlot(s);
        _flags[s] = 0;
        ClearDeadSlot(s);
        _live--;
        _free.Push(s);
    }

    private void CheckValue(int length)
    {
        if (length > _opt.MaxValueLength)
        {
            throw new DomException(DomExceptionKind.LimitExceeded, "MaxValueLength (" + _opt.MaxValueLength + ") would be exceeded.");
        }
    }

    // createElement's InvalidCharacterError.
    private static void CheckElementName(string name)
    {
        if (!XmlNames.IsValidElementLocalName(name))
        {
            throw new DomException(DomExceptionKind.InvalidCharacterError, "The string is not a valid element local name.");
        }
    }

    private static void CheckName(string name)
    {
        if (name.Length == 0)
        {
            throw new DomException(DomExceptionKind.InvalidCharacter, "A name must not be empty.");
        }

        foreach (char c in name)
        {
            if (c is '\t' or '\n' or '\f' or '\r' or ' ' or '\0' or '/' or '>' or '=')
            {
                throw new DomException(DomExceptionKind.InvalidCharacter, "The name contains a character a name cannot hold.");
            }
        }
    }

    internal static string AsciiLowerInternal(string s) => AsciiLower(s);

    internal static string AsciiLower(string s)
    {
        for (int i = 0; i < s.Length; i++)
        {
            if (s[i] is >= 'A' and <= 'Z')
            {
                return string.Create(s.Length, s, static (span, src) =>
                {
                    for (int k = 0; k < span.Length; k++)
                    {
                        char ch = src[k];
                        span[k] = ch is >= 'A' and <= 'Z' ? (char)(ch + 0x20) : ch;
                    }
                });
            }
        }

        return s;
    }

    /// <summary>Copies a subtree of a snapshot into detached nodes of this document; the ids are new.</summary>
    /// <param name="source">A node of any <see cref="Document"/> (not a document root; use its children).</param>
    /// <param name="deep">Whether to copy the descendants.</param>
    /// <exception cref="ArgumentException"><paramref name="source"/> is the null node or a document.</exception>
    /// <exception cref="DomException"><see cref="DomExceptionKind.LimitExceeded"/>.</exception>
    public MutableNode Import(Node source, bool deep = true)
    {
        bool own = CeBegin(false);
        bool copying = _copying;
        try
        {
            _copying = true;
            return ImportCore(source, deep, allRoots: false, DocSel);
        }
        finally
        {
            _copying = copying;
            CeEnd(own);
        }
    }

    // DOM importNode copies the roots of clonable hosts; the fragment parser's results keep every root the parser attached.
    private MutableNode ImportCore(Node source, bool deep, bool allRoots, RegSel ctx, bool tplCtx = false)
    {
        if (source.IsNull || source.Kind == NodeKind.Document)
        {
            throw new ArgumentException("The node must be a node of a document and not a document.", nameof(source));
        }

        if (source.Kind == NodeKind.ShadowRoot)
        {
            throw new DomException(DomExceptionKind.NotSupportedError, "A shadow root cannot be imported.");
        }

        int root = ImportShallow(source, ctx, out RegSel rootSel);
        if (deep)
        {
            var stack = new Stack<(Node Src, int Dst, RegSel Sel, bool Tpl)>();
            stack.Push((source, root, rootSel, tplCtx));
            while (stack.Count > 0)
            {
                (Node s, int d, RegSel sel, bool tpl) = stack.Pop();
                if (s.Kind == NodeKind.Element && !s.TemplateContent.IsNull && _aux[d] >= 0)
                {
                    // The content of a template belongs to an inert document, which has no registry.
                    stack.Push((s.TemplateContent, _aux[d], RegSel.Null, true));
                }
                else if (s.Kind == NodeKind.Element && !s.ShadowRoot.IsNull && (allRoots || s.ShadowRoot.Clonable) && _aux[d] < 0)
                {
                    int rd = ImportRoot(s.ShadowRoot, d, tpl, out RegSel rootRegistry);
                    stack.Push((s.ShadowRoot, rd, rootRegistry, tpl));
                }

                for (Node c = s.FirstChild; !c.IsNull; c = c.NextSibling)
                {
                    int cd = ImportShallow(c, sel, out RegSel childSel);
                    AppendRaw(d, cd);
                    stack.Push((c, cd, childSel, tpl));
                }
            }
        }

        RecomputeHeights(root);
        FireAppendedAttributesInTree(root);
        return Make(root);
    }

    // Attaches a root with the properties of an imported one to the detached host and returns it.
    private int ImportRoot(Node root, int host, bool inTemplate, out RegSel registry)
    {
        int r = NewSlot(NodeKind.ShadowRoot, ElementNamespace.Html, 0);
        _dataOff[r] = ShadowBitsOf(root) | (root.Document!.Arena.DataOff[root.Index] & ShadowBits.AvailableToInternals);
        // A declarative root made from a template with shadowrootcustomelementregistry has a null registry and keeps it (HTML 13.2.6.4.4).
        registry = DocSel;
        if (root.Document!.Arena.DataOff[root.Index] is var rb && (rb & ShadowBits.NullRegistry) != 0)
        {
            registry = RegSel.Null;
            CeSetSel(r, registry);
            CeEnsure(r).KeepNull = true;
        }
        else if (inTemplate)
        {
            // A root made inside template content takes the registry of the inert document: none.
            registry = RegSel.Null;
            CeSetSel(r, registry);
        }

        SetRefTarget(r, root.ReferenceTarget);
        SetAdoptedSpecs(r, root.AdoptedStyleSheetSpecifiers);
        _owner[r] = host;
        _aux[host] = r;
        _aux[r] = host;
        _store.Invalidate(host, OneEngine.Dirt.Boxes | OneEngine.Dirt.StyleSubtree);
        _rootCount++;
        return r;
    }

    private static int ShadowBitsOf(Node root)
    {
        int bits = ShadowBits.Declarative & (root.IsDeclarativeShadowRoot ? ~0 : 0);
        if (root.ShadowRootMode == ShadowRootMode.Closed)
        {
            bits |= ShadowBits.Closed;
        }

        if (root.DelegatesFocus)
        {
            bits |= ShadowBits.DelegatesFocus;
        }

        if (root.Clonable)
        {
            bits |= ShadowBits.Clonable;
        }

        if (root.Serializable)
        {
            bits |= ShadowBits.Serializable;
        }

        if (root.SlotAssignment == SlotAssignmentMode.Manual)
        {
            bits |= ShadowBits.Manual;
        }

        return bits;
    }

    private int ImportShallow(Node n, RegSel parentSel, out RegSel sel)
    {
        int s;
        sel = parentSel;
        switch (n.Kind)
        {
            case NodeKind.Element:
                s = Make(CreateElementAtom(n.Namespace, InternName(n.LocalName.AsSpan()))).Slot;
                if (n.HadDuplicateAttributes)
                {
                    _flags[s] |= F.DuplicateAttribute;
                }

                if (n.Namespace == ElementNamespace.Other || n.Prefix is not null)
                {
                    SetElementNamespace(s, n.NamespaceURI, n.Prefix);
                }

                bool nullMarker = false;
                ReserveAttrs(s, n.Attributes.Count);
                foreach (Attr a in n.Attributes)
                {
                    if (a.Namespace == AttributeNamespace.Other)
                    {
                        AddAttrCore(s, a.Namespace, InternName(a.LocalName.AsSpan()), a.Value, UriIndex(a.NamespaceUri), a.Prefix is null ? 0 : InternName(a.Prefix.AsSpan()) + 1);
                    }
                    else
                    {
                        AddAttrCore(s, a.Namespace, InternName(a.LocalName.AsSpan()), a.Value);
                    }

                    if (n.Namespace == ElementNamespace.Html && a.Namespace == AttributeNamespace.None && a.LocalName == "customelementregistry")
                    {
                        nullMarker = true;
                    }
                }

                // The parser gives an element with a customelementregistry attribute a null registry, and its descendants inherit it (HTML 4.13.6).
                if (nullMarker)
                {
                    sel = RegSel.Null;
                }

                if (_ceRegistry is not null || !IsDocDefault(sel))
                {
                    CeFinishCreatedFromMarkup(s, n.Namespace == ElementNamespace.Html ? n.GetAttribute("is") : null, sel);
                    if (nullMarker)
                    {
                        CeEnsure(s).KeepNull = true;
                    }
                }

                break;
            case NodeKind.Text:
            case NodeKind.Comment:
            case NodeKind.ProcessingInstruction:
                s = NewSlot(n.Kind, ElementNamespace.Html, n.Kind == NodeKind.ProcessingInstruction ? InternName(n.LocalName.AsSpan()) : 0);
                ReadOnlySpan<char> data = n.Data;
                CheckValue(data.Length);
                _dataOff[s] = PoolAdd(data);
                _dataLen[s] = data.Length;
                break;
            case NodeKind.DocumentType:
                s = NewSlot(NodeKind.DocumentType, ElementNamespace.Html, InternName(n.LocalName.AsSpan()));
                (_doctypeIds ??= [])[s] = (n.PublicId, n.SystemId);
                break;
            default:
                s = NewSlot(NodeKind.DocumentFragment, ElementNamespace.Html, 0);
                break;
        }

        return s;
    }

    private int CreateElementAtom(ElementNamespace ns, int atom)
    {
        int s = NewSlot(NodeKind.Element, ns, atom);
        if (ns == ElementNamespace.Html && atom == N.Template)
        {
            int c = NewSlot(NodeKind.DocumentFragment, ElementNamespace.Html, 0);
            _aux[s] = c;
            _owner[c] = s;
        }

        return s;
    }

    /// <summary>Copies a node of this document into a detached node (DOM <c>cloneNode</c>).</summary>
    /// <param name="node">The node to copy.</param>
    /// <param name="deep">Whether to copy the descendants.</param>
    /// <exception cref="DomException"><see cref="DomExceptionKind.WrongDocument"/>, <see cref="DomExceptionKind.StaleNode"/>, <see cref="DomExceptionKind.LimitExceeded"/>.</exception>
    public MutableNode CloneNode(MutableNode node, bool deep = false)
    {
        bool own = CeBegin(false);
        try
        {
            return CloneNodeCore(node, deep, RegSel.Null);
        }
        finally
        {
            CeEnd(own);
        }
    }

    // forSelectedContent leaves out what the clone of an option's child for a selectedcontent excludes (HTML 4.10.7): such nodes are
    // never made, so no step hears of them.
    private MutableNode CloneNodeCore(MutableNode node, bool deep, RegSel fallback, bool forSelectedContent = false)
    {
        int src = Check(node);
        if (_kind[src] == (byte)NodeKind.ShadowRoot)
        {
            throw new DomException(DomExceptionKind.NotSupportedError, "A shadow root cannot be cloned.");
        }

        int root = CloneShallow(src);
        CeCloneRegistry(src, root, fallback);
        if (TracksTemplateDocument && CeInTemplateContent(src))
        {
            // A copy made inside the template contents owner document stays in it until it is inserted elsewhere.
            CeEnsure(root).TemplateDocument = true;
        }

        var stack = new Stack<(int Src, int Dst, bool Children, RegSel Fallback)>();
        stack.Push((src, root, deep, fallback));
        while (stack.Count > 0)
        {
            (int s, int d, bool children, RegSel fb) = stack.Pop();
            if (_aux[s] >= 0 && _aux[d] >= 0 && _kind[_aux[s]] == (byte)NodeKind.DocumentFragment)
            {
                stack.Push((_aux[s], _aux[d], children, RegSel.Null));
            }

            // DOM 4.5: a shadow host whose root is clonable gets a clonable root with the same properties, and the root's children are cloned
            // whether or not the subtree is (the copy is shallow only for the light tree).
            int sr = RootOfHost(s);
            if (sr >= 0 && (_dataOff[sr] & ShadowBits.Clonable) != 0 && RootOfHost(d) < 0)
            {
                int rd = NewSlot(NodeKind.ShadowRoot, ElementNamespace.Html, 0);
                _dataOff[rd] = _dataOff[sr] | ShadowBits.Clonable;
                SetRefTarget(rd, RefTargetOf(sr));
                SetAdoptedSpecs(rd, AdoptedSpecsOf(sr));
                _owner[rd] = d;
                _aux[d] = rd;
                _aux[rd] = d;
                _rootCount++;
                CeCloneRootRegistry(sr, rd);
                stack.Push((sr, rd, true, RegSel.Null));
            }

            if (!children)
            {
                continue;
            }

            // An element that keeps a null registry stops the fallback for its descendants (DOM 4.5 "clone a node", childFallbackRegistry).
            RegSel childFallback = _kind[s] == (byte)NodeKind.Element && CeGet(s) is { Mode: RegMode.Null, KeepNull: true } ? RegSel.Null : fb;
            for (int c = _first[s]; c >= 0; c = _next[c])
            {
                if (forSelectedContent && ScExcluded(this, c))
                {
                    continue;
                }

                int cd = CloneShallow(c);
                CeCloneRegistry(c, cd, childFallback);
                AppendRaw(d, cd);
                stack.Push((c, cd, true, childFallback));
            }
        }

        // The copy was built top-down, so the heights its parents got while it grew are too small; the depth check relies on upper bounds.
        RecomputeHeights(root);
        if (_hooks is not null)
        {
            FireCloning(src, root, deep, forSelectedContent);
        }

        return Make(root);
    }

    private int CloneShallow(int s)
    {
        int d;
        switch ((NodeKind)_kind[s])
        {
            case NodeKind.Element:
                d = CreateElementAtom((ElementNamespace)_ns[s], _name[s]);
                _flags[d] |= (ushort)(_flags[s] & (FIntegration | F.DuplicateAttribute));
                if (_uriOf is not null)
                {
                    _uriOf[d] = _uriOf[s];
                    _pfxOf![d] = _pfxOf[s];
                }

                ReserveAttrs(d, _attrCount[s]);
                for (int k = 0; k < _attrCount[s]; k++)
                {
                    AttrRec r = AttrRecAt(_attrStart[s] + k);
                    if (r.Ns == AttributeNamespace.Other)
                    {
                        AddAttrCore(d, r.Ns, r.Name, _pool.AsSpan(r.Off, r.Len), _aUri![_attrStart[s] + k], _aPfx![_attrStart[s] + k]);
                    }
                    else
                    {
                        AddAttrCore(d, r.Ns, r.Name, _pool.AsSpan(r.Off, r.Len));
                    }
                }

                break;
            case NodeKind.Text:
            case NodeKind.Comment:
            case NodeKind.ProcessingInstruction:
                d = NewSlot((NodeKind)_kind[s], ElementNamespace.Html, _name[s]);
                _dataOff[d] = PoolAdd(_pool.AsSpan(_dataOff[s], _dataLen[s]));
                _dataLen[d] = _dataLen[s];
                _flags[d] |= (ushort)(_flags[s] & FCData);
                break;
            case NodeKind.DocumentType:
                d = NewSlot(NodeKind.DocumentType, ElementNamespace.Html, _name[s]);
                (_doctypeIds ??= [])[d] = _doctypeIds.TryGetValue(s, out (string, string) ids) ? ids : (string.Empty, string.Empty);
                break;
            default:
                d = NewSlot(NodeKind.DocumentFragment, ElementNamespace.Html, 0);
                break;
        }

        return d;
    }

    // Appends without validation or change tracking, to a node nothing has seen yet.
    private void AppendRaw(int parent, int child)
    {
        _parent[child] = parent;
        int last = _last[parent];
        _prev[child] = last;
        if (last >= 0)
        {
            _next[last] = child;
        }
        else
        {
            _first[parent] = child;
        }

        _last[parent] = child;
        if (_height[parent] < _height[child] + 1)
        {
            _height[parent] = _height[child] + 1;
        }
    }

    /// <summary>
    /// Parses markup with the HTML fragment parsing algorithm in the context of <paramref name="context"/> and returns a detached
    /// fragment holding the nodes (scripts stay inert text).
    /// </summary>
    /// <param name="html">The markup.</param>
    /// <param name="context">The element the fragment would be the content of.</param>
    /// <exception cref="ArgumentNullException"><paramref name="html"/> is null.</exception>
    /// <exception cref="DomException"><see cref="DomExceptionKind.WrongDocument"/>, <see cref="DomExceptionKind.StaleNode"/>, <see cref="DomExceptionKind.HierarchyRequest"/> when the context is not an element; <see cref="DomExceptionKind.LimitExceeded"/>.</exception>
    /// <exception cref="HtmlLimitExceededException">The markup exceeds <see cref="MutableDocumentOptions.FragmentLimits"/>.</exception>
    public MutableNode ParseFragment(string html, MutableNode context) => ParseFragment(html, context, false);

    /// <summary>
    /// <see cref="ParseFragment(string, MutableNode)"/> with the parser's "allow declarative shadow roots" flag: false for <c>innerHTML</c>
    /// and its relatives, true for <c>setHTMLUnsafe</c> and <c>parseHTMLUnsafe</c> (HTML 13.4, the fragment parsing algorithm). With it set, a
    /// <c>template shadowrootmode</c> below the top level of the fragment becomes a shadow root of the element it sits in.
    /// </summary>
    /// <param name="html">The markup.</param>
    /// <param name="context">The element the fragment would be the content of.</param>
    /// <param name="declarativeShadowRoots">The flag.</param>
    /// <exception cref="ArgumentNullException"><paramref name="html"/> is null.</exception>
    /// <exception cref="DomException">As for <see cref="ParseFragment(string, MutableNode)"/>.</exception>
    public MutableNode ParseFragment(string html, MutableNode context, bool declarativeShadowRoots)
    {
        ArgumentNullException.ThrowIfNull(html);
        int c = Check(context);
        if (_kind[c] != (byte)NodeKind.Element)
        {
            throw new DomException(DomExceptionKind.HierarchyRequest, "The context must be an element.");
        }

        return ParseFragmentCore(html, c, declarativeShadowRoots, CeContextSel(c));
    }

    // The registry the parser gives the new elements: the one looked up for the node the markup goes into (HTML 13.4 step "create an element given ... the result of looking up a custom element registry given target").
    // The content of a template belongs to an inert document, so its elements have a null registry.
    private RegSel CeContextSel(int c) => (_ceData is null && _ceRegistry is null && _ceDocMode == RegMode.Global) ? RegSel.Global : CeIsHtml(c, "template") || CeInTemplateContent(c) ? RegSel.Null : CeSelOf(c);

    private ParseOptions? _fragmentOptions;
    private ParseOptions? _fragmentOptionsDeclarative;

    // For a context element, the element's own attribute decides, however it was made and whatever it was parsed with (HTML 13.2.6, "HTML
    // integration point"). The flag the parser keeps is for the elements on its stack.
    private bool IsAnnotationIntegrationPoint(int c)
    {
        if (_ns[c] != (byte)ElementNamespace.MathMl || _name[c] != N.AnnotationXml)
        {
            return false;
        }

        int atom = _names.Find("encoding");
        int row = atom < 0 ? -1 : FindAttr(c, AttributeNamespace.None, atom);
        if (row < 0)
        {
            return false;
        }

        AttrRec a = AttrRecAt(row);
        return TreeBuilder.IsHtmlEncoding(_pool.AsSpan(a.Off, a.Len));
    }

    private MutableNode ParseFragmentCore(string html, int c, bool declarativeShadowRoots, RegSel registry)
    {
        bool tplCtx = (_ceData is not null || _ceRegistry is not null) && (CeIsHtml(c, "template") || CeInTemplateContent(c));

        bool inForm = false;
        for (int p = c; p >= 0; p = _parent[p])
        {
            if (_kind[p] == (byte)NodeKind.Element && _ns[p] == (byte)ElementNamespace.Html && _name[p] == N.Form)
            {
                inForm = true;
                break;
            }
        }

        var fc = new FragmentContext((ElementNamespace)_ns[c], _names.NameOf(_name[c]), inForm, IsAnnotationIntegrationPoint(c), _mode);
        // The options are the same for every call unless the shadow-host probe was replaced, so they are made once per setting.
        ref ParseOptions? cached = ref declarativeShadowRoots ? ref _fragmentOptionsDeclarative : ref _fragmentOptions;
        if (cached is null || !ReferenceEquals(cached.CustomElementDisablesShadow, CustomElementDisablesShadow))
        {
            cached = new ParseOptions { Limits = _opt.FragmentLimits, ScriptingEnabled = _scripting, DeclarativeShadowRoots = declarativeShadowRoots, CustomElementDisablesShadow = CustomElementDisablesShadow };
        }

        // Parsed markup is not a copy, also when a step of a copy sets it.
        bool copying = _copying;
        _copying = false;
        try
        {
            return TakeFragment(html, fc, cached, registry, tplCtx);
        }
        finally
        {
            _copying = copying;
        }
    }

    // A node named as a child or reference child. One from another document is simply not a child of anything here, so it is a
    // NotFoundError, not a WrongDocumentError (DOM 4.2.3 "pre-remove", "ensure pre-insertion validity" step 3).
    internal int CheckChild(MutableNode node)
    {
        if (!node.IsNull && !ReferenceEquals(node.Document, this))
        {
            throw new DomException(DomExceptionKind.NotFoundError, "The node belongs to another document, so it is not a child of this node.");
        }

        return Check(node);
    }

    internal int Check(MutableNode node) =>
        ReferenceEquals(node.Document, this) && IsLiveSlot(node.RawSlot, node.Generation) ? node.RawSlot : Refuse(node);

    // Whether a slot still holds the node of this generation. The slot of a handle is never negative.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool IsLiveSlot(int slot, int generation) => slot < _count && _gen[slot] == generation && (_flags[slot] & FLive) != 0;

    // Kept apart from Check so that the usual case stays small.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private int Refuse(MutableNode node)
    {
        if (node.IsNull)
        {
            throw new ArgumentException("The node is the null node.", nameof(node));
        }

        if (!ReferenceEquals(node.Document, this))
        {
            throw new DomException(DomExceptionKind.WrongDocument, "The node belongs to another MutableDocument; use Import.");
        }

        throw new DomException(DomExceptionKind.StaleNode, "The node was released.");
    }
}

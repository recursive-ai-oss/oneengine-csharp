using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Threading;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Parsing;

namespace RecursiveAI.OneHtml.Mutation;

// The version a page shows: a copy of the working tree's columns numbered by slot, so that a node keeps its index from one version to the
// next. The page gives a version back once nothing reads it, and the next one is written into the same arrays, unless a caller of
// Snapshot() was handed it too.
public sealed partial class MutableDocument
{
    // Set by the first version made for a page.
    private bool _followed;

    // The last version whose commit may have changed which element an id names.
    private long _idsVersion;

    // The version of the last commit that may have changed the slot assignments, or what else ShadowData holds.
    private long _slottingVersion;

    // The version of the latest commit, if it was made.
    internal WorkingSnapshot? LatestVersion => _latest;

    internal WorkingSnapshot PageVersion(SlotColumns? spare, WorkingSnapshot? previous, CancellationToken ct)
    {
        if (_dirty)
        {
            throw new InvalidOperationException("Edits are pending; commit them before taking a snapshot.");
        }

        // From here on Snapshot() numbers by slot too, so nothing is patched from an earlier one in tree order.
        _followed = true;
        _patchBasis = null;
        _patchChanges = null;

        // What a caller of Snapshot() holds is the page's version too.
        if (_latest is { } current)
        {
            return current;
        }

        // A version has room for a few more nodes than there are slots, read as free slots are: the versions of a document that is
        // changing then mostly have the same node count, and the maps between them can be shared and written again.
        int slots = _count, n = RoundedCount(slots);
        SlotColumns c = spare ?? new SlotColumns();
        bool withFacts = !LiveSerializable();
        long build = ++_builds;
        Harvest(_store.Written, ref _slotStamps, build);
        Harvest(_store.RowsWritten, ref _rowStamps, build);
        bool patch = CanPatch(c, slots, n, withFacts);
        if (!patch)
        {
            c.Fit(n);
        }
        else
        {
            c.Reuse();
        }

        c.FitRows(_attrLen);
        Arena a = c.Arena;
        a.Count = n;

        a.Uris = null;
        a.NodeUri = a.NodePrefix = a.AttrUri = a.AttrPrefix = null;
        a.RefTargets?.Clear();
        a.AdoptedSpecs?.Clear();
        a.ParserForms = _parserForms;

        // What these arrays hold is an earlier version of this document: only what was written since is written again.
        if (patch)
        {
            Patch(c, slots, ct);
            PatchedVersions++;
        }
        else
        {
            Rewrite(c, slots, n, withFacts, ct);
        }

        a.AttrTotal = _attrLen;
        a.MovedAttributeRows = _attrLen - _attrLive;
        c.Of = this;
        c.BuiltAt = build;
        c.Slots = slots;
        c.Rows = _attrLen;
        c.PoolEpoch = _poolEpoch;
        c.RowsEpoch = _rowsEpoch;

        int documentElement = -1, doctype = -1;
        for (int child = _first[0]; child >= 0; child = _next[child])
        {
            var kind = (NodeKind)_kind[child];
            if (documentElement < 0 && kind == NodeKind.Element)
            {
                documentElement = child;
            }

            if (doctype < 0 && kind == NodeKind.DocumentType)
            {
                doctype = child;
            }
        }

        a.SideChunks = _pool.Chunks;
        bool isFragment = _kind[0] == (byte)NodeKind.DocumentFragment;
        (string publicId, string systemId) = doctype >= 0 ? DoctypeIdsOf(doctype) : (string.Empty, string.Empty);
        CustomElementFacts? facts = withFacts ? CeVersionFacts(c, n) : null;

        var document = new Document(a, NamesForSnapshot(), s_emptySource, _mode, isFragment, documentElement, doctype, publicId, systemId, [])
        {
            ScriptingEnabled = _scripting,
            ContentLanguage = _contentLanguage,
            SlotOrdered = true,
            Recycled = true,
            ManualSlotAssignments = _manualLists is { Count: > 0 } ? LiveManualAssignments() : null,
            CustomFacts = facts,
            IsXmlContent = _xml,
            IsXmlTree = _xml,
        };
        if (previous is { Columns: { } before } && before.Arena.Count == n && a.SameLinks(before.Arena))
        {
            document.InheritOrder(previous.Document);
            if (a.Ns.AsSpan(0, n).SequenceEqual(before.Arena.Ns.AsSpan(0, n)))
            {
                document.InheritStructure(previous.Document);
            }
        }

        // The table of ids holds as long as no commit since that version can have changed it.
        if (previous is { Columns: not null } && previous.Version >= _idsVersion)
        {
            document.InheritIds(previous.Document);
        }

        if (_rootCount > 0 && _manualOf is not { Count: > 0 } && _manualLists is not { Count: > 0 }
            && previous is { Columns: not null } && previous.Version >= _slottingVersion)
        {
            document.InheritShadow(previous.Document);
        }

        return _latest = new WorkingSnapshot(this, _version, document, c.IndexOfSlot, c.Keys, _poolEpoch) { Columns = c };
    }

    // The page versions built so far, and for each block of slots and of attribute rows the last build that found it written.
    private long _builds;
    private long[] _slotStamps = [];
    private long[] _rowStamps = [];

    private const int Block = 1 << OneEngine.Tracked<int>.Shift;

    // For tests: the latest version again, written whole into new arrays.
    internal WorkingSnapshot WholeColumns()
    {
        WorkingSnapshot latest = _latest!;
        _latest = null;
        try
        {
            return PageVersion(null, null, default);
        }
        finally
        {
            _latest = latest;
        }
    }

    // For tests: how many versions were written over an earlier one.
    internal int PatchedVersions { get; private set; }

    private static void Harvest(byte[] written, ref long[] stamps, long build)
    {
        if (stamps.Length < written.Length)
        {
            Array.Resize(ref stamps, written.Length);
        }

        for (int i = 0; ; i++)
        {
            int at = written.AsSpan(i).IndexOf((byte)1);
            if (at < 0)
            {
                return;
            }

            i += at;
            written[i] = 0;
            stamps[i] = build;
        }
    }

    // Whether the arrays hold a version of this document that writing the marked blocks again brings up to date, at less cost than writing
    // the whole. The namespace columns are not marked, so a document that uses namespaces of its own is always written whole.
    private bool CanPatch(SlotColumns c, int slots, int n, bool withFacts)
    {
        if (!ReferenceEquals(c.Of, this) || c.Arena.Count != n || c.PoolEpoch != _poolEpoch || c.RowsEpoch != _rowsEpoch
            || _uriOf is not null || _uris.Count > 1 || (c.Undefined is not null) != withFacts)
        {
            return false;
        }

        int blocks = (slots + Block - 1) / Block, written = 0;
        foreach (long stamp in _slotStamps.AsSpan(0, blocks))
        {
            written += stamp > c.BuiltAt ? 1 : 0;
        }

        return written <= (blocks / 4) + 2;
    }

    private void Rewrite(SlotColumns c, int slots, int n, bool withFacts, CancellationToken ct)
    {
        // Arrays that last held a tree of this document written alone are blank but for the places that tree took.
        bool blankButPlaced = ReferenceEquals(c.Of, this) && c.BlankFrom >= 0;
        int blankFrom = c.BlankFrom;
        c.BlankFrom = -1;

        // Nothing is to be read from arrays left half written.
        c.Of = null;
        Arena a = c.Arena;
        c.Roots.Clear();
        c.Undefined = withFacts ? new ulong[(n + 63) / 64] : null;
        Stack<int> outside = c.Walk;
        outside.Clear();
        // A page that rewrites its content keeps far more slots outside the tree (free, or dropped and not yet released) than in it. Then
        // every place is blanked at once and only the tree is written; otherwise the columns are copied as blocks and the rest is blanked.
        if (CollectTree(c, slots / SparseShare) is { } tree)
        {
            SparseVersions++;
            // Blanking what the last version placed costs what that tree did, not what the slots do.
            if (blankButPlaced)
            {
                foreach (int s in c.Placed)
                {
                    Blank(c, s);
                }

                if (n > blankFrom)
                {
                    BlankAbove(a, blankFrom, n);
                    c.IndexOfSlot.AsSpan(blankFrom, n - blankFrom).Fill(-1);
                    c.Keys.AsSpan(blankFrom, n - blankFrom).Clear();
                }

                SparseReuses++;
            }
            else
            {
                // Arrays made just now hold zeros: only what a free slot reads as otherwise is written.
                BlankAbove(a, 0, n, zeroed: c.Fresh);
                c.IndexOfSlot.AsSpan().Fill(-1);
                c.Keys.AsSpan().Clear();
                blankFrom = n;
            }

            c.Placed.Clear();
            c.Placed.AddRange(tree);
            c.BlankFrom = Math.Max(blankFrom, n);

            foreach (int s in tree)
            {
                CopyNode(a, s);
            }

            a.Parent[0] = a.Next[0] = a.Prev[0] = -1;
            FillSlots(c, CollectionsMarshal.AsSpan(tree), slots, outside, ct);
        }
        else
        {
            _kind.AsSpan(0, slots).CopyTo(a.Kind);
            _ns.AsSpan(0, slots).CopyTo(a.Ns);
            _name.AsSpan(0, slots).CopyTo(a.Name);
            _parent.AsSpan(0, slots).CopyTo(a.Parent);
            _first.AsSpan(0, slots).CopyTo(a.First);
            _last.AsSpan(0, slots).CopyTo(a.Last);
            _next.AsSpan(0, slots).CopyTo(a.Next);
            _prev.AsSpan(0, slots).CopyTo(a.Prev);
            a.Parent[0] = a.Next[0] = a.Prev[0] = -1;
            FillSlots(c, default, slots, outside, ct);
            c.IndexOfSlot.AsSpan(slots).Fill(-1);
            c.Keys.AsSpan(slots).Clear();
            BlankAbove(a, slots, n);
            BlankOutside(c, outside);
        }

        CopyAttrColumns(c, 0, _attrLen);
    }

    private void Patch(SlotColumns c, int slots, CancellationToken ct)
    {
        long since = c.BuiltAt;
        // Holds again once the patch is whole.
        int blankFrom = c.BlankFrom;
        c.BlankFrom = -1;
        c.Of = null;
        Arena a = c.Arena;
        Stack<int> walk = c.Walk;
        List<int> inTree = c.Tree;
        walk.Clear();
        inTree.Clear();
        c.ForgetSeen();
        for (int block = 0; block * Block < slots; block++)
        {
            if (_slotStamps[block] <= since)
            {
                continue;
            }

            for (int s = block * Block, end = Math.Min(s + Block, slots); s < end; s++)
            {
                walk.Push(s);
            }
        }

        int placed = 0;
        while (walk.TryPop(out int s))
        {
            if (c.WasSeen(s))
            {
                continue;
            }

            if ((++placed & 16383) == 0)
            {
                ct.ThrowIfCancellationRequested();
            }

            bool was = c.IndexOfSlot[s] >= 0;
            bool now = InTree(c, s);
            c.See(s);
            int oldContent = a.Kind[s] == (byte)NodeKind.Element ? a.Aux[s] : -1;
            int content = _kind[s] == (byte)NodeKind.Element ? _aux[s] : -1;

            // A node that entered or left the tree takes what is under it along, though none of that was written.
            if (was != now)
            {
                for (int child = _first[s]; child >= 0; child = _next[child])
                {
                    walk.Push(child);
                }
            }

            if (was != now || oldContent != content)
            {
                if (content >= 0)
                {
                    walk.Push(content);
                }

                if (oldContent >= 0 && oldContent != content)
                {
                    walk.Push(oldContent);
                }
            }

            if (now)
            {
                CopyNode(a, s);
                c.IndexOfSlot[s] = s;
                inTree.Add(s);
            }
            else
            {
                Blank(c, s);
            }
        }

        a.Parent[0] = a.Next[0] = a.Prev[0] = -1;
        if (inTree.Count > 0)
        {
            // No root of another tree is among them.
            FillSlots(c, CollectionsMarshal.AsSpan(inTree), slots, walk, ct);
        }

        // The tables of shadow roots are not columns, and are filled anew.
        foreach (int root in c.Roots)
        {
            if (c.IndexOfSlot[root] >= 0 && _kind[root] == (byte)NodeKind.ShadowRoot)
            {
                a.SetRefTarget(root, RefTargetOf(root));
                a.SetAdoptedSpecs(root, AdoptedSpecsOf(root));
            }
        }

        // Rows that are new, and blocks of rows written since.
        int rows = _attrLen, kept = Math.Min(c.Rows, rows);
        for (int from = 0; from < kept; from += Block)
        {
            if (_rowStamps[from / Block] > since)
            {
                CopyAttrColumns(c, from, Math.Min(from + Block, kept));
            }
        }

        CopyAttrColumns(c, kept, rows);

        // What the patch placed counts as taken too. The list is dropped once blanking by it would cost as much as blanking everything.
        if (blankFrom >= 0 && c.Placed.Count + inTree.Count <= blankFrom)
        {
            c.Placed.AddRange(inTree);
            c.BlankFrom = blankFrom;
        }
    }

    // Whether the node is in the document's tree, shadow trees and template contents included.
    private bool InTree(SlotColumns c, int s)
    {
        while (true)
        {
            // What was placed already has its answer.
            if (c.WasSeen(s))
            {
                return c.IndexOfSlot[s] >= 0;
            }

            int parent = _parent[s];
            if (parent >= 0)
            {
                s = parent;
                continue;
            }

            if (s == 0)
            {
                return true;
            }

            int owner = _owner[s];
            if (owner < 0 || _aux[owner] != s || _kind[owner] != (byte)NodeKind.Element)
            {
                return false;
            }

            s = owner;
        }
    }

    private void CopyNode(Arena a, int s)
    {
        a.Kind[s] = _kind[s];
        a.Ns[s] = _ns[s];
        a.Name[s] = _name[s];
        a.Parent[s] = _parent[s];
        a.First[s] = _first[s];
        a.Last[s] = _last[s];
        a.Next[s] = _next[s];
        a.Prev[s] = _prev[s];
    }

    // The next multiple of a sixteenth or less of the count: at least 16.
    private static int RoundedCount(int slots)
    {
        int step = Math.Max(16, 1 << BitOperations.Log2((uint)Math.Max(slots >> 4, 1)));
        return (int)Math.Min((slots + (long)step - 1) / step * step, Array.MaxLength);
    }

    // The places above the last slot read as free slots do.
    private static void BlankAbove(Arena a, int slots, int n, bool zeroed = false)
    {
        int more = n - slots;
        a.Kind.AsSpan(slots, more).Fill((byte)NodeKind.Comment);
        a.Parent.AsSpan(slots, more).Fill(-1);
        a.First.AsSpan(slots, more).Fill(-1);
        a.Last.AsSpan(slots, more).Fill(-1);
        a.Next.AsSpan(slots, more).Fill(-1);
        a.Prev.AsSpan(slots, more).Fill(-1);
        a.Aux.AsSpan(slots, more).Fill(-1);
        if (zeroed)
        {
            return;
        }

        a.Ns.AsSpan(slots, more).Clear();
        a.Flags.AsSpan(slots, more).Clear();
        a.Name.AsSpan(slots, more).Clear();
        a.AttrStart.AsSpan(slots, more).Clear();
        a.AttrCount.AsSpan(slots, more).Clear();
        a.DataOff.AsSpan(slots, more).Clear();
        a.DataLen.AsSpan(slots, more).Clear();
    }

    // The tree is written alone when it takes no more than one slot in this many.
    private const int SparseShare = 4;

    // For tests: how many versions were written from the tree alone, and how many of those over an earlier one of that kind.
    internal int SparseVersions { get; private set; }

    internal int SparseReuses { get; private set; }

    // The document's tree, shadow trees and template contents included; null when it has more than <paramref name="most"/> nodes.
    private List<int>? CollectTree(SlotColumns c, int most)
    {
        List<int> tree = c.Tree;
        tree.Clear();
        tree.Add(0);
        for (int i = 0; i < tree.Count; i++)
        {
            int s = tree[i];
            for (int child = _first[s]; child >= 0; child = _next[child])
            {
                tree.Add(child);
            }

            if (_kind[s] == (byte)NodeKind.Element && _aux[s] >= 0)
            {
                tree.Add(_aux[s]);
            }

            if (tree.Count > most)
            {
                return null;
            }
        }

        return tree;
    }

    // The columns that depend on the node's kind, and the maps between slots and keys, of the slots in <paramref name="only"/> or, when it is
    // empty, of all <paramref name="n"/>; the roots of the trees outside the document go to <paramref name="outside"/>.
    private void FillSlots(SlotColumns c, ReadOnlySpan<int> only, int n, Stack<int> outside, CancellationToken ct)
    {
        Arena a = c.Arena;
        ReadOnlySpan<byte> kinds = _kind.AsSpan(0, n);
        ReadOnlySpan<ushort> source = _flags.AsSpan(0, n);
        ReadOnlySpan<int> parent = _parent.AsSpan(0, n), aux = _aux.AsSpan(0, n), owner = _owner.AsSpan(0, n), gen = _gen.AsSpan(0, n);
        ReadOnlySpan<int> attrStart = _attrStart.AsSpan(0, n), attrCount = _attrCount.AsSpan(0, n), dataOff = _dataOff.AsSpan(0, n), dataLen = _dataLen.AsSpan(0, n);
        Span<ushort> flags = a.Flags.AsSpan(0, n);
        Span<int> toAux = a.Aux.AsSpan(0, n), toStart = a.AttrStart.AsSpan(0, n), toCount = a.AttrCount.AsSpan(0, n);
        Span<int> toOff = a.DataOff.AsSpan(0, n), toLen = a.DataLen.AsSpan(0, n), name = a.Name.AsSpan(0, n);
        Span<int> index = c.IndexOfSlot.AsSpan(0, n);
        Span<ulong> key = c.Keys.AsSpan(0, n);
        ulong[]? undefined = c.Undefined;
        int[]? uriOf = _uriOf;
        int visits = only.IsEmpty ? kinds.Length : only.Length;
        for (int i = 0; i < visits; i++)
        {
            if ((i & 16383) == 16383)
            {
                ct.ThrowIfCancellationRequested();
            }

            int s = only.IsEmpty ? i : only[i];
            var kind = (NodeKind)kinds[s];
            index[s] = s;
            key[s] = Pack(s, gen[s]);
            var bits = (ushort)(F.Synthesized | (source[s] & (F.StyleAttributeIgnored | FIntegration)));
            int x = -1, start = 0, count = 0, off = 0, len = 0;
            if (kind == NodeKind.Element)
            {
                x = aux[s];
                start = attrStart[s];
                count = attrCount[s];
                if (uriOf is not null && (_ns[s] == (byte)ElementNamespace.Other || _pfxOf![s] != 0))
                {
                    a.Uris ??= _uris.ToArray();
                    if (_ns[s] == (byte)ElementNamespace.Other)
                    {
                        a.NodeUri ??= new int[a.Kind.Length];
                        a.NodeUri[s] = uriOf[s];
                    }

                    if (_pfxOf![s] != 0)
                    {
                        a.NodePrefix ??= new int[a.Kind.Length];
                        a.NodePrefix[s] = _pfxOf[s];
                    }
                }
            }
            else if (kind is NodeKind.Text or NodeKind.Comment or NodeKind.ProcessingInstruction)
            {
                bits |= F.DataSide;
                off = dataOff[s];
                len = dataLen[s];
                if (kind != NodeKind.ProcessingInstruction)
                {
                    name[s] = 0;
                }
            }
            else if (kind == NodeKind.ShadowRoot)
            {
                c.Roots.Add(s);
                x = owner[s];
                off = dataOff[s];
                name[s] = 0;
                a.SetRefTarget(s, RefTargetOf(s));
                a.SetAdoptedSpecs(s, AdoptedSpecsOf(s));
            }
            else if (kind != NodeKind.DocumentType)
            {
                name[s] = 0;
            }

            if (undefined is not null)
            {
                // The state of an element that has no data of its own (see CeVersionFacts).
                if (kind == NodeKind.Element && _ns[s] == (byte)ElementNamespace.Html && CeIsCustomName(_name[s]))
                {
                    undefined[s >> 6] |= 1UL << s;
                }
                else
                {
                    undefined[s >> 6] &= ~(1UL << s);
                }
            }

            flags[s] = bits;
            toAux[s] = x;
            toStart[s] = start;
            toCount[s] = count;
            toOff[s] = off;
            toLen[s] = len;

            // A template's contents and a shadow root have no parent and are reached from their element.
            if (parent[s] < 0 && s != 0 && (owner[s] < 0 || aux[owner[s]] != s))
            {
                outside.Push(s);
            }
        }
    }

    // Rows of the attribute table, where the working tree has them, rows no element uses among them.
    private void CopyAttrColumns(SlotColumns c, int start, int end)
    {
        int count = end - start;
        Arena a = c.Arena;
        _aName.AsSpan(start, count).CopyTo(a.AName.AsSpan(start));
        _aOff.AsSpan(start, count).CopyTo(a.AValOff.AsSpan(start));
        _aLen.AsSpan(start, count).CopyTo(a.AValLen.AsSpan(start));

        // A version's row says the namespace and that the value is in the side store, quoted.
        ReadOnlySpan<byte> from = _aFlags.AsSpan(start, count);
        Span<byte> to = a.AFlags.AsSpan(start, count);
        byte kept = AF.Ext | AF.NsMask, set = (byte)(AF.ValueSide | (byte)AttributeQuote.DoubleQuoted);
        int i = 0;
        if (Vector.IsHardwareAccelerated)
        {
            for (; i <= count - Vector<byte>.Count; i += Vector<byte>.Count)
            {
                ((new Vector<byte>(from[i..]) & new Vector<byte>(kept)) | new Vector<byte>(set)).CopyTo(to[i..]);
            }
        }

        for (; i < count; i++)
        {
            to[i] = (byte)((from[i] & kept) | set);
        }

        if (_aExt is null)
        {
            return;
        }

        for (int row = start; row < end; row++)
        {
            if ((from[row - start] & AF.Ext) != 0)
            {
                a.Uris ??= _uris.ToArray();
                a.AttrUri ??= new int[a.AName.Length];
                a.AttrPrefix ??= new int[a.AName.Length];
                a.AttrUri[row] = _aUri![row];
                a.AttrPrefix[row] = _aPfx![row];
            }
        }
    }

    private void BlankOutside(SlotColumns c, Stack<int> outside)
    {
        while (outside.TryPop(out int s))
        {
            for (int child = _first[s]; child >= 0; child = _next[child])
            {
                outside.Push(child);
            }

            if ((NodeKind)_kind[s] == NodeKind.Element && _aux[s] >= 0)
            {
                outside.Push(_aux[s]);
            }

            Blank(c, s);
        }
    }

    // A place no node of the version is at reads as a free slot does.
    private static void Blank(SlotColumns c, int s)
    {
        Arena a = c.Arena;
        a.Kind[s] = (byte)NodeKind.Comment;
        a.Ns[s] = 0;
        a.Flags[s] = 0;
        a.Name[s] = a.AttrStart[s] = a.AttrCount[s] = a.DataOff[s] = a.DataLen[s] = 0;
        a.Parent[s] = a.First[s] = a.Last[s] = a.Next[s] = a.Prev[s] = a.Aux[s] = -1;
        c.IndexOfSlot[s] = -1;
        c.Keys[s] = 0;
        if (c.Undefined is { } undefined)
        {
            undefined[s >> 6] &= ~(1UL << s);
        }

        if (a.NodeUri is not null)
        {
            a.NodeUri[s] = 0;
        }

        if (a.NodePrefix is not null)
        {
            a.NodePrefix[s] = 0;
        }

        a.RefTargets?.Remove(s);
        a.AdoptedSpecs?.Remove(s);
    }
}

public sealed partial class WorkingSnapshot
{
    // The arrays of a version a page made; null for one a caller may hold.
    internal SlotColumns? Columns { get; set; }

    // Ends the life of a page's version: its arrays are free to be written again.
    internal SlotColumns? Retire()
    {
        SlotColumns? columns = Columns;
        if (columns is null || Document.Pinned)
        {
            return null;
        }

        Columns = null;
        Document.Of = null;
        Document.Retire();
        return columns;
    }
}

internal sealed class SlotColumns
{
    public readonly Arena Columns = new()
    {
        Kind = [], Ns = [], Flags = [], Name = [], Parent = [], First = [], Last = [], Next = [], Prev = [], Aux = [],
        AttrStart = [], AttrCount = [], DataOff = [], DataLen = [], AName = [], AFlags = [], AValOff = [], AValLen = [],
        SrcStart = [], SrcEnd = [], EndStart = [], EndEnd = [], ANameStart = [], ANameEnd = [], AValStart = [], AValEnd = [],
    };

    public Arena Arena => Columns;

    public int[] IndexOfSlot = [];
    public ulong[] Keys = [];
    public readonly Stack<int> Walk = new();
    public readonly List<int> Tree = [];

    // Which version of which document the arrays hold, for writing only what changed since over it.
    public MutableDocument? Of;
    public long BuiltAt;
    public int Slots;
    public int Rows;
    public int PoolEpoch;
    public int RowsEpoch;

    // The slots that have held a shadow root.
    public readonly HashSet<int> Roots = [];

    // For a document with custom element facts: the slots of elements that are not defined unless their own data says otherwise.
    public ulong[]? Undefined;

    // The slots a patch has placed, a bit each.
    private ulong[] _seen = [];

    public void ForgetSeen()
    {
        int words = (IndexOfSlot.Length + 63) / 64;
        if (_seen.Length < words)
        {
            _seen = new ulong[words];
        }
        else
        {
            Array.Clear(_seen);
        }
    }

    public bool WasSeen(int slot) => (_seen[slot >> 6] & (1UL << slot)) != 0;

    public void See(int slot) => _seen[slot >> 6] |= 1UL << slot;

    // For arrays that hold a tree written alone: the slots it took, and how far the places are blank but for those. -1 otherwise.
    public readonly List<int> Placed = [];
    public int BlankFrom = -1;

    // Arrays kept at their size for another version.
    public void Reuse() => MapTaken = false;

    // The map to the version these arrays hold from an earlier one, kept to be written again for a later version.
    private int[]? _map;

    public bool MapTaken { get; private set; }

    public int[] TakeMap(int count)
    {
        MapTaken = true;
        return _map is { } map && map.Length == count ? map : _map = new int[count];
    }

    // Whether the last Fit made the columns anew, so that they hold zeros.
    public bool Fresh { get; private set; }

    public void Fit(int nodes)
    {
        MapTaken = false;
        Fresh = false;
        // The maps may be longer than the slots there are: what lies beyond reads as no node.
        if (IndexOfSlot.Length < nodes)
        {
            BlankFrom = -1;
            IndexOfSlot = new int[nodes + (nodes >> 1) + 16];
            Keys = new ulong[IndexOfSlot.Length];
        }

        Arena a = Columns;
        if (a.Kind.Length >= nodes)
        {
            return;
        }

        // A document that is loading grows at every version: generous room keeps that from new arrays each time.
        BlankFrom = -1;
        Fresh = true;
        int room = nodes + (nodes >> 1) + 16;
        a.Kind = new byte[room];
        a.Ns = new byte[room];
        a.Flags = new ushort[room];
        a.Name = new int[room];
        a.Parent = new int[room];
        a.First = new int[room];
        a.Last = new int[room];
        a.Next = new int[room];
        a.Prev = new int[room];
        a.Aux = new int[room];
        a.AttrStart = new int[room];
        a.AttrCount = new int[room];
        a.DataOff = new int[room];
        a.DataLen = new int[room];

        // What no version has, places in a source.
        var none = new int[room];
        none.AsSpan().Fill(-1);
        a.SrcStart = a.SrcEnd = a.EndStart = a.EndEnd = none;
    }

    public void FitRows(int rows)
    {
        Arena a = Columns;
        if (a.AName.Length >= rows)
        {
            return;
        }

        int room = rows + (rows >> 1) + 16;
        Array.Resize(ref a.AName, room);
        Array.Resize(ref a.AFlags, room);
        Array.Resize(ref a.AValOff, room);
        Array.Resize(ref a.AValLen, room);
        if (a.AttrUri is not null)
        {
            Array.Resize(ref a.AttrUri, room);
            Array.Resize(ref a.AttrPrefix, room);
        }

        a.ANameStart = a.ANameEnd = a.AValStart = a.AValEnd = new int[room];
    }
}

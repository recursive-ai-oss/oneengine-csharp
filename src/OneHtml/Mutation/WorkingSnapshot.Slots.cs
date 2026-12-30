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
        c.Fit(n);
        c.FitRows(_attrLen);
        Arena a = c.Arena;
        a.Count = n;

        a.Uris = null;
        a.NodeUri = a.NodePrefix = a.AttrUri = a.AttrPrefix = null;
        a.RefTargets?.Clear();
        a.AdoptedSpecs?.Clear();
        a.ParserForms = _parserForms;

        Stack<int> outside = c.Walk;
        outside.Clear();
        // A page that rewrites its content keeps far more slots outside the tree (free, or dropped and not yet released) than in it. Then
        // every place is blanked at once and only the tree is written; otherwise the columns are copied as blocks and the rest is blanked.
        if (CollectTree(c, slots / SparseShare) is { } tree)
        {
            SparseVersions++;
            BlankAbove(a, 0, n);
            c.IndexOfSlot.AsSpan().Fill(-1);
            c.Keys.AsSpan().Clear();
            foreach (int s in tree)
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

            a.Parent[0] = a.Next[0] = a.Prev[0] = -1;
            FillSlots(c, CollectionsMarshal.AsSpan(tree), slots, outside, ct);
            CopyAttrColumns(c);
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
            CopyAttrColumns(c);
            BlankOutside(c, outside);
        }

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
        CustomElementFacts? facts = null;
        if (!LiveSerializable())
        {
            facts = CeBuildFacts(null, slots, n);
        }

        var document = new Document(a, NamesForSnapshot(), s_emptySource, _mode, isFragment, documentElement, doctype, publicId, systemId, [])
        {
            ScriptingEnabled = _scripting,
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

    // The next multiple of a sixteenth or less of the count: at least 16.
    private static int RoundedCount(int slots)
    {
        int step = Math.Max(16, 1 << BitOperations.Log2((uint)Math.Max(slots >> 4, 1)));
        return (int)Math.Min((slots + (long)step - 1) / step * step, Array.MaxLength);
    }

    // The places above the last slot read as free slots do.
    private static void BlankAbove(Arena a, int slots, int n)
    {
        int more = n - slots;
        a.Kind.AsSpan(slots, more).Fill((byte)NodeKind.Comment);
        a.Ns.AsSpan(slots, more).Clear();
        a.Flags.AsSpan(slots, more).Clear();
        a.Name.AsSpan(slots, more).Clear();
        a.AttrStart.AsSpan(slots, more).Clear();
        a.AttrCount.AsSpan(slots, more).Clear();
        a.DataOff.AsSpan(slots, more).Clear();
        a.DataLen.AsSpan(slots, more).Clear();
        a.Parent.AsSpan(slots, more).Fill(-1);
        a.First.AsSpan(slots, more).Fill(-1);
        a.Last.AsSpan(slots, more).Fill(-1);
        a.Next.AsSpan(slots, more).Fill(-1);
        a.Prev.AsSpan(slots, more).Fill(-1);
        a.Aux.AsSpan(slots, more).Fill(-1);
    }

    // The tree is written alone when it takes no more than one slot in this many.
    private const int SparseShare = 4;

    // For tests: how many versions were written from the tree alone.
    internal int SparseVersions { get; private set; }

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

    // The attribute rows where the working tree has them, rows no element uses among them.
    private void CopyAttrColumns(SlotColumns c)
    {
        int rows = _attrLen;
        c.FitRows(rows);
        Arena a = c.Arena;
        _aName.AsSpan(0, rows).CopyTo(a.AName);
        _aOff.AsSpan(0, rows).CopyTo(a.AValOff);
        _aLen.AsSpan(0, rows).CopyTo(a.AValLen);

        // A version's row says the namespace and that the value is in the side store, quoted.
        ReadOnlySpan<byte> from = _aFlags.AsSpan(0, rows);
        Span<byte> to = a.AFlags.AsSpan(0, rows);
        byte kept = AF.Ext | AF.NsMask, set = (byte)(AF.ValueSide | (byte)AttributeQuote.DoubleQuoted);
        int i = 0;
        if (Vector.IsHardwareAccelerated)
        {
            for (; i <= rows - Vector<byte>.Count; i += Vector<byte>.Count)
            {
                ((new Vector<byte>(from[i..]) & new Vector<byte>(kept)) | new Vector<byte>(set)).CopyTo(to[i..]);
            }
        }

        for (; i < rows; i++)
        {
            to[i] = (byte)((from[i] & kept) | set);
        }

        a.AttrTotal = rows;
        a.MovedAttributeRows = rows - _attrLive;
        if (_aExt is null)
        {
            return;
        }

        for (int row = 0; row < rows; row++)
        {
            if ((from[row] & AF.Ext) != 0)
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
        Arena a = c.Arena;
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

            a.Kind[s] = (byte)NodeKind.Comment;
            a.Ns[s] = 0;
            a.Flags[s] = 0;
            a.Name[s] = a.AttrStart[s] = a.AttrCount[s] = a.DataOff[s] = a.DataLen[s] = 0;
            a.Parent[s] = a.First[s] = a.Last[s] = a.Next[s] = a.Prev[s] = a.Aux[s] = -1;
            c.IndexOfSlot[s] = -1;
            c.Keys[s] = 0;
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

    // The map to the version these arrays hold from an earlier one, kept to be written again for a later version.
    private int[]? _map;

    public bool MapTaken { get; private set; }

    public int[] TakeMap(int count)
    {
        MapTaken = true;
        return _map is { } map && map.Length == count ? map : _map = new int[count];
    }

    public void Fit(int nodes)
    {
        MapTaken = false;
        // The maps may be longer than the slots there are: what lies beyond reads as no node.
        if (IndexOfSlot.Length < nodes)
        {
            IndexOfSlot = new int[nodes + (nodes >> 1) + 16];
            Keys = new ulong[IndexOfSlot.Length];
        }

        Arena a = Columns;
        if (a.Kind.Length >= nodes)
        {
            return;
        }

        // A document that is loading grows at every version: generous room keeps that from new arrays each time.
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

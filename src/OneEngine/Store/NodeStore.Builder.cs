using System;
using System.Collections.Generic;

namespace RecursiveAI.OneEngine;

// The writers of a store no DOM implementation owns: a host that builds a tree in code. A store that a DOM implementation
// owns is written through that alone, and these throw. A tree edited in place allocates nothing once it has grown.
public sealed partial class NodeStore
{
    private Stack<int>? _releasing;
    private int _textLength; // the end of the text written to Pool
    private int _textDead; // room given up before it
    private int _textLimit = 256; // past this the live texts are packed again

    /// <summary>A new detached element.</summary>
    public int CreateElement(Atom name, byte ns = 0)
    {
        ArgumentOutOfRangeException.ThrowIfZero(name.Value, nameof(name));
        int slot = NewDetached(KindElement);
        Namespaces[slot] = ns;
        Names[slot] = name.Value - 1;
        return slot;
    }

    /// <summary>A new detached text node.</summary>
    public int CreateText(ReadOnlySpan<char> text)
    {
        int slot = NewDetached(KindText);
        WriteText(slot, text);
        return slot;
    }

    /// <summary>Replaces the text of a text node.</summary>
    public void SetText(int slot, ReadOnlySpan<char> text)
    {
        CheckBuilt(slot);
        if (Kinds[slot] != KindText)
        {
            throw new ArgumentException("The node is not a text node.", nameof(slot));
        }

        if (!Text(slot).SequenceEqual(text))
        {
            WriteText(slot, text);
            NoteText(slot);
        }
    }

    /// <summary>
    /// Puts a node under an element or the document (slot 0), before <paramref name="before"/> or last when that is -1.
    /// A node that has a parent moves.
    /// </summary>
    public void Insert(int parent, int child, int before = -1)
    {
        CheckBuilt(parent);
        CheckBuilt(child);
        if (child == 0 || Kinds[parent] == KindText || (before >= 0 && (before == child || Parents[before] != parent)))
        {
            throw new ArgumentException("The node cannot be inserted there.", nameof(child));
        }

        for (int x = parent; x >= 0; x = Parents[x])
        {
            if (x == child)
            {
                throw new ArgumentException("A node cannot go inside itself.", nameof(child));
            }
        }

        if (Parents[child] >= 0)
        {
            Unlink(child);
        }

        int previous = before < 0 ? Lasts[parent] : Prevs[before];
        Parents[child] = parent;
        Prevs[child] = previous;
        Nexts[child] = before;
        if (previous < 0)
        {
            Firsts[parent] = child;
        }
        else
        {
            Nexts[previous] = child;
        }

        if (before < 0)
        {
            Lasts[parent] = child;
        }
        else
        {
            Prevs[before] = child;
        }

        NoteInserted(child);
    }

    /// <summary>Takes a node out of the tree and releases it and everything in it.</summary>
    public void Remove(int slot)
    {
        CheckBuilt(slot);
        ArgumentOutOfRangeException.ThrowIfZero(slot);
        if (Parents[slot] >= 0)
        {
            Unlink(slot);
        }

        Stack<int> stack = _releasing ??= new Stack<int>();
        stack.Push(slot);
        while (stack.TryPop(out int s))
        {
            for (int c = Firsts[s]; c >= 0; c = Nexts[c])
            {
                stack.Push(c);
            }

            if (Kinds[s] == KindText)
            {
                _textDead += AttrCaps[s];
            }

            ClearSlot(s);
            Kinds[s] = KindComment;
            Parents[s] = Firsts[s] = Lasts[s] = Nexts[s] = Prevs[s] = -1;
            DataLens[s] = AttrCaps[s] = 0;
            Gens[s]++;
            Free.Push(s);
        }
    }

    private int NewDetached(byte kind)
    {
        ThrowIfOwned();
        int slot = AllocateSlot();
        Kinds[slot] = kind;
        Namespaces[slot] = 0;
        Flags[slot] = 0;
        Names[slot] = 0;
        Parents[slot] = Firsts[slot] = Lasts[slot] = Nexts[slot] = Prevs[slot] = Auxes[slot] = Owners[slot] = -1;
        AttrStarts[slot] = AttrCounts[slot] = AttrCaps[slot] = DataOffs[slot] = DataLens[slot] = 0;
        return slot;
    }

    private void ThrowIfOwned()
    {
        if (Assignment is not null)
        {
            throw new InvalidOperationException("This tree is written through its document.");
        }
    }

    private void CheckBuilt(int slot)
    {
        ThrowIfOwned();
        if ((uint)slot >= (uint)Count || (slot != 0 && Kinds[slot] is not (KindElement or KindText)))
        {
            throw new ArgumentOutOfRangeException(nameof(slot));
        }
    }

    private void Unlink(int child)
    {
        NoteRemoving(child);
        int parent = Parents[child];
        int previous = Prevs[child];
        int next = Nexts[child];
        if (previous < 0)
        {
            Firsts[parent] = next;
        }
        else
        {
            Nexts[previous] = next;
        }

        if (next < 0)
        {
            Lasts[parent] = previous;
        }
        else
        {
            Prevs[next] = previous;
        }

        Parents[child] = Nexts[child] = Prevs[child] = -1;
    }

    // A text node keeps the room it was given (in AttrCaps, which it has no other use for) and is written there while it fits.
    private void WriteText(int slot, ReadOnlySpan<char> text)
    {
        if (text.Length > AttrCaps[slot])
        {
            int room = AttrCaps[slot] == 0 ? text.Length : Math.Max(text.Length, AttrCaps[slot] * 2);
            _textDead += AttrCaps[slot];
            AttrCaps[slot] = 0;
            DataLens[slot] = 0;
            if (_textLength + room > _textLimit)
            {
                MakeTextRoom(room);
            }

            DataOffs[slot] = ReserveText(Pool, room);
            AttrCaps[slot] = room;
            _textLength += room;
        }

        text.CopyTo(Pool.Writable(DataOffs[slot], text.Length));
        DataLens[slot] = text.Length;
    }

    // Packs the live texts into a new pool, with as much room again.
    private void MakeTextRoom(int extra)
    {
        _textLimit = Math.Max(256, checked((_textLength - _textDead + extra) * 2));
        var pool = new CharPool();
        int end = 0;
        for (int s = 0; s < Count; s++)
        {
            if (Kinds[s] == KindText && AttrCaps[s] > 0)
            {
                int off = ReserveText(pool, AttrCaps[s]);
                Pool.AsSpan(DataOffs[s], DataLens[s]).CopyTo(pool.Writable(off, DataLens[s]));
                DataOffs[s] = off;
                end += AttrCaps[s];
            }
        }

        Pool = pool;
        _textLength = end;
        _textDead = 0;
    }

    private static int ReserveText(CharPool pool, int room) =>
        pool.TryReserve(room) is >= 0 and int off ? off : throw new InvalidOperationException("The character pool is full.");
}

using System;

namespace RecursiveAI.OneEngine;

/// <summary>
/// The one record of what changed in a document. Writers append; each reader keeps a <see cref="long"/> cursor and reads
/// on from it. Nothing is registered, and a reader that sleeps pins nothing: two segments are kept and the older one is
/// reused. Appending and reading allocate nothing once the segments have grown. Page thread only.
/// </summary>
public sealed class ChangeRecord
{
    private const int MaxEntries = 1 << 14;
    private const int MaxChars = 1 << 18;

    private Segment _current = new();
    private Segment _previous = new();
    private bool _observed; // nobody has asked where the record stands: entries are counted, not kept

    private long End => _current.Start + _current.Count;

    /// <summary>
    /// The number of entries ever appended: a new reader's cursor. What is appended before anyone has asked for it or
    /// read is counted and not kept, so that a document with no reader yet pays nothing.
    /// </summary>
    public long Version
    {
        get
        {
            _observed = true;
            return End;
        }
    }

    /// <summary>Appends an entry. For an attribute change, <paramref name="oldValue"/> and <paramref name="existed"/> describe what was there.</summary>
    public void Append(in Change change, ReadOnlySpan<char> oldValue = default, bool existed = false)
    {
        if (!_observed)
        {
            _current.Start++;
            return;
        }

        if (_current.Count == MaxEntries || (_current.CharCount > 0 && _current.CharCount + oldValue.Length > MaxChars))
        {
            long start = End;
            (_current, _previous) = (_previous, _current);
            _current.Start = start;
            _current.Count = 0;
            _current.CharCount = 0;
        }

        _current.Add(change, oldValue, existed);
    }

    /// <summary>Reads the entry at the cursor and moves past it.</summary>
    public ChangeRead Read(ref long cursor, out Change change)
    {
        change = default;
        _observed = true;
        if (cursor >= End)
        {
            return ChangeRead.End;
        }

        if (cursor < _current.Start - _previous.Count)
        {
            cursor = End;
            return ChangeRead.Lost;
        }

        Segment s = cursor >= _current.Start ? _current : _previous;
        change = s.Entries[cursor - s.Start];
        cursor++;
        return ChangeRead.Entry;
    }

    /// <summary>The old value of the entry just read with <paramref name="cursor"/>. Good until the next append.</summary>
    public ReadOnlySpan<char> OldValue(long cursor, in Change change)
    {
        Segment s = cursor > _current.Start ? _current : _previous;
        return change.OldLength <= 0 ? default : s.Chars.AsSpan(change.OldStart, change.OldLength);
    }

    private sealed class Segment
    {
        public Change[] Entries = new Change[16];
        public char[] Chars = [];
        public long Start;
        public int Count;
        public int CharCount;

        public void Add(in Change c, ReadOnlySpan<char> old, bool existed)
        {
            if (Count == Entries.Length)
            {
                Array.Resize(ref Entries, Count * 2);
            }

            if (CharCount + old.Length > Chars.Length)
            {
                Array.Resize(ref Chars, Math.Max(CharCount + old.Length, Chars.Length * 2));
            }

            old.CopyTo(Chars.AsSpan(CharCount));
            Entries[Count++] = new Change(c.Kind, c.Node, c.Parent, c.PreviousSibling, c.Name, c.Detail, CharCount, existed ? old.Length : -1);
            CharCount += old.Length;
        }
    }
}

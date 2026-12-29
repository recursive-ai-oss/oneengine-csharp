using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading;

namespace RecursiveAI.OneHtml.Css;

/// <summary>
/// An insert-only hash table from a pseudo-element key to its style: two arrays, and no object for an entry. Reads take no lock, and any
/// number of threads may read and add. Two caches that hold the same entries share the arrays until one of them adds.
/// </summary>
internal sealed class PresentStyles : IEnumerable<KeyValuePair<long, ComputedStyle>>
{
    // A key is stored plus one, so that zero marks a free slot. The style of a slot is written before its key and never changes.
    private sealed class Table(int size)
    {
        public readonly long[] Keys = new long[size];
        public readonly ComputedStyle?[] Styles = new ComputedStyle?[size];
        public int Count;

        /// <summary>Set when a second cache holds this table; it is not written again.</summary>
        public bool Shared;
    }

    private readonly Lock _adding = new();
    private Table? _table;

    public bool TryGetValue(long key, out ComputedStyle? style)
    {
        if (Volatile.Read(ref _table) is { } table)
        {
            int mask = table.Keys.Length - 1;
            for (int i = SlotOf(key, mask); ; i = (i + 1) & mask)
            {
                long held = Volatile.Read(ref table.Keys[i]);
                if (held == key + 1)
                {
                    style = table.Styles[i];
                    return true;
                }

                if (held == 0)
                {
                    break;
                }
            }
        }

        style = null;
        return false;
    }

    /// <summary>Adds the style unless the key has one, and returns the one held.</summary>
    public ComputedStyle GetOrAdd(long key, ComputedStyle style)
    {
        lock (_adding)
        {
            if (TryGetValue(key, out ComputedStyle? held))
            {
                return held!;
            }

            Table? table = _table;

            // At most three slots in four are taken, so a search always meets a free one.
            if (table is null || table.Shared || (table.Count + 1) * 4 > table.Keys.Length * 3)
            {
                int size = table is null ? 8 : (table.Count + 1) * 4 > table.Keys.Length * 3 ? table.Keys.Length * 2 : table.Keys.Length;
                var copy = new Table(size);
                for (int i = 0; table is not null && i < table.Keys.Length; i++)
                {
                    if (table.Keys[i] != 0)
                    {
                        Insert(copy, table.Keys[i] - 1, table.Styles[i]!);
                    }
                }

                Insert(copy, key, style);
                Volatile.Write(ref _table, copy);
            }
            else
            {
                Insert(table, key, style);
            }

            return style;
        }
    }

    /// <summary>Takes over the entries of <paramref name="other"/>. Only for a table nothing else reads yet.</summary>
    public void ShareFrom(PresentStyles other)
    {
        lock (other._adding)
        {
            if (other._table is { } table)
            {
                table.Shared = true;
                _table = table;
            }
        }
    }

    public IEnumerator<KeyValuePair<long, ComputedStyle>> GetEnumerator()
    {
        Table? table = Volatile.Read(ref _table);
        for (int i = 0; table is not null && i < table.Keys.Length; i++)
        {
            long held = Volatile.Read(ref table.Keys[i]);
            if (held != 0)
            {
                yield return new KeyValuePair<long, ComputedStyle>(held - 1, table.Styles[i]!);
            }
        }
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    private static int SlotOf(long key, int mask) => (int)(((ulong)key * 0x9E3779B97F4A7C15UL) >> 32) & mask;

    private static void Insert(Table table, long key, ComputedStyle style)
    {
        int mask = table.Keys.Length - 1;
        int i = SlotOf(key, mask);
        while (table.Keys[i] != 0)
        {
            i = (i + 1) & mask;
        }

        table.Styles[i] = style;
        Volatile.Write(ref table.Keys[i], key + 1);
        table.Count++;
    }
}

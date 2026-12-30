using System;
using System.Runtime.CompilerServices;

namespace RecursiveAI.OneEngine;

// A column of a store as the DOM implementation writes it: every write marks the block the place is in, so that a page's next version of
// the document rewrites the marked blocks of an older one and no others. There is no way to write through it that does not mark.
internal readonly struct Tracked<T>(T[] values, byte[] written)
{
    // A block is 1 << Shift places.
    public const int Shift = 6;

    public T this[int i]
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => values[i];
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        set
        {
            values[i] = value;
            written[i >> Shift] = 1;
        }
    }

    public int Length => values.Length;

    // The array itself, for readers. A write to it goes unseen by the next version: write through the indexer, or call a Mark method of the store.
    public T[] Read => values;

    public ReadOnlySpan<T> AsSpan(int start, int length) => values.AsSpan(start, length);

    public static int Blocks(int places) => (places >> Shift) + 1;

    public static void Mark(byte[] written, int start, int length)
    {
        if (length > 0)
        {
            written.AsSpan(start >> Shift, ((start + length - 1) >> Shift) - (start >> Shift) + 1).Fill(1);
        }
    }
}

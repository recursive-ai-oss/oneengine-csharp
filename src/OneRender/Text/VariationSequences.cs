using System.Buffers.Binary;

namespace OneRender.Text;

/// <summary>Reads which variation sequences a font's <c>cmap</c> table lists (the format 14 subtable).</summary>
internal static class VariationSequences
{
    /// <summary>
    /// Where the format 14 subtable of <paramref name="cmap"/> starts, or -1 when the table has none. It walks the encoding records, so a
    /// caller asks once per face and keeps the answer.
    /// </summary>
    public static int Locate(ReadOnlySpan<byte> cmap)
    {
        // OpenType cmap: a count at byte 2, then 8-byte encoding records; format 14 belongs to platform 0, encoding 5.
        if (cmap.Length < 4)
        {
            return -1;
        }

        int records = BinaryPrimitives.ReadUInt16BigEndian(cmap[2..]);
        for (int i = 0, at = 4; i < records && at <= cmap.Length - 8; i++, at += 8)
        {
            if (BinaryPrimitives.ReadUInt32BigEndian(cmap[at..]) == 0x0000_0005)
            {
                uint offset = BinaryPrimitives.ReadUInt32BigEndian(cmap[(at + 4)..]);
                return offset < (uint)cmap.Length ? (int)offset : -1;
            }
        }

        return -1;
    }

    /// <summary>
    /// True when the subtable <paramref name="subtable"/> bytes into <paramref name="cmap"/> (<see cref="Locate"/>) lists the sequence of
    /// <paramref name="codePoint"/> and <paramref name="selector"/>, with the default glyph or one of its own. Damaged data lists none.
    /// </summary>
    public static bool Contains(ReadOnlySpan<byte> cmap, int subtable, int codePoint, int selector) =>
        (uint)subtable < (uint)cmap.Length && Find(cmap[subtable..], codePoint, selector);

    private static bool Find(ReadOnlySpan<byte> table, int codePoint, int selector)
    {
        // Format 14: format, length, a record count, then 11-byte records of selector, default table offset and non-default table offset.
        if (table.Length < 10 || BinaryPrimitives.ReadUInt16BigEndian(table) != 14)
        {
            return false;
        }

        int index = Search(table, 6, 11, selector);
        if (index < 0 || U24(table, index) != selector)
        {
            return false;
        }

        uint defaults = BinaryPrimitives.ReadUInt32BigEndian(table[(index + 3)..]);
        if (defaults != 0 && defaults < (uint)table.Length)
        {
            // Default sequences: 4-byte ranges of a first code point and how many follow it.
            int range = Search(table, (int)defaults, 4, codePoint);
            if (range >= 0 && codePoint <= U24(table, range) + table[range + 3])
            {
                return true;
            }
        }

        uint others = BinaryPrimitives.ReadUInt32BigEndian(table[(index + 7)..]);
        if (others != 0 && others < (uint)table.Length)
        {
            int mapping = Search(table, (int)others, 5, codePoint);
            return mapping >= 0 && U24(table, mapping) == codePoint;
        }

        return false;
    }

    // The last record whose leading 24-bit key is at most the key, in a sorted array that starts with its 32-bit count; -1 when there is none.
    private static int Search(ReadOnlySpan<byte> table, int start, int size, int key)
    {
        if (start > table.Length - 4)
        {
            return -1;
        }

        uint declared = BinaryPrimitives.ReadUInt32BigEndian(table[start..]);
        int first = start + 4;
        int low = 0, high = (int)Math.Min(declared, (uint)((table.Length - first) / size)) - 1, found = -1;
        while (low <= high)
        {
            int mid = (low + high) >>> 1;
            int at = first + (mid * size);
            if (U24(table, at) <= key)
            {
                found = at;
                low = mid + 1;
            }
            else
            {
                high = mid - 1;
            }
        }

        return found;
    }

    private static int U24(ReadOnlySpan<byte> table, int at) => (table[at] << 16) | (table[at + 1] << 8) | table[at + 2];
}

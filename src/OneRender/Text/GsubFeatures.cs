using System.Buffers.Binary;

namespace OneRender.Text;

/// <summary>Reads which features a font's <c>GSUB</c> table lists.</summary>
internal static class GsubFeatures
{
    /// <summary>
    /// True when the feature list of <paramref name="gsub"/> has a record for <paramref name="tag"/>. A missing or truncated table has none.
    /// </summary>
    public static bool Contains(ReadOnlySpan<byte> gsub, uint tag)
    {
        // OpenType: the header has the feature list offset at byte 6; the list is a count and then records of a tag and an offset.
        if (gsub.Length < 10)
        {
            return false;
        }

        int list = BinaryPrimitives.ReadUInt16BigEndian(gsub[6..]);
        if (list == 0 || list > gsub.Length - 2)
        {
            return false;
        }

        int count = BinaryPrimitives.ReadUInt16BigEndian(gsub[list..]);
        for (int i = 0, at = list + 2; i < count && at <= gsub.Length - 6; i++, at += 6)
        {
            if (BinaryPrimitives.ReadUInt32BigEndian(gsub[at..]) == tag)
            {
                return true;
            }
        }

        return false;
    }
}

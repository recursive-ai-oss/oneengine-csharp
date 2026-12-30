using System.Buffers.Binary;

namespace OneRender.Text;

/// <summary>Reads which features a font's <c>GSUB</c> table lists.</summary>
internal static class GsubFeatures
{
    public const int SmallCaps = 1, PetiteCaps = 2, Unicase = 4;

    /// <summary>
    /// Which of <c>smcp</c> (<see cref="SmallCaps"/>), <c>pcap</c> (<see cref="PetiteCaps"/>) and <c>unic</c> (<see cref="Unicase"/>) the feature
    /// list of <paramref name="gsub"/> has, read in one pass. A missing or truncated table has none.
    /// </summary>
    public static int Read(ReadOnlySpan<byte> gsub)
    {
        // OpenType: the header has the feature list offset at byte 6; the list is a count and then records of a tag and an offset.
        if (gsub.Length < 10)
        {
            return 0;
        }

        int list = BinaryPrimitives.ReadUInt16BigEndian(gsub[6..]);
        if (list == 0 || list > gsub.Length - 2)
        {
            return 0;
        }

        int count = BinaryPrimitives.ReadUInt16BigEndian(gsub[list..]);
        int found = 0;
        for (int i = 0, at = list + 2; i < count && at <= gsub.Length - 6; i++, at += 6)
        {
            found |= BinaryPrimitives.ReadUInt32BigEndian(gsub[at..]) switch
            {
                0x736D6370 => SmallCaps,
                0x70636170 => PetiteCaps,
                0x756E6963 => Unicase,
                _ => 0,
            };
        }

        return found;
    }
}

using System;
using System.Collections.Generic;
using OneRender.Text;
using Xunit;

namespace OneRender.Tests.Text;

/// <summary>The two font tables the engine reads itself: the <c>GSUB</c> feature list and the variation sequences of <c>cmap</c>.</summary>
public class FontTableReaderTests
{
    private const uint Smcp = 0x736D6370;

    // Header (version 1.0; script, feature and lookup list offsets) and a feature list with one record.
    private static byte[] Gsub() => [0, 1, 0, 0, 0, 10, 0, 10, 0, 10, 0, 1, (byte)'s', (byte)'m', (byte)'c', (byte)'p', 0, 8];

    // A cmap with one format 14 subtable: selector U+FE00 with the default range U+4E00..U+4E01 and a glyph of its own for U+2205.
    private static byte[] Cmap()
    {
        var b = new List<byte>();
        void U(int value, int bytes)
        {
            for (int i = bytes - 1; i >= 0; i--)
            {
                b.Add((byte)(value >> (8 * i)));
            }
        }

        U(0, 2); U(1, 2); U(0, 2); U(5, 2); U(12, 4);
        U(14, 2); U(38, 4); U(1, 4);
        U(0xFE00, 3); U(21, 4); U(29, 4);
        U(1, 4); U(0x4E00, 3); U(1, 1);
        U(1, 4); U(0x2205, 3); U(7, 2);
        return [.. b];
    }

    [Fact]
    public void TheFeatureListIsRead()
    {
        Assert.True(GsubFeatures.Contains(Gsub(), Smcp));
        Assert.False(GsubFeatures.Contains(Gsub(), Smcp + 1));
        Assert.False(GsubFeatures.Contains([], Smcp));
    }

    [Theory]
    [InlineData(0x4E00, 0xFE00, true)]
    [InlineData(0x4E01, 0xFE00, true)]
    [InlineData(0x4E02, 0xFE00, false)]
    [InlineData(0x2205, 0xFE00, true)]
    [InlineData(0x2206, 0xFE00, false)]
    [InlineData(0x4E00, 0xFE01, false)]
    public void TheVariationSequencesAreRead(int codePoint, int selector, bool listed) =>
        Assert.Equal(listed, VariationSequences.Contains(Cmap(), codePoint, selector));

    // Font tables come from the page: cut short or overwritten, they are read without an exception and in bounded time.
    [Fact]
    public void DamagedTablesAreSafeToRead()
    {
        var random = new Random(1);
        foreach (byte[] table in new[] { Gsub(), Cmap() })
        {
            for (int length = 0; length <= table.Length; length++)
            {
                GsubFeatures.Contains(table.AsSpan(0, length), Smcp);
                VariationSequences.Contains(table.AsSpan(0, length), 0x4E00, 0xFE00);
            }

            for (int round = 0; round < 100_000; round++)
            {
                byte[] damaged = (byte[])table.Clone();
                for (int i = random.Next(1, 6); i > 0; i--)
                {
                    damaged[random.Next(damaged.Length)] = random.Next(3) == 0 ? (byte)0xFF : (byte)random.Next(256);
                }

                GsubFeatures.Contains(damaged, Smcp);
                VariationSequences.Contains(damaged, 0x4E00, 0xFE00);
            }
        }
    }
}

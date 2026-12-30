using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using OneFont;
using OneFont.Building;
using OneRender.TestSupport;
using OneRender.Text;
using Xunit;

namespace OneRender.Tests.Text;

/// <summary>The two font tables the engine reads itself: the <c>GSUB</c> feature list and the variation sequences of <c>cmap</c>.</summary>
public class FontTableReaderTests
{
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

    private static bool Listed(ReadOnlySpan<byte> cmap, int codePoint, int selector) =>
        VariationSequences.Contains(cmap, VariationSequences.Locate(cmap), codePoint, selector);

    // A font whose cmap has 65,535 encoding records, the variation sequences last, and whose GSUB lists 65,535 features.
    private static byte[] HugeTables()
    {
        var fb = new FontBuilder(1000) { FamilyName = "Huge" };
        fb.Map('A', fb.AddGlyph(ColorFontMaker.Box(0, 0, 900, 800), 1000));
        byte[] font = fb.Build();
        ReadOnlySpan<byte> cmap = FontFace.Load(font).GetTable("cmap").Span;

        // Every record but the last repeats the font's first one; the subtables move up by the records added.
        const int Records = 65535;
        int subtables = 4 + (8 * BinaryPrimitives.ReadUInt16BigEndian(cmap[2..]));
        int moved = 4 + (8 * Records);
        uint first = BinaryPrimitives.ReadUInt32BigEndian(cmap[8..]) - (uint)subtables + (uint)moved;
        byte[] sequences = Cmap()[12..];
        var huge = new byte[moved + cmap.Length - subtables + sequences.Length];
        BinaryPrimitives.WriteUInt16BigEndian(huge.AsSpan(2), Records);
        for (int i = 0; i < Records - 1; i++)
        {
            cmap.Slice(4, 4).CopyTo(huge.AsSpan(4 + (8 * i)));
            BinaryPrimitives.WriteUInt32BigEndian(huge.AsSpan(8 + (8 * i)), first);
        }

        BinaryPrimitives.WriteUInt32BigEndian(huge.AsSpan(4 + (8 * (Records - 1))), 0x0000_0005);
        BinaryPrimitives.WriteUInt32BigEndian(huge.AsSpan(8 + (8 * (Records - 1))), (uint)(huge.Length - sequences.Length));
        cmap[subtables..].CopyTo(huge.AsSpan(moved));
        sequences.CopyTo(huge.AsSpan(huge.Length - sequences.Length));

        // Header, then a feature list of records that name no feature the engine looks for.
        var gsub = new byte[12 + (6 * Records)];
        gsub[1] = 1;
        BinaryPrimitives.WriteUInt16BigEndian(gsub.AsSpan(6), 10);
        BinaryPrimitives.WriteUInt16BigEndian(gsub.AsSpan(10), Records);
        return ColorFontMaker.SetTables(font, ("cmap", huge), ("GSUB", gsub));
    }

    // The tables are walked once for a face, not once for every cluster and run that asks.
    [Fact]
    public void HugeRecordCountsAreReadOncePerFace()
    {
        var resolver = new MapResolver().Add("huge.ttf", HugeTables());
        var catalog = new FontCatalog(resolver, new DefaultFontAliases());
        catalog.AddFontFace(TestFonts.Rule("H", "url(huge.ttf)"));
        Assert.True(FontCss.TryParseFamilyList("H", out FontFamilyName[] list));
        var request = new FontRequest(list, 16);
        FaceEntry entry = catalog.Resolve(request).PrimaryFace!.Entry;
        var watch = Stopwatch.StartNew();

        ShapedText shaped = new TextShaper(catalog).Shape(string.Concat(Enumerable.Repeat("A\uFE00", 20_000)), request);
        for (int i = 0; i < 200_000; i++)
        {
            Assert.False(entry.HasVariationSequence('A', 0xFE00));
            Assert.False(entry.HasCapsFeature(GsubFeatures.SmallCaps));
        }

        Assert.True(entry.HasVariationSequence(0x2205, 0xFE00));
        Assert.Same(entry, shaped.Segments[0].Face.Entry);
        // Walked every time this is over ten thousand million records.
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(10), watch.Elapsed.ToString());
    }

    [Fact]
    public void TheFeatureListIsRead()
    {
        Assert.Equal(GsubFeatures.SmallCaps, GsubFeatures.Read(Gsub()));
        Assert.Equal(0, GsubFeatures.Read([]));
    }

    [Theory]
    [InlineData(0x4E00, 0xFE00, true)]
    [InlineData(0x4E01, 0xFE00, true)]
    [InlineData(0x4E02, 0xFE00, false)]
    [InlineData(0x2205, 0xFE00, true)]
    [InlineData(0x2206, 0xFE00, false)]
    [InlineData(0x4E00, 0xFE01, false)]
    public void TheVariationSequencesAreRead(int codePoint, int selector, bool listed) =>
        Assert.Equal(listed, Listed(Cmap(), codePoint, selector));

    // Font tables come from the page: cut short or overwritten, they are read without an exception and in bounded time.
    [Fact]
    public void DamagedTablesAreSafeToRead()
    {
        var random = new Random(1);
        foreach (byte[] table in new[] { Gsub(), Cmap() })
        {
            for (int length = 0; length <= table.Length; length++)
            {
                GsubFeatures.Read(table.AsSpan(0, length));
                Listed(table.AsSpan(0, length), 0x4E00, 0xFE00);
            }

            for (int round = 0; round < 100_000; round++)
            {
                byte[] damaged = (byte[])table.Clone();
                for (int i = random.Next(1, 6); i > 0; i--)
                {
                    damaged[random.Next(damaged.Length)] = random.Next(3) == 0 ? (byte)0xFF : (byte)random.Next(256);
                }

                GsubFeatures.Read(damaged);
                Listed(damaged, 0x4E00, 0xFE00);
            }
        }
    }
}

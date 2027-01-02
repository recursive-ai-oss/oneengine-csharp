using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using OneFont;

namespace OneRender.Layout;

// The layout constants of the OpenType MATH table, in the order of the table's MathValueRecords, followed by the four integers that are
// not records.
internal enum MathConstant
{
    MathLeading, AxisHeight, AccentBaseHeight, FlattenedAccentBaseHeight, SubscriptShiftDown, SubscriptTopMax, SubscriptBaselineDropMin,
    SuperscriptShiftUp, SuperscriptShiftUpCramped, SuperscriptBottomMin, SuperscriptBaselineDropMax, SubSuperscriptGapMin,
    SuperscriptBottomMaxWithSubscript, SpaceAfterScript, UpperLimitGapMin, UpperLimitBaselineRiseMin, LowerLimitGapMin,
    LowerLimitBaselineDropMin, StackTopShiftUp, StackTopDisplayStyleShiftUp, StackBottomShiftDown, StackBottomDisplayStyleShiftDown,
    StackGapMin, StackDisplayStyleGapMin, StretchStackTopShiftUp, StretchStackBottomShiftDown, StretchStackGapAboveMin,
    StretchStackGapBelowMin, FractionNumeratorShiftUp, FractionNumeratorDisplayStyleShiftUp, FractionDenominatorShiftDown,
    FractionDenominatorDisplayStyleShiftDown, FractionNumeratorGapMin, FractionNumDisplayStyleGapMin, FractionRuleThickness,
    FractionDenominatorGapMin, FractionDenomDisplayStyleGapMin, SkewedFractionHorizontalGap, SkewedFractionVerticalGap,
    OverbarVerticalGap, OverbarRuleThickness, OverbarExtraAscender, UnderbarVerticalGap, UnderbarRuleThickness, UnderbarExtraDescender,
    RadicalVerticalGap, RadicalDisplayStyleVerticalGap, RadicalRuleThickness, RadicalExtraAscender, RadicalKernBeforeDegree,
    RadicalKernAfterDegree,
    RadicalDegreeBottomRaisePercent,
    DisplayOperatorMinHeight,
}

/// <summary>One part of a glyph assembly: lengths are in font units along the assembly.</summary>
internal readonly record struct MathGlyphPart(int Glyph, int StartConnector, int EndConnector, int FullAdvance, bool Extender);

/// <summary>The size variants and the assembly a font has for one glyph.</summary>
internal sealed class MathGlyphConstruction
{
    public (int Glyph, int Advance)[] Variants = [];
    public MathGlyphPart[] Parts = [];
    public int ItalicsCorrection;
}

/// <summary>The MATH table of a face (OpenType 1.9), read on demand; every offset is checked, and what cannot be read is absent.</summary>
internal sealed class MathFont
{
    private const int MaxRecords = 512;
    private static readonly ConditionalWeakTable<FontFace, MathFont> Cache = new();
    private readonly ReadOnlyMemory<byte> _data;
    private readonly int _constants, _glyphInfo, _variants;

    private MathFont(ReadOnlyMemory<byte> data)
    {
        _data = data;
        if (U16(0) == 1)
        {
            _constants = U16(4);
            _glyphInfo = U16(6);
            _variants = U16(8);
        }
    }

    /// <summary>Whether the face has a MATH table this can read.</summary>
    public bool Present => _variants != 0 || _constants != 0;

    // The table by itself, for tests with bytes no font holds.
    internal static MathFont Read(ReadOnlyMemory<byte> table) => new(table);

    public static MathFont Of(FontFace face) => Cache.GetValue(face, static f => new MathFont(f.HasTable("MATH") ? f.GetTable("MATH") : default));

    private int U16(int at) => at >= 0 && at + 2 <= _data.Length ? BinaryPrimitives.ReadUInt16BigEndian(_data.Span[at..]) : 0;

    private int S16(int at) => (short)U16(at);

    /// <summary>A constant in font units (percentages as written), or false when the table has none.</summary>
    public bool TryGet(MathConstant constant, out int value)
    {
        value = 0;
        if (_constants == 0)
        {
            return false;
        }

        int at = constant switch
        {
            MathConstant.DisplayOperatorMinHeight => _constants + 6,
            MathConstant.RadicalDegreeBottomRaisePercent => _constants + 8 + (4 * (int)MathConstant.RadicalDegreeBottomRaisePercent),
            _ => _constants + 8 + (4 * (int)constant),
        };
        if (at + 2 > _data.Length)
        {
            return false;
        }

        value = constant == MathConstant.DisplayOperatorMinHeight ? U16(at) : S16(at);
        return true;
    }

    private int CoverageIndex(int table, int glyph)
    {
        int format = U16(table), count = U16(table + 2);
        int lo = 0, hi = count - 1;
        while (lo <= hi)
        {
            int mid = (lo + hi) / 2;
            if (format == 1)
            {
                int g = U16(table + 4 + (2 * mid));
                if (g == glyph)
                {
                    return mid;
                }

                (lo, hi) = g < glyph ? (mid + 1, hi) : (lo, mid - 1);
            }
            else if (format == 2)
            {
                int at = table + 4 + (6 * mid), first = U16(at), last = U16(at + 2);
                if (glyph >= first && glyph <= last)
                {
                    return U16(at + 4) + glyph - first;
                }

                (lo, hi) = last < glyph ? (mid + 1, hi) : (lo, mid - 1);
            }
            else
            {
                return -1;
            }
        }

        return -1;
    }

    // The italics correction table and the top accent attachment table have one form.
    private bool TryGlyphValue(int field, int glyph, out int value)
    {
        value = 0;
        if (_glyphInfo == 0 || U16(_glyphInfo + field) is not (> 0 and var offset))
        {
            return false;
        }

        int table = _glyphInfo + offset;
        int index = CoverageIndex(table + U16(table), glyph);
        if (index < 0 || index >= U16(table + 2))
        {
            return false;
        }

        value = S16(table + 4 + (4 * index));
        return true;
    }

    public bool TryGetItalicsCorrection(int glyph, out int value) => TryGlyphValue(0, glyph, out value);

    public bool TryGetTopAccent(int glyph, out int value) => TryGlyphValue(2, glyph, out value);

    public int MinConnectorOverlap => _variants == 0 ? 0 : U16(_variants);

    public MathGlyphConstruction? Construction(int glyph, bool vertical)
    {
        if (_variants == 0 || U16(_variants + (vertical ? 2 : 4)) is not (> 0 and var coverage))
        {
            return null;
        }

        int index = CoverageIndex(_variants + coverage, glyph);
        int verticalCount = U16(_variants + 6);
        if (index < 0 || index >= (vertical ? verticalCount : U16(_variants + 8)))
        {
            return null;
        }

        int offset = U16(_variants + 10 + (2 * (vertical ? index : verticalCount + index)));
        if (offset == 0)
        {
            return null;
        }

        int at = _variants + offset;
        var result = new MathGlyphConstruction();
        int count = Math.Min(U16(at + 2), MaxRecords);
        var variants = new List<(int, int)>(count);
        for (int i = 0; i < count && at + 8 + (4 * i) <= _data.Length; i++)
        {
            variants.Add((U16(at + 4 + (4 * i)), U16(at + 6 + (4 * i))));
        }

        result.Variants = [.. variants];
        if (U16(at) is > 0 and var assembly)
        {
            int a = at + assembly;
            result.ItalicsCorrection = S16(a);
            int parts = Math.Min(U16(a + 4), MaxRecords);
            var list = new List<MathGlyphPart>(parts);
            for (int i = 0; i < parts && a + 16 + (10 * i) <= _data.Length; i++)
            {
                int p = a + 6 + (10 * i);
                list.Add(new MathGlyphPart(U16(p), U16(p + 2), U16(p + 4), U16(p + 6), (U16(p + 8) & 1) != 0));
            }

            result.Parts = [.. list];
        }

        return result;
    }
}

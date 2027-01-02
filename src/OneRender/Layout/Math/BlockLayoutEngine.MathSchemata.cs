using System;
using System.Collections.Generic;
using OneRender.Style;
using OneRender.Text;
using OneRender.Tree;
using OneFont;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Dom;

namespace OneRender.Layout;

// Fractions, radicals, scripts, limits and padding (MathML Core sections 3.3 and 3.4).
public sealed partial class BlockLayoutEngine
{
    private void MathFraction(Box c, Node element, List<Box> items, Fragment frag, MathStretch? stretch, MathContent content)
    {
        ref readonly ComputedValues v = ref c.Values;
        bool compact = v.Ext.MathCompact;
        double rule = Constant(in v, MathConstant.FractionRuleThickness);
        if (TryMathLength(element, "linethickness", in v, rule, out double given))
        {
            rule = Math.Max(0, given);
        }

        MathBox num = MathChild(items[0], frag, CoreOperator(items[0]).IsNull ? null : stretch);
        MathBox den = MathChild(items[1], frag);
        double width = Math.Max(num.Width, den.Width);
        double up, down;
        if (rule > 0)
        {
            double axis = MathAxis(in v);
            up = Math.Max(
                Constant(in v, compact ? MathConstant.FractionNumeratorShiftUp : MathConstant.FractionNumeratorDisplayStyleShiftUp),
                axis + (rule / 2) + Constant(in v, compact ? MathConstant.FractionNumeratorGapMin : MathConstant.FractionNumDisplayStyleGapMin) + num.InkDescent);
            down = Math.Max(
                Constant(in v, compact ? MathConstant.FractionDenominatorShiftDown : MathConstant.FractionDenominatorDisplayStyleShiftDown),
                (rule / 2) + Constant(in v, compact ? MathConstant.FractionDenominatorGapMin : MathConstant.FractionDenomDisplayStyleGapMin) + den.InkAscent - axis);
            content.Asc = content.InkAsc = axis + (rule / 2);
            content.Desc = content.InkDesc = Math.Max(0, (rule / 2) - axis);
            content.Rules.Add((0, -axis - (rule / 2), double.NaN, rule));
        }
        else
        {
            up = Constant(in v, compact ? MathConstant.StackTopShiftUp : MathConstant.StackTopDisplayStyleShiftUp);
            down = Constant(in v, compact ? MathConstant.StackBottomShiftDown : MathConstant.StackBottomDisplayStyleShiftDown);
            double delta = Constant(in v, compact ? MathConstant.StackGapMin : MathConstant.StackDisplayStyleGapMin)
                - (down - den.InkAscent + (up - num.InkDescent));
            if (delta > 0)
            {
                up += delta / 2;
                down += delta - (delta / 2);
            }
        }

        content.Centered = true;
        content.Add(num, (width - num.Width) / 2, -up);
        content.Add(den, (width - den.Width) / 2, down);
        content.W = width;
    }

    private void MathRadical(Box c, List<Box> items, Fragment frag, MathContent content, bool hasIndex)
    {
        ref readonly ComputedValues v = ref c.Values;

        // The base: an mroot's first child, or an msqrt's children in a row.
        var inner = new MathContent();
        MathBox index = default;
        if (hasIndex)
        {
            MathBox only = MathChild(items[0], frag);
            index = MathChild(items[1], frag);
            inner.Add(only, 0, 0);
            inner.W = only.Width;
        }
        else
        {
            MathBox[] boxes = MathStretchedChildren(items, frag, null);
            double x = 0, italic = 0;
            for (int i = 0; i < boxes.Length; i++)
            {
                bool isOperator = TryOperator(items[i], out MathOperatorInfo info);
                bool slanted = !isOperator && boxes[i].Italic != 0;
                x += slanted ? 0 : italic;
                x += isOperator ? info.LeftSpace : 0;
                inner.Add(boxes[i], x, 0);
                x += boxes[i].Width + (isOperator ? info.RightSpace : 0);
                italic = slanted ? boxes[i].Italic : 0;
            }

            inner.W = x + italic;
        }

        double rule = Constant(in v, MathConstant.RadicalRuleThickness);
        double gap = Constant(in v, v.Ext.MathCompact ? MathConstant.RadicalVerticalGap : MathConstant.RadicalDisplayStyleVerticalGap);
        double extra = Constant(in v, MathConstant.RadicalExtraAscender);

        // The surd: the square root sign, stretched to the base.
        bool rtl = v.Direction == DirectionKind.Rtl;
        ShapedText shaped = _fonts.Shape("\u221A", in v, rtl);
        MathGlyphs surd = default;
        FontFace? face = null;
        double size = v.FontSize, target = rule + gap + inner.InkAsc + inner.InkDesc;
        if (shaped.Segments.Length > 0 && shaped.GlyphCount > 0)
        {
            face = shaped.Segments[0].Face.Face;
            MathFont math = MathFont.Of(face);
            int glyph = shaped.GlyphIds[0];
            if (math.Construction(glyph, vertical: true) is { } construction)
            {
                surd = StretchGlyph(face, math, construction, glyph, size, true, target);
            }
            else
            {
                surd = SingleGlyph(face, math, glyph, size);
                double natural = surd.Asc + surd.Desc;
                if (natural > 0 && target > natural)
                {
                    // A font with no larger forms: the sign is drawn at the size that covers the base.
                    size *= Math.Min(target / natural, 20);
                    surd = SingleGlyph(face, math, glyph, size);
                }
            }
        }

        double asc = Math.Max(inner.Asc, inner.InkAsc + gap + rule + extra);
        double surdHeight = surd.Asc + surd.Desc;
        double desc = Math.Max(inner.Desc, surdHeight + extra - asc);
        double blockSize = asc + desc;

        double kernBefore = 0, kernAfter = 0, indexWidth = 0, start = 0;
        double indexShift = 0;
        if (hasIndex)
        {
            kernBefore = Math.Max(0, Constant(in v, MathConstant.RadicalKernBeforeDegree));
            kernAfter = Math.Max(-index.Width, Constant(in v, MathConstant.RadicalKernAfterDegree));
            indexWidth = index.Width;
            start = kernBefore + indexWidth + kernAfter;
            double raise = Constant(in v, MathConstant.RadicalDegreeBottomRaisePercent) * blockSize;
            indexShift = desc - raise - index.Descent;
        }

        if (face is not null)
        {
            // The sign's top is the overbar's top.
            double top = -asc + extra;
            content.Surd = (c, face, size, surd, start, top + surd.Asc);
        }

        double baseX = start + surd.W;
        content.Rules.Add((baseX, -asc + extra, inner.W, rule));
        foreach ((MathBox box, double x, double shift) in inner.Items)
        {
            content.Add(box, baseX + x, shift);
        }

        if (hasIndex)
        {
            content.Add(index, kernBefore, indexShift);
        }

        content.Asc = Math.Max(content.Asc, asc);
        content.Desc = Math.Max(content.Desc, desc);
        content.InkAsc = Math.Max(content.InkAsc, asc - extra);
        content.InkDesc = Math.Max(content.InkDesc, surdHeight + extra - asc);
        content.W = baseX + inner.W;
    }

    private bool IsLargeOperator(Box b) => TryOperator(b, out MathOperatorInfo info) && (info.Traits & OperatorTraits.LargeOp) != 0;

    private double SuperShift(Box c, in MathBox based, in MathBox super, bool cramped)
    {
        ref readonly ComputedValues v = ref c.Values;
        return Math.Max(
            Constant(in v, cramped ? MathConstant.SuperscriptShiftUpCramped : MathConstant.SuperscriptShiftUp),
            Math.Max(
                Constant(in v, MathConstant.SuperscriptBottomMin) + super.InkDescent,
                based.InkAscent - Constant(in v, MathConstant.SuperscriptBaselineDropMax)));
    }

    private double SubShift(Box c, in MathBox based, in MathBox sub)
    {
        ref readonly ComputedValues v = ref c.Values;
        return Math.Max(
            Constant(in v, MathConstant.SubscriptShiftDown),
            Math.Max(
                sub.InkAscent - Constant(in v, MathConstant.SubscriptTopMax),
                Constant(in v, MathConstant.SubscriptBaselineDropMin) + based.InkDescent));
    }

    // Keeps a subscript and a superscript apart (section 3.4.1.4).
    private void Separate(Box c, in MathBox sub, in MathBox super, ref double subShift, ref double superShift)
    {
        ref readonly ComputedValues v = ref c.Values;
        double min = Constant(in v, MathConstant.SubSuperscriptGapMin);
        double gap = subShift - sub.InkAscent + (superShift - super.InkDescent);
        if (gap >= min)
        {
            return;
        }

        double delta = Constant(in v, MathConstant.SuperscriptBottomMaxWithSubscript) - (superShift - super.InkDescent);
        if (delta > 0)
        {
            delta = Math.Min(delta, min - gap);
            superShift += delta;
            gap += delta;
        }

        if (min - gap > 0)
        {
            subShift += min - gap;
        }
    }

    // math-shift: compact (section 4.4) holds inside radicals, under fraction bars and in subscripts.
    private bool IsCramped(Box c)
    {
        Box child = c;
        for (Box up = c.Parent; !up.IsNull && TryMathElement(up, out _, out MathTag tag); child = up, up = up.Parent)
        {
            if (tag is MathTag.Sqrt or MathTag.Root
                || (tag == MathTag.Fraction && child != up.FirstChild)
                || (tag is MathTag.Sub or MathTag.SubSup && child == up.FirstChild.NextSibling))
            {
                return true;
            }
        }

        return false;
    }

    private void MathScripts(Box c, MathTag tag, List<Box> items, Fragment frag, MathStretch? stretch, MathContent content)
    {
        ref readonly ComputedValues v = ref c.Values;
        MathBox based = MathChild(items[0], frag, CoreOperator(items[0]).IsNull ? null : stretch);
        MathBox first = MathChild(items[1], frag);
        MathBox second = items.Count > 2 ? MathChild(items[2], frag) : default;
        bool large = IsLargeOperator(items[0]);
        double largeItalic = large ? based.Italic : 0, italic = large ? 0 : based.Italic;
        double space = Constant(in v, MathConstant.SpaceAfterScript);
        content.Add(based, 0, 0);
        double width = based.Width;
        if (tag == MathTag.Sub)
        {
            content.Add(first, based.Width - largeItalic, SubShift(c, in based, in first));
            width = based.Width - largeItalic + first.Width + space;
        }
        else if (tag == MathTag.Sup)
        {
            content.Add(first, based.Width + italic, -SuperShift(c, in based, in first, IsCramped(c)));
            width = based.Width + italic + first.Width + space;
        }
        else
        {
            double down = SubShift(c, in based, in first), up = SuperShift(c, in based, in second, IsCramped(c));
            Separate(c, in first, in second, ref down, ref up);
            content.Add(first, based.Width - largeItalic, down);
            content.Add(second, based.Width + italic, -up);
            width = Math.Max(based.Width - largeItalic + first.Width, based.Width + italic + second.Width) + space;
        }

        content.W = width;
    }

    private bool IsPrescriptsBox(Box b) => TryMathElement(b, out Node element, out _) && element.LocalName == "mprescripts";

    private bool ValidMultiscripts(List<Box> items)
    {
        if (items.Count == 0 || IsPrescriptsBox(items[0]))
        {
            return false;
        }

        int separator = -1;
        for (int i = 1; i < items.Count; i++)
        {
            if (IsPrescriptsBox(items[i]))
            {
                if (separator >= 0)
                {
                    return false;
                }

                separator = i;
            }
        }

        return separator < 0 ? (items.Count - 1) % 2 == 0 : (separator - 1) % 2 == 0 && (items.Count - separator - 1) % 2 == 0;
    }

    private void MathMultiscripts(Box c, List<Box> items, Fragment frag, MathStretch? stretch, MathContent content)
    {
        ref readonly ComputedValues v = ref c.Values;
        var boxes = new MathBox[items.Count];
        for (int i = 0; i < items.Count; i++)
        {
            boxes[i] = MathChild(items[i], frag, i == 0 && !CoreOperator(items[0]).IsNull ? stretch : null);
        }

        int separator = items.FindIndex(1, IsPrescriptsBox);
        int postEnd = separator < 0 ? items.Count : separator;
        MathBox based = boxes[0];
        bool cramped = IsCramped(c);
        double down = 0, up = 0;
        for (int i = 1; i + 1 < items.Count; i += 2)
        {
            if (i == separator)
            {
                i--;
                continue;
            }

            double pairDown = SubShift(c, in based, in boxes[i]), pairUp = SuperShift(c, in based, in boxes[i + 1], cramped);
            Separate(c, in boxes[i], in boxes[i + 1], ref pairDown, ref pairUp);
            down = Math.Max(down, pairDown);
            up = Math.Max(up, pairUp);
        }

        bool large = IsLargeOperator(items[0]);
        double largeItalic = large ? based.Italic : 0, italic = large ? 0 : based.Italic;
        double space = Constant(in v, MathConstant.SpaceAfterScript);
        double x = 0, width = 0;
        if (separator >= 0)
        {
            for (int i = separator + 1; i + 1 < items.Count; i += 2)
            {
                x += space;
                double pair = Math.Max(boxes[i].Width, boxes[i + 1].Width);
                content.Add(boxes[i], x + pair - boxes[i].Width, down);
                content.Add(boxes[i + 1], x + pair - boxes[i + 1].Width, -up);
                x += pair;
            }

            content.Add(boxes[separator], x, 0);
        }

        content.Add(based, x, 0);
        x += based.Width;
        width = x;
        for (int i = 1; i + 1 < postEnd; i += 2)
        {
            content.Add(boxes[i], x - largeItalic, down);
            content.Add(boxes[i + 1], x + italic, -up);
            width = Math.Max(width, x + Math.Max(boxes[i].Width - largeItalic, boxes[i + 1].Width + italic));
            x += Math.Max(boxes[i].Width, boxes[i + 1].Width) + space;
            width = Math.Max(width, x);
        }

        content.W = width;
    }

    private void MathUnderOver(Box c, Node element, MathTag tag, List<Box> items, Fragment frag, MathStretch? stretch, MathContent content)
    {
        ref readonly ComputedValues v = ref c.Values;
        bool isOperator = TryOperator(items[0], out MathOperatorInfo info);
        if (v.Ext.MathCompact && isOperator && (info.Traits & OperatorTraits.MovableLimits) != 0)
        {
            MathScripts(c, tag switch { MathTag.Under => MathTag.Sub, MathTag.Over => MathTag.Sup, _ => MathTag.SubSup }, items, frag, stretch, content);
            return;
        }

        // Operators that stretch along the line cover the widest of the others (section 3.4.2.2).
        var boxes = new MathBox[items.Count];
        var later = new bool[items.Count];
        double target = 0;
        bool any = false;
        for (int i = 0; i < items.Count; i++)
        {
            if (i == 0 && stretch is not null && isOperator)
            {
                boxes[0] = MathChild(items[0], frag, stretch);
                target = boxes[0].Width;
                any = true;
                continue;
            }

            later[i] = TryOperator(items[i], out MathOperatorInfo o) && (o.Traits & OperatorTraits.Stretchy) != 0 && o.InlineAxis;
            if (!later[i])
            {
                boxes[i] = MathChild(items[i], frag);
                target = Math.Max(target, boxes[i].Width);
                any = true;
            }
        }

        for (int i = items.Count - 1; i >= 0; i--)
        {
            if (!later[i])
            {
                continue;
            }

            boxes[i] = MathChild(items[i], frag, new MathStretch(true, any ? target : 0, 0));
            for (int k = i + 1; k < items.Count; k++)
            {
                if (!boxes[k].Frag.IsNull && !boxes[i].Frag.IsNull)
                {
                    _out.MoveBefore(boxes[i].Frag.Index, boxes[k].Frag.Index);
                    break;
                }
            }
        }

        MathBox based = boxes[0];
        int underAt = tag is MathTag.Under or MathTag.UnderOver ? 1 : -1;
        int overAt = tag == MathTag.Over ? 1 : tag == MathTag.UnderOver ? 2 : -1;
        bool large = isOperator && (info.Traits & OperatorTraits.LargeOp) != 0;
        bool wide = isOperator && (info.Traits & OperatorTraits.Stretchy) != 0 && info.InlineAxis;
        double largeItalic = large ? based.Italic : 0;

        // The extent along the line, around the base's center at 0.
        double min = -based.Width / 2, max = based.Width / 2;
        double attachment = 0;
        if (underAt > 0)
        {
            double half = boxes[underAt].Width / 2;
            max = Math.Max(max, half - (largeItalic / 2));
            min = Math.Min(min, -half - (largeItalic / 2));
        }

        if (overAt > 0)
        {
            MathBox over = boxes[overAt];
            attachment = double.IsNaN(over.Accent) ? over.Width / 2 : over.Accent + over.ML;
            max = Math.Max(max, over.Width - attachment + (largeItalic / 2));
            min = Math.Min(min, -attachment + (largeItalic / 2));
        }

        content.Add(based, -min - (based.Width / 2), 0);
        if (underAt > 0)
        {
            MathBox under = boxes[underAt];
            double shift, extra = 0;
            if (large)
            {
                shift = Math.Max(Constant(in v, MathConstant.LowerLimitBaselineDropMin), Constant(in v, MathConstant.LowerLimitGapMin) + under.InkAscent);
            }
            else if (wide)
            {
                // The gaps by WPT and the reference browser, which the text of MathML Core swaps.
                shift = Math.Max(Constant(in v, MathConstant.StretchStackBottomShiftDown), Constant(in v, MathConstant.StretchStackGapBelowMin) + under.InkAscent);
            }
            else
            {
                shift = MathBoolean(element, "accentunder") == true ? 0 : Constant(in v, MathConstant.UnderbarVerticalGap);
                extra = Constant(in v, MathConstant.UnderbarExtraDescender);
            }

            // For a large operator or a stretched one the shift is from the baseline; for a bar it is a gap under the base's ink.
            double down = large || wide ? based.InkDescent + shift : based.InkDescent + shift + under.InkAscent;
            content.Add(under, -min - (under.Width / 2) - (largeItalic / 2), down);
            content.Desc = Math.Max(content.Desc, under.Descent + down + extra);
        }

        if (overAt > 0)
        {
            MathBox over = boxes[overAt];
            double shift, extra = 0;
            if (large)
            {
                shift = Math.Max(Constant(in v, MathConstant.UpperLimitBaselineRiseMin), Constant(in v, MathConstant.UpperLimitGapMin) + over.InkDescent);
            }
            else if (wide)
            {
                shift = Math.Max(Constant(in v, MathConstant.StretchStackTopShiftUp), Constant(in v, MathConstant.StretchStackGapAboveMin) + over.InkDescent);
            }
            else
            {
                shift = MathBoolean(element, "accent") != true
                    ? Constant(in v, MathConstant.OverbarVerticalGap) + over.InkDescent
                    : Math.Max(0, Constant(in v, MathConstant.AccentBaseHeight) - based.Ascent);
                extra = Constant(in v, MathConstant.OverbarExtraAscender);
            }

            double up = based.InkAscent + shift;
            content.Add(over, -min - attachment + (largeItalic / 2), -up);
            content.Asc = Math.Max(content.Asc, over.Ascent + up + extra);
        }

        content.W = max - min;
        content.Centered = true;
    }

    private void MathPadded(Box c, Node element, List<Box> items, Fragment frag, MathStretch? stretch, MathContent content)
    {
        ref readonly ComputedValues v = ref c.Values;
        var inner = new MathContent();
        MathRow(c, element, items, frag, stretch, inner);
        double lspace = TryMathLength(element, "lspace", in v, double.NaN, out double l) ? Math.Max(0, l) : 0;
        double voffset = TryMathLength(element, "voffset", in v, double.NaN, out double o) ? o : 0;
        content.W = TryMathLength(element, "width", in v, double.NaN, out double w) ? Math.Max(0, w) : inner.W;
        foreach ((MathBox box, double x, double shift) in inner.Items)
        {
            content.Add(box, x + lspace, shift - voffset);
        }

        content.Asc = TryMathLength(element, "height", in v, double.NaN, out double h) ? Math.Max(0, h) : inner.Asc;
        content.Desc = TryMathLength(element, "depth", in v, double.NaN, out double d) ? Math.Max(0, d) : inner.Desc;
        content.InkAsc = content.Asc;
        content.InkDesc = content.Desc;
        content.Italic = inner.Italic;
    }
}

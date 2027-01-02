using System;
using System.Collections.Generic;
using System.Text;
using OneRender.Style;
using OneRender.Text;
using OneRender.Tree;
using OneFont;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Dom;

namespace OneRender.Layout;

// Operators and rows (MathML Core sections 3.2.4, 3.3.1 and 5.3).
public sealed partial class BlockLayoutEngine
{
    private const int MaxAssemblyGlyphs = 2000;

    private struct MathOperatorInfo
    {
        public Box Core;
        public double LeftSpace, RightSpace, MinSize, MaxSize;
        public OperatorTraits Traits;
        public bool InlineAxis;
        public bool MinIsPercent, MaxIsPercent;
    }

    // The text of an mo that holds nothing but text, and its text box.
    private static string? OperatorText(Box mo, out Box text)
    {
        text = default;
        if (mo.ChildLayout != ChildLayout.Inline)
        {
            return null;
        }

        Box first = mo.FirstChild;
        if (first.IsNull || first.Kind != BoxKind.Text || !first.NextSibling.IsNull || first.Text.Length > 64)
        {
            return null;
        }

        text = first;
        return first.Text.Trim(" \t\n\f\r").ToString();
    }

    private static bool IsGrouping(MathTag tag) => tag is MathTag.Row or MathTag.Padded;

    private bool IsSpaceLike(Box b, int depth = 0)
    {
        if (!TryMathElement(b, out Node element, out MathTag tag))
        {
            return false;
        }

        if (tag == MathTag.Space || element.LocalName == "mtext")
        {
            return true;
        }

        if (!IsGrouping(tag) || element.LocalName is "math" or "mtable" || depth > 16)
        {
            return false;
        }

        for (Box child = b.FirstChild; !child.IsNull; child = child.NextSibling)
        {
            if ((child.Flags & BoxTraits.OutOfFlow) == 0 && !(child.IsAnonymous && IsBlankText(child)) && !IsSpaceLike(child, depth + 1))
            {
                return false;
            }
        }

        return true;
    }

    // Section 3.2.4.1: the mo at the core of an embellished operator, or the null box.
    private Box CoreOperator(Box b, int depth = 0)
    {
        if (depth > 32 || !TryMathElement(b, out Node element, out MathTag tag))
        {
            return default;
        }

        if (tag == MathTag.Operator)
        {
            return b;
        }

        if (tag is MathTag.Token or MathTag.Space or MathTag.Sqrt or MathTag.Root || element.LocalName == "math")
        {
            return default;
        }

        Box only = default;
        for (Box child = b.FirstChild; !child.IsNull; child = child.NextSibling)
        {
            if ((child.Flags & BoxTraits.OutOfFlow) != 0 || (child.IsAnonymous && IsBlankText(child)))
            {
                continue;
            }

            if (!IsGrouping(tag))
            {
                return CoreOperator(child, depth + 1);
            }

            if (IsSpaceLike(child))
            {
                continue;
            }

            if (!only.IsNull)
            {
                return default;
            }

            only = child;
        }

        return only.IsNull ? default : CoreOperator(only, depth + 1);
    }

    // The form, from the place of the outermost embellished operator around core among its siblings (section 3.2.4.2).
    private OperatorForm FormOf(Box core, out bool explicitForm, Node element)
    {
        explicitForm = true;
        switch (element.GetAttribute("form")?.ToLowerInvariant())
        {
            case "prefix":
                return OperatorForm.Prefix;
            case "infix":
                return OperatorForm.Infix;
            case "postfix":
                return OperatorForm.Postfix;
        }

        explicitForm = false;
        Box outer = core;
        while (outer.Parent is { IsNull: false } up && CoreOperator(up) == core)
        {
            outer = up;
        }

        Box parent = outer.Parent;
        if (parent.IsNull || !TryMathElement(parent, out _, out MathTag tag))
        {
            return OperatorForm.Infix;
        }

        if (tag is MathTag.Row or MathTag.Padded or MathTag.Sqrt)
        {
            Box first = default, last = default;
            int count = 0;
            for (Box child = parent.FirstChild; !child.IsNull; child = child.NextSibling)
            {
                if ((child.Flags & BoxTraits.OutOfFlow) == 0 && !(child.IsAnonymous && IsBlankText(child)) && !IsSpaceLike(child))
                {
                    first = first.IsNull ? child : first;
                    last = child;
                    count++;
                }
            }

            return count > 1 && outer == first ? OperatorForm.Prefix : count > 1 && outer == last ? OperatorForm.Postfix : OperatorForm.Infix;
        }

        bool scripted = tag is MathTag.Sub or MathTag.Sup or MathTag.SubSup or MathTag.Under or MathTag.Over or MathTag.UnderOver or MathTag.Multi;
        return scripted && parent.FirstChild != outer ? OperatorForm.Postfix : OperatorForm.Infix;
    }

    private static bool? MathBoolean(Node element, string name) => element.GetAttribute(name)?.ToLowerInvariant() switch
    {
        "true" => true,
        "false" => false,
        _ => null,
    };

    private bool TryOperator(Box b, out MathOperatorInfo info)
    {
        info = default;
        Box core = CoreOperator(b);
        if (core.IsNull || !TryMathElement(core, out Node element, out _))
        {
            return false;
        }

        ref readonly ComputedValues v = ref core.Values;
        string text = OperatorText(core, out _) ?? string.Empty;
        OperatorForm form = FormOf(core, out bool explicitForm, element);
        MathOperators.Entry entry = MathOperators.Find(text, form, !explicitForm);
        OperatorTraits traits = entry.Traits;
        foreach ((string name, OperatorTraits trait) in ((string, OperatorTraits)[])[("stretchy", OperatorTraits.Stretchy), ("symmetric", OperatorTraits.Symmetric), ("largeop", OperatorTraits.LargeOp), ("movablelimits", OperatorTraits.MovableLimits)])
        {
            if (MathBoolean(element, name) is { } set)
            {
                traits = set ? traits | trait : traits & ~trait;
            }
        }

        double em = v.FontSize;
        info.Core = core;
        info.Traits = traits;
        info.LeftSpace = entry.LeftSpace * em / 18;
        info.RightSpace = entry.RightSpace * em / 18;
        if (TryMathLength(element, "lspace", in v, info.LeftSpace, out double left))
        {
            info.LeftSpace = left;
        }

        if (TryMathLength(element, "rspace", in v, info.RightSpace, out double right))
        {
            info.RightSpace = right;
        }

        // Percentages of minsize and maxsize are of the unstretched glyph's height, known where it is stretched.
        info.MinSize = 100;
        info.MinIsPercent = true;
        info.MaxSize = double.PositiveInfinity;
        if (TryMathLength(element, "minsize", in v, 100, out double min))
        {
            info.MinSize = min;
            info.MinIsPercent = element.GetAttribute("minsize")!.Trim().EndsWith('%');
        }

        if (TryMathLength(element, "maxsize", in v, 100, out double max))
        {
            info.MaxSize = max;
            info.MaxIsPercent = element.GetAttribute("maxsize")!.Trim().EndsWith('%');
        }

        info.InlineAxis = text.Length > 0 && Rune.DecodeFromUtf16(text, out Rune rune, out int used) == System.Buffers.OperationStatus.Done && used == text.Length && MathOperators.StretchesInline(rune.Value);
        return true;
    }

    // An mo: drawn at a larger size when it stretches or is a large operator in display style, else laid out as text.
    private MathBox MathOperator(Box b, Node element, Fragment parent, MathStretch? stretch)
    {
        ref readonly ComputedValues v = ref b.Values;
        string? text = OperatorText(b, out Box textBox);
        if (text is null || !TryOperator(b, out MathOperatorInfo info)
            || Rune.DecodeFromUtf16(text, out _, out int used) != System.Buffers.OperationStatus.Done || used != text.Length)
        {
            return MathToken(b, parent);
        }

        bool stretchy = (info.Traits & OperatorTraits.Stretchy) != 0 && stretch is { } s && s.Inline == info.InlineAxis;
        bool large = (info.Traits & OperatorTraits.LargeOp) != 0 && !v.Ext.MathCompact && !((info.Traits & OperatorTraits.Stretchy) != 0 && info.InlineAxis);
        if (!stretchy && !large)
        {
            return MathToken(b, parent);
        }

        bool rtl = v.Direction == DirectionKind.Rtl;
        ShapedText shaped = _fonts.Shape(text, in v, rtl);
        if (shaped.Segments.Length != 1 || shaped.GlyphCount != 1 || shaped.MissingGlyphCount > 0)
        {
            return MathToken(b, parent);
        }

        FontFace face = shaped.Segments[0].Face.Face;
        int glyph = shaped.GlyphIds[0];
        double size = v.FontSize, scale = size / face.UnitsPerEm;
        MathFont math = MathFont.Of(face);
        double axis = MathAxis(in v);
        MathGlyphs glyphs;
        double shift = 0;
        if (stretchy && info.InlineAxis)
        {
            if (math.Construction(glyph, vertical: false) is not { } horizontal)
            {
                return MathToken(b, parent);
            }

            glyphs = StretchGlyph(face, math, horizontal, glyph, size, false, stretch!.Value.Asc);
        }
        else
        {
            if (math.Construction(glyph, vertical: true) is not { } vertical)
            {
                return MathToken(b, parent);
            }

            if (stretchy)
            {
                double asc = stretch!.Value.Asc, desc = stretch.Value.Desc;
                if ((info.Traits & OperatorTraits.Symmetric) != 0)
                {
                    double half = Math.Max(asc - axis, desc + axis);
                    (asc, desc) = (half + axis, half - axis);
                }

                GlyphBounds bounds = face.GetGlyphBounds(glyph);
                double unstretched = (bounds.MaxY - bounds.MinY) * scale;
                double min = info.MinIsPercent ? info.MinSize / 100 * unstretched : info.MinSize;
                double max = info.MaxIsPercent ? info.MaxSize / 100 * unstretched : info.MaxSize;
                min = Math.Max(0, min);
                max = Math.Max(min, max);
                double total = asc + desc;
                if (total <= 0)
                {
                    asc = (min / 2) + axis;
                    desc = min - asc;
                }
                else if (total < min || total > max)
                {
                    double to = total < min ? min : max;
                    asc = Math.Max(0, ((asc - axis) * to / total) + axis);
                    desc = to - asc;
                }

                glyphs = StretchGlyph(face, math, vertical, glyph, size, true, asc + desc);
                shift = (glyphs.Asc - glyphs.Desc - (asc - desc)) / 2;
            }
            else
            {
                glyphs = StretchGlyph(face, math, vertical, glyph, size, true, Constant(in v, MathConstant.DisplayOperatorMinHeight));
                shift = (info.Traits & OperatorTraits.Symmetric) != 0 ? (glyphs.Asc - glyphs.Desc - (2 * axis)) / 2 : 0;
            }
        }

        double pl = v.BorderLeftWidth + v.PaddingLeft.Resolve(0), pr = v.BorderRightWidth + v.PaddingRight.Resolve(0);
        double pt = v.BorderTopWidth + v.PaddingTop.Resolve(0), pb = v.BorderBottomWidth + v.PaddingBottom.Resolve(0);
        double inkAsc = glyphs.Asc - shift, inkDesc = glyphs.Desc + shift;
        var box = new MathBox
        {
            W = glyphs.W + pl + pr,
            Asc = inkAsc + pt,
            Desc = inkDesc + pb,
            InkAsc = inkAsc + pt,
            InkDesc = inkDesc + pb,
            Italic = glyphs.Italic,
            Accent = double.NaN,
        };
        Fragment frag = _out.AddBox(parent, b, new Rect(0, 0, box.W, box.Asc + box.Desc));
        _out.SetBaseline(frag, box.Asc);
        SetMathEdges(frag, in v);
        MathText(frag, textBox, face, size, glyphs, pl, box.Asc + shift, rtl);
        box.Frag = frag;
        return box;
    }

    // One glyph at its natural size, with its ink box.
    private static MathGlyphs SingleGlyph(FontFace face, MathFont math, int glyph, double size)
    {
        double scale = size / face.UnitsPerEm;
        GlyphBounds b = face.GetGlyphBounds(glyph);
        return new MathGlyphs
        {
            Ids = [glyph],
            X = [0],
            Y = [0],
            W = face.GetAdvance(glyph) * scale,
            Asc = b.IsEmpty ? 0 : b.MaxY * scale,
            Desc = b.IsEmpty ? 0 : -b.MinY * scale,
            Italic = math.TryGetItalicsCorrection(glyph, out int italic) ? italic * scale : 0,
        };
    }

    // Section 5.3.2: the first of the glyph, its size variants and its assembly that covers the target, else the last of them.
    private static MathGlyphs StretchGlyph(FontFace face, MathFont math, MathGlyphConstruction construction, int glyph, double size, bool vertical, double target)
    {
        double scale = size / face.UnitsPerEm;
        MathGlyphs best = SingleGlyph(face, math, glyph, size);
        if ((vertical ? best.Asc + best.Desc : best.W) >= target - 0.01)
        {
            return best;
        }

        foreach ((int variant, int advance) in construction.Variants)
        {
            best = SingleGlyph(face, math, variant, size);
            if (advance * scale >= target - 0.01)
            {
                return best;
            }
        }

        return Assemble(face, math, construction, size, vertical, target) ?? best;
    }

    // Section 5.3.1: each extender is repeated as often as needed and the parts overlap alike.
    private static MathGlyphs? Assemble(FontFace face, MathFont math, MathGlyphConstruction construction, double size, bool vertical, double target)
    {
        double scale = size / face.UnitsPerEm;
        MathGlyphPart[] parts = construction.Parts;
        int minOverlap = math.MinConnectorOverlap;
        long ext = 0, non = 0;
        int extCount = 0, nonCount = 0;
        for (int i = 0; i < parts.Length; i++)
        {
            MathGlyphPart p = parts[i];

            // Only the ends that meet another part have to overlap it: fonts give the outer ends of the assembly no connector.
            if (((i != 0 || p.Extender) && p.StartConnector < minOverlap) || ((i != parts.Length - 1 || p.Extender) && p.EndConnector < minOverlap))
            {
                return null;
            }

            if (p.Extender)
            {
                ext += p.FullAdvance;
                extCount++;
            }
            else
            {
                non += p.FullAdvance;
                nonCount++;
            }
        }

        double growth = ext - ((double)minOverlap * extCount);
        if (extCount == 0 || growth <= 0 || !(scale > 0) || !double.IsFinite(target))
        {
            return null;
        }

        double units = target / scale;
        double repeat = Math.Max(0, Math.Ceiling((units - non + (minOverlap * (nonCount - 1))) / growth));
        if (nonCount + (repeat * extCount) > MaxAssemblyGlyphs)
        {
            repeat = Math.Max(0, (MaxAssemblyGlyphs - nonCount) / extCount);
        }

        int r = (int)repeat;
        int count = nonCount + (r * extCount);
        if (count <= 0 || count > MaxAssemblyGlyphs)
        {
            return null;
        }

        double overlap = 0;
        if (count > 1)
        {
            overlap = (non + ((double)r * ext) - units) / (count - 1);
            for (int i = 0; i < parts.Length; i++)
            {
                if (i != 0 || parts[i].Extender)
                {
                    overlap = Math.Min(overlap, parts[i].StartConnector);
                }

                if (i != parts.Length - 1 || parts[i].Extender)
                {
                    overlap = Math.Min(overlap, parts[i].EndConnector);
                }
            }
        }

        double length = (non + ((double)r * ext) - (overlap * (count - 1))) * scale;
        var ids = new int[count];
        var x = new double[count];
        var y = new double[count];
        double at = 0, width = 0, asc = 0, desc = 0;
        int n = 0;
        foreach (MathGlyphPart p in parts)
        {
            for (int k = p.Extender ? r : 1; k > 0 && n < count; k--, n++)
            {
                ids[n] = p.Glyph;
                GlyphBounds b = face.GetGlyphBounds(p.Glyph);
                if (vertical)
                {
                    // Each part's ink bottom is at its place, going up from the baseline.
                    y[n] = -at + (b.IsEmpty ? 0 : b.MinY * scale);
                    width = Math.Max(width, face.GetAdvance(p.Glyph) * scale);
                }
                else
                {
                    x[n] = at;
                    asc = Math.Max(asc, b.IsEmpty ? 0 : b.MaxY * scale);
                    desc = Math.Max(desc, b.IsEmpty ? 0 : -b.MinY * scale);
                }

                at += (p.FullAdvance - overlap) * scale;
            }
        }

        return new MathGlyphs
        {
            Ids = ids,
            X = x,
            Y = y,
            W = vertical ? width : length,
            Asc = vertical ? length : asc,
            Desc = vertical ? 0 : desc,
            Italic = construction.ItalicsCorrection * scale,
        };
    }

    private bool StretchesAcross(Box b) => TryOperator(b, out MathOperatorInfo info) && (info.Traits & OperatorTraits.Stretchy) != 0 && !info.InlineAxis;

    // Lays the items of a row out, stretching the operators that ask for it to cover the others (section 3.3.1.1).
    private MathBox[] MathStretchedChildren(List<Box> items, Fragment frag, MathStretch? stretch)
    {
        var boxes = new MathBox[items.Count];
        if (stretch is { } given)
        {
            for (int i = 0; i < items.Count; i++)
            {
                boxes[i] = MathChild(items[i], frag, CoreOperator(items[i]).IsNull ? null : given);
            }

            return boxes;
        }

        var later = new bool[items.Count];
        double asc = 0, desc = 0;
        bool any = false;
        for (int i = 0; i < items.Count; i++)
        {
            later[i] = StretchesAcross(items[i]);
            if (!later[i])
            {
                boxes[i] = MathChild(items[i], frag);
                asc = any ? Math.Max(asc, boxes[i].InkAscent) : boxes[i].InkAscent;
                desc = any ? Math.Max(desc, boxes[i].InkDescent) : boxes[i].InkDescent;
                any = true;
            }
        }

        var target = new MathStretch(false, asc, desc);
        for (int i = items.Count - 1; i >= 0; i--)
        {
            if (!later[i])
            {
                continue;
            }

            // With nothing beside them to cover, the items get an empty size, which leaves an operator as it is. A row around an
            // operator is laid out on its own instead, so that the operator covers the spaces beside it (as the reference browser does).
            bool group = !any && TryMathElement(items[i], out _, out MathTag tag) && tag is MathTag.Row or MathTag.Padded;
            boxes[i] = MathChild(items[i], frag, group ? null : target);

            // Keep the fragments in document order.
            for (int k = i + 1; k < items.Count; k++)
            {
                if (!boxes[k].Frag.IsNull && !boxes[i].Frag.IsNull)
                {
                    _out.MoveBefore(boxes[i].Frag.Index, boxes[k].Frag.Index);
                    break;
                }
            }
        }

        return boxes;
    }

    private void MathRow(Box c, Node element, List<Box> items, Fragment frag, MathStretch? stretch, MathContent content)
    {
        bool addSpace = element.LocalName == "math" || CoreOperator(c).IsNull;
        MathBox[] boxes = MathStretchedChildren(items, frag, stretch);
        double x = 0, italic = 0;
        for (int i = 0; i < boxes.Length; i++)
        {
            bool isOperator = TryOperator(items[i], out MathOperatorInfo info);
            bool slanted = !isOperator && boxes[i].Italic != 0;
            if (!slanted)
            {
                x += italic;
            }

            if (isOperator && addSpace)
            {
                x += info.LeftSpace;
            }

            content.Add(boxes[i], x, 0);
            x += boxes[i].Width;
            italic = slanted ? boxes[i].Italic : 0;
            if (isOperator && addSpace)
            {
                x += info.RightSpace;
            }
        }

        content.Italic = italic;
        content.W = Math.Max(0, x + italic);
    }
}

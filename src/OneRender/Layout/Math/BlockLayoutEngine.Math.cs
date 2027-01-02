using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using OneRender.Style;
using OneRender.Tree;
using OneFont;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Dom;

namespace OneRender.Layout;

// MathML Core layout (https://w3c.github.io/mathml-core/). A math element is laid out by a recursion over its box subtree that places
// each child by its ascent and descent; token elements, tables and boxes with another display are laid out as flow roots by the block
// engine and then placed the same way.
public sealed partial class BlockLayoutEngine
{
    // Math nested deeper than this is laid out as blocks, which the block engine does without recursion.
    private const int MaxMathDepth = 96;

    // Wide enough that a token's text never wraps for lack of room.
    private const double MathTokenRoom = 1e6;

    private int _mathDepth;
    private readonly List<Box> _mathAbsolutes = [];

    private struct MathBox
    {
        public Fragment Frag;
        public double W, Asc, Desc, InkAsc, InkDesc, Italic, Accent, ML, MR, MT, MB;

        public readonly double Width => W + ML + MR;

        public readonly double Ascent => Asc + MT;

        public readonly double Descent => Desc + MB;

        public readonly double InkAscent => InkAsc + MT;

        public readonly double InkDescent => InkDesc + MB;
    }

    // What a math layout algorithm gives: the metrics of the math content and where its children and bars go. X is from the content's
    // inline start, Shift is how far a child's baseline lies below the content's.
    private sealed class MathContent
    {
        public double W, Asc, Desc, InkAsc, InkDesc, Italic;
        public double Accent = double.NaN;
        public bool Centered; // in a content box of another width (fractions and limits)
        public readonly List<(MathBox Box, double X, double Shift)> Items = [];
        public readonly List<(double X, double Top, double W, double H)> Rules = []; // a NaN width is the content box's
        public (Box Text, FontFace Face, double Size, MathGlyphs Glyphs, double X, double Shift)? Surd;

        public void Add(in MathBox box, double x, double shift)
        {
            Items.Add((box, x, shift));
            Asc = Math.Max(Asc, box.Ascent - shift);
            Desc = Math.Max(Desc, box.Descent + shift);
            InkAsc = Math.Max(InkAsc, box.InkAscent - shift);
            InkDesc = Math.Max(InkDesc, box.InkDescent + shift);
        }
    }

    // Glyph ids and origins (x from the left, y down from the baseline) of an operator drawn at some size.
    private struct MathGlyphs
    {
        public int[] Ids;
        public double[] X, Y;
        public double W, Asc, Desc, Italic;
    }

    // The size a stretchy operator is asked to take: across the line (ink ascent and descent to cover) or along it (a width).
    private readonly record struct MathStretch(bool Inline, double Asc, double Desc);

    private enum MathTag : byte
    {
        Row,
        Token,
        Operator,
        Space,
        Fraction,
        Sqrt,
        Root,
        Sub,
        Sup,
        SubSup,
        Under,
        Over,
        UnderOver,
        Multi,
        Padded,
    }

    private bool TryMathElement(Box b, out Node element, out MathTag tag)
    {
        element = default;
        tag = MathTag.Token;
        if (b.Kind != BoxKind.Container || b.IsAnonymous || b.Node.IsNull || b.Node.Kind != StyledNodeKind.Element || _boxes.Styled.SourceDocument is not { } doc)
        {
            return false;
        }

        element = doc.GetNode(b.Node.SourceIndex);
        if (element.Namespace != ElementNamespace.MathMl)
        {
            return false;
        }

        tag = element.LocalName switch
        {
            "mi" or "mn" or "mtext" or "ms" or "annotation" or "annotation-xml" => MathTag.Token,
            "mo" => MathTag.Operator,
            "mspace" => MathTag.Space,
            "mfrac" => MathTag.Fraction,
            "msqrt" => MathTag.Sqrt,
            "mroot" => MathTag.Root,
            "msub" => MathTag.Sub,
            "msup" => MathTag.Sup,
            "msubsup" => MathTag.SubSup,
            "munder" => MathTag.Under,
            "mover" => MathTag.Over,
            "munderover" => MathTag.UnderOver,
            "mmultiscripts" => MathTag.Multi,
            "mpadded" => MathTag.Padded,
            _ => MathTag.Row,
        };
        return true;
    }

    // A box whose children the math algorithms place: a math element with math display (or a table cell of one) that has element children.
    private bool IsMathContainer(Box b, out Node element, out MathTag tag)
    {
        tag = MathTag.Token;
        element = default;
        return b.Kind == BoxKind.Container && b.Context is FormattingContext.Block or FormattingContext.FlowRoot or FormattingContext.TableCell
            && (b.Values.Display.IsMath || b.Context == FormattingContext.TableCell)
            && TryMathElement(b, out element, out tag) && tag is not (MathTag.Token or MathTag.Operator)
            && (b.ChildLayout != ChildLayout.Inline || tag == MathTag.Space) && _mathDepth < MaxMathDepth;
    }

    // The block engine reached a math element: lay its content out in the frame's content box.
    private void MathOpen(int ni, Box c, Node element, MathTag tag)
    {
        Fragment frag = new(_out, _frames[ni].Frag);
        double width = _frames[ni].ContentWidth;
        int absolutes = _mathAbsolutes.Count;
        MathContent content = MathLayout(c, element, tag, frag, null);
        double height = content.Asc + content.Desc;
        if (height > 0 || content.W > 0)
        {
            ResolveStrut(); // the box has content, so margins stop collapsing through it
        }

        double left = _frames[ni].ContentLeft, top = _frames[ni].ContentTop;

        // A block-level math element centers its content, and a table cell places it as text-align says.
        double offset = left, inset = 0;
        if (width > content.W)
        {
            ref readonly ComputedValues v = ref c.Values;
            bool rtl = v.Direction == DirectionKind.Rtl;
            if (element.LocalName == "math" && v.Display.Outside == OuterDisplay.Block)
            {
                offset += (width - content.W) / 2;
            }
            else if (c.Context == FormattingContext.TableCell)
            {
                // MathPlace puts the content at the start edge, which is the right one in a right-to-left cell.
                double start = rtl ? width - content.W : 0;
                double want = v.TextAlign switch
                {
                    TextAlignKind.Center => (width - content.W) / 2,
                    TextAlignKind.Left => 0,
                    TextAlignKind.Right => width - content.W,
                    TextAlignKind.End => width - content.W - start,
                    _ => start,
                };
                offset += want - start;
            }

            inset = offset - left;
        }

        else if (c.Values.Direction == DirectionKind.Rtl)
        {
            offset += width - content.W; // what does not fit overflows at the end, which is the left side
        }

        MathPlace(c, frag, content, offset, top, Math.Max(width, content.W), inset);

        // Their static position is where the math element's content starts.
        for (int i = absolutes; i < _mathAbsolutes.Count; i++)
        {
            QueueAbsolute(ni, _mathAbsolutes[i]);
        }

        _mathAbsolutes.RemoveRange(absolutes, _mathAbsolutes.Count - absolutes);
        ref Frame f = ref _frames[ni];
        f.Cursor = height;
        f.NextChild = -1;
        f.Flags |= FrameFlags.AnyChild;
        if (height > 0 || content.W > 0)
        {
            f.Flags |= FrameFlags.HasContent;
            f.FirstBaseline = top + content.Asc;
        }
    }

    // Moves the children of a laid-out content to their places and draws its bars. width is what a right-to-left box mirrors within.
    private void MathPlace(Box c, Fragment frag, MathContent content, double left, double top, double width, double inset = 0)
    {
        ref readonly ComputedValues v = ref c.Values;
        bool rtl = v.Direction == DirectionKind.Rtl;
        double mirror = rtl ? (2 * (left - inset)) + width : 0;
        double baseline = top + content.Asc;
        if (content.Centered && width > content.W)
        {
            left += (width - content.W) / 2;
            inset += (width - content.W) / 2;
            mirror = rtl ? (2 * (left - inset)) + width : 0;
        }

        foreach ((MathBox box, double x, double shift) in content.Items)
        {
            if (box.Frag.IsNull)
            {
                continue;
            }

            double px = left + x + box.ML;
            if (rtl)
            {
                // The margins are physical: they do not change sides with the order.
                px = mirror - (left + x) - box.Width + box.ML;
            }

            double py = baseline + shift - box.Asc;
            ref readonly ComputedValues cv = ref box.Frag.Box.Values;
            if (cv.Position == PositionKind.Relative)
            {
                RelativeOffset(in cv, width, double.NaN, rtl, out double dx, out double dy);
                px += dx;
                py += dy;
            }

            _out.SetBorderBox(box.Frag, new Rect(px, py, box.W, box.Asc + box.Desc));
        }

        if (content.Surd is { } surd)
        {
            double px = left + surd.X;
            if (rtl)
            {
                px = mirror - px - surd.Glyphs.W;
            }

            MathText(frag, surd.Text, surd.Face, surd.Size, surd.Glyphs, px, baseline + surd.Shift, rtl);
        }

        if (content.Rules.Count > 0)
        {
            _out.BeginGapRules(frag.Index);
            foreach ((double x, double y, double given, double h) in content.Rules)
            {
                double w = double.IsNaN(given) ? width : given;
                double px = double.IsNaN(given) ? left - inset : left + x;
                if (rtl)
                {
                    px = mirror - px - w;
                }

                _out.AddGapRule(new GapRuleRecord { Axis = GapRuleRecord.MathBar, Start = (float)px, End = (float)(px + w), Cross = (float)(baseline + y), Size = (float)h });
            }
        }
    }

    // The min-content and max-content width of a math element's content: what laying it out gives.
    private double MathContentWidth(Box c, Node element, MathTag tag)
    {
        Fragment under = _out.Count == 0 ? default : _out.Root;
        FragmentMark mark = under.IsNull ? _out.MarkRoot() : _out.Mark(under);
        Fragment frag = _out.AddBox(under, c, default);
        int absolutes = _mathAbsolutes.Count;
        double width = MathLayout(c, element, tag, frag, null).W;
        _mathAbsolutes.RemoveRange(absolutes, _mathAbsolutes.Count - absolutes);
        _out.Truncate(mark);
        _fragMade?.DropPlansFrom(mark.Count);
        return Math.Max(0, width);
    }

    private MathContent MathLayout(Box c, Node element, MathTag tag, Fragment frag, MathStretch? stretch)
    {
        _mathDepth++;
        _token.ThrowIfCancellationRequested();
        var items = new List<Box>();
        for (Box child = c.FirstChild; !child.IsNull; child = child.NextSibling)
        {
            if ((child.Flags & BoxTraits.OutOfFlow) != 0)
            {
                // Queued once the math element is placed, with the other positioned boxes.
                _mathAbsolutes.Add(child);
            }
            else if (child.Kind == BoxKind.Container && !(child.IsAnonymous && IsBlankText(child)))
            {
                items.Add(child);
            }
        }

        var content = new MathContent();
        switch (tag)
        {
            case MathTag.Space:
                MathSpace(c, element, content);
                break;
            case MathTag.Fraction when items.Count == 2:
                MathFraction(c, element, items, frag, stretch, content);
                break;
            case MathTag.Sqrt:
                MathRadical(c, items, frag, content, hasIndex: false);
                break;
            case MathTag.Root when items.Count == 2:
                MathRadical(c, items, frag, content, hasIndex: true);
                break;
            case MathTag.Sub or MathTag.Sup when items.Count == 2:
            case MathTag.SubSup when items.Count == 3:
                MathScripts(c, tag, items, frag, stretch, content);
                break;
            case MathTag.Under or MathTag.Over when items.Count == 2:
            case MathTag.UnderOver when items.Count == 3:
                MathUnderOver(c, element, tag, items, frag, stretch, content);
                break;
            case MathTag.Multi when ValidMultiscripts(items):
                MathMultiscripts(c, items, frag, stretch, content);
                break;
            case MathTag.Padded:
                MathPadded(c, element, items, frag, stretch, content);
                break;
            default:
                MathRow(c, element, items, frag, stretch, content);
                break;
        }

        _mathDepth--;
        return content;
    }

    private static bool IsBlankText(Box anonymous)
    {
        for (Box t = anonymous.FirstChild; !t.IsNull; t = t.NextSibling)
        {
            if (t.Kind != BoxKind.Text || !t.Text.IsWhiteSpace())
            {
                return false;
            }
        }

        return true;
    }

    // Lays out one child of a math box and returns it with its margin box metrics; the caller places it.
    private MathBox MathChild(Box b, Fragment parent, MathStretch? stretch = null)
    {
        ref readonly ComputedValues v = ref b.Values;
        MathBox result;
        if (TryMathElement(b, out Node element, out MathTag tag) && tag == MathTag.Operator && v.Display.IsMath)
        {
            result = MathOperator(b, element, parent, stretch);
        }
        else if (IsMathContainer(b, out element, out tag) && b.Context != FormattingContext.TableCell)
        {
            result = MathContainer(b, element, tag, parent, stretch);
        }
        else
        {
            result = MathToken(b, parent);
        }

        result.ML = v.MarginLeft.IsAuto ? 0 : v.MarginLeft.Resolve(0);
        result.MR = v.MarginRight.IsAuto ? 0 : v.MarginRight.Resolve(0);
        result.MT = v.MarginTop.IsAuto ? 0 : v.MarginTop.Resolve(0);
        result.MB = v.MarginBottom.IsAuto ? 0 : v.MarginBottom.Resolve(0);
        return result;
    }

    private MathBox MathContainer(Box b, Node element, MathTag tag, Fragment parent, MathStretch? stretch)
    {
        ref readonly ComputedValues v = ref b.Values;
        Fragment frag = _out.AddBox(parent, b, default);
        MathContent content = MathLayout(b, element, tag, frag, stretch);
        double pl = v.BorderLeftWidth + v.PaddingLeft.Resolve(0), pr = v.BorderRightWidth + v.PaddingRight.Resolve(0);
        double pt = v.BorderTopWidth + v.PaddingTop.Resolve(0), pb = v.BorderBottomWidth + v.PaddingBottom.Resolve(0);
        bool borderBox = v.BoxSizing == BoxSizingKind.BorderBox;
        double width = MathSize(v.Width, borderBox ? pl + pr : 0, content.W);
        double height = MathSize(v.Height, borderBox ? pt + pb : 0, content.Asc + content.Desc);
        MathPlace(b, frag, content, pl, pt, width);
        var box = new MathBox
        {
            Frag = frag,
            W = width + pl + pr,
            Asc = pt + content.Asc,
            Desc = height - content.Asc + pb,
            InkAsc = pt > 0 ? pt + content.Asc : content.InkAsc,
            InkDesc = pb > 0 ? height - content.Asc + pb : content.InkDesc,
            Italic = content.Italic == 0 ? 0 : content.Italic + pr,
            Accent = content.Accent + pl,
        };
        _out.SetBorderBox(frag, new Rect(0, 0, box.W, box.Asc + box.Desc));
        _out.SetBaseline(frag, box.Asc);
        SetMathEdges(frag, in v);
        return box;
    }

    private void SetMathEdges(Fragment frag, in ComputedValues v) =>
        _out.SetEdges(frag, new Insets(v.BorderTopWidth, v.BorderRightWidth, v.BorderBottomWidth, v.BorderLeftWidth),
            new Insets(v.PaddingTop.Resolve(0), v.PaddingRight.Resolve(0), v.PaddingBottom.Resolve(0), v.PaddingLeft.Resolve(0)));

    // A length that gives a content box its size, less what box-sizing: border-box counts in it; otherwise the content's own.
    private static double MathSize(Length length, double inside, double own) =>
        length.Kind == LengthKind.Px ? Math.Max(0, length.Value - inside) : own;

    // A token element, a table or a box with another display: laid out by the block engine, then measured.
    private MathBox MathToken(Box b, Fragment parent)
    {
        ref readonly ComputedValues v = ref b.Values;
        Fragment r = MathIndependent(b, parent);
        if (r.IsNull)
        {
            return default;
        }

        double width = r.BorderBox.Width, height = r.BorderBox.Height;
        double baseline = double.IsNaN(r.Baseline) ? height : r.Baseline;
        var box = new MathBox { Frag = r, W = width, Asc = baseline, Desc = height - baseline, InkAsc = baseline, InkDesc = height - baseline, Accent = double.NaN };

        if (b.Context == FormattingContext.Table)
        {
            // MathML Core section 3.5.1: the table is centered on the math axis.
            double axis = MathAxis(in v);
            box.Asc = box.InkAsc = (height / 2) + axis;
            box.Desc = box.InkDesc = (height / 2) - axis;
            return box;
        }

        if (v.Display.IsMath && v.Height.IsAuto && b.ChildLayout == ChildLayout.Inline && TryInkBounds(r, out double top, out double bottom, out FontFace? face, out int glyph, out double size))
        {
            // The token's box is as tall as the ink of its text (section 3.2.1.1): its line moves so that the baseline stays.
            double pt = v.BorderTopWidth + v.PaddingTop.Resolve(0), pb = v.BorderBottomWidth + v.PaddingBottom.Resolve(0);
            double inkAsc = Math.Max(0, -top), inkDesc = bottom;
            // Measured from where the line is, not from the fragment: a layout copied from an earlier one has its line moved already.
            Fragment line = r.FirstChild;
            double dy = pt + inkAsc - (line.BorderBox.Y + line.Baseline);
            for (Fragment child = r.FirstChild; !child.IsNull; child = child.NextSibling)
            {
                _out.MoveInPlace(child.Index, 0, dy);
            }

            box.Asc = pt + inkAsc;
            box.Desc = inkDesc + pb;
            box.InkAsc = pt > 0 ? box.Asc : inkAsc;
            box.InkDesc = pb > 0 ? box.Desc : inkDesc;
            _out.SetBorderBox(r, new Rect(0, 0, width, box.Asc + box.Desc));
            _out.SetBaseline(r, box.Asc);
            if (face is not null)
            {
                MathFont math = MathFont.Of(face);
                double scale = size / face.UnitsPerEm;
                box.Italic = math.TryGetItalicsCorrection(glyph, out int italic) ? italic * scale : 0;
                box.Accent = math.TryGetTopAccent(glyph, out int accent) ? v.BorderLeftWidth + v.PaddingLeft.Resolve(0) + (accent * scale) : double.NaN;
            }
        }

        return box;
    }

    // Lays a box out on its own, as wide as its content, and gives its fragment.
    private Fragment MathIndependent(Box b, Fragment parent)
    {
        Fragment savedParent = _rootParent, savedLast = _lastFragment;
        Insets savedMargins = _lastMargins;
        double savedAbsW = _absW, savedAbsH = _absH, savedAbsMl = _absMl, savedAbsMr = _absMr;
        bool savedForce = _absForce;
        _absForce = false;
        _shrinkNext = true;
        Fragment r = RunIndependent(b, parent, MathTokenRoom, double.NaN, out _);
        _shrinkNext = false;
        (_rootParent, _lastFragment, _lastMargins) = (savedParent, savedLast, savedMargins);
        (_absW, _absH, _absMl, _absMr, _absForce) = (savedAbsW, savedAbsH, savedAbsMl, savedAbsMr, savedForce);
        return r;
    }

    // The ink of a token laid out on one line, from its baseline (y down), and its only glyph when it has just one.
    private bool TryInkBounds(Fragment token, out double top, out double bottom, out FontFace? face, out int glyph, out double size)
    {
        top = double.PositiveInfinity;
        bottom = double.NegativeInfinity;
        face = null;
        glyph = 0;
        size = 0;
        Fragment line = token.FirstChild;
        if (line.IsNull || line.Kind != FragmentKind.Line || !line.NextSibling.IsNull)
        {
            return false;
        }

        int glyphs = 0;
        var walk = new Stack<Fragment>();
        walk.Push(line);
        while (walk.Count > 0)
        {
            for (Fragment child = walk.Pop().FirstChild; !child.IsNull; child = child.NextSibling)
            {
                if (child.Kind == FragmentKind.Box)
                {
                    if (child.Box.Kind != BoxKind.Inline)
                    {
                        return false;
                    }

                    walk.Push(child);
                }
                else if (child.Kind == FragmentKind.Text && child.GlyphRun.IsValid)
                {
                    GlyphRun run = _out.GetGlyphRun(child.GlyphRun);
                    ReadOnlySpan<int> ids = _out.GlyphIds(in run);
                    ReadOnlySpan<double> ys = _out.GlyphY(in run);
                    double scale = run.FontSize / run.Face.UnitsPerEm;
                    for (int i = 0; i < ids.Length; i++)
                    {
                        GlyphBounds g = run.Face.GetGlyphBounds(ids[i]);
                        if (g.IsEmpty)
                        {
                            continue;
                        }

                        top = Math.Min(top, ys[i] - (g.MaxY * scale));
                        bottom = Math.Max(bottom, ys[i] - (g.MinY * scale));
                        glyphs++;
                        (face, glyph, size) = (run.Face, ids[i], run.FontSize);
                    }
                }
            }
        }

        if (glyphs != 1)
        {
            face = null;
        }

        return glyphs > 0;
    }

    // ------------------------------------------------------------------ fonts and constants

    private FontFace? MathPrimaryFace(in ComputedValues v) => _fonts.Resolve(in v).PrimaryFace?.At((float)v.FontSize).Face;

    // A constant of the first available font in px, or the fallback of MathML Core section 5.1.
    private double Constant(in ComputedValues v, MathConstant constant)
    {
        double size = v.FontSize;
        FontFace? face = MathPrimaryFace(in v);
        if (face is null)
        {
            return constant switch { MathConstant.AxisHeight => size / 4, MathConstant.FractionRuleThickness => size / 20, _ => 0 };
        }

        double scale = size / face.UnitsPerEm;
        if (MathFont.Of(face).TryGet(constant, out int value))
        {
            return constant == MathConstant.RadicalDegreeBottomRaisePercent ? value / 100.0 : value * scale;
        }

        double rule = face.Metrics.UnderlineThickness * scale, x = face.Metrics.XHeight * scale;
        return constant switch
        {
            MathConstant.AxisHeight => x / 2,
            MathConstant.AccentBaseHeight => x,
            MathConstant.SubscriptShiftDown => face.SubscriptYOffset * scale,
            MathConstant.SubscriptTopMax or MathConstant.SuperscriptBottomMaxWithSubscript => 0.8 * x,
            MathConstant.SuperscriptShiftUp => face.SuperscriptYOffset * scale,
            MathConstant.SuperscriptBottomMin => x / 4,
            MathConstant.SubSuperscriptGapMin => 4 * rule,
            MathConstant.SpaceAfterScript => size / 24,
            MathConstant.StackGapMin or MathConstant.FractionNumDisplayStyleGapMin or MathConstant.FractionDenomDisplayStyleGapMin
                or MathConstant.OverbarVerticalGap or MathConstant.UnderbarVerticalGap => 3 * rule,
            MathConstant.StackDisplayStyleGapMin => 7 * rule,
            MathConstant.FractionNumeratorGapMin or MathConstant.FractionRuleThickness or MathConstant.FractionDenominatorGapMin
                or MathConstant.OverbarExtraAscender or MathConstant.UnderbarExtraDescender or MathConstant.RadicalRuleThickness
                or MathConstant.RadicalExtraAscender => rule,
            MathConstant.RadicalVerticalGap => 1.25 * rule,
            MathConstant.RadicalDisplayStyleVerticalGap => rule + (x / 4),
            MathConstant.RadicalKernBeforeDegree => size * 5 / 18,
            MathConstant.RadicalKernAfterDegree => -size * 10 / 18,
            MathConstant.RadicalDegreeBottomRaisePercent => 0.6,
            _ => 0,
        };
    }

    private double MathAxis(in ComputedValues v) => Constant(in v, MathConstant.AxisHeight);

    // A <length-percentage> attribute in px; a percentage is of percentBasis and refused when that is NaN.
    private bool TryMathLength(Node element, string name, in ComputedValues v, double percentBasis, out double px)
    {
        px = 0;
        if (element.GetAttribute(name) is not { } text)
        {
            return false;
        }

        ReadOnlySpan<char> s = text.AsSpan().Trim(" \t\n\f\r");
        int n = 0;
        while (n < s.Length && (char.IsAsciiDigit(s[n]) || s[n] == '.' || (n == 0 && s[n] is '+' or '-')))
        {
            n++;
        }

        if (!double.TryParse(s[..n], NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double number))
        {
            return false;
        }

        double unit = s[n..].ToString().ToLowerInvariant() switch
        {
            "px" => 1,
            "" => number == 0 ? 0 : double.NaN,
            "em" => v.FontSize,
            "ex" => _fonts.GetMetrics(in v).XHeight,
            "ch" => _fonts.GetMetrics(in v).ZeroAdvance,
            "rem" => _boxes.Make(0).Values.FontSize,
            "cap" => _boxes.Styled.Styles.FontUnitsOf(in v).RootCapRatio * v.FontSize,
            "ic" => _boxes.Styled.Styles.FontUnitsOf(in v).RootIcRatio * v.FontSize,
            "lh" => MathLineHeight(in v),
            "rlh" => _boxes.Styled.Styles.RootEnvironment.RootLineHeight,
            "vw" => _boxes.Styled.Styles.ViewportWidth / 100,
            "vh" => _boxes.Styled.Styles.ViewportHeight / 100,
            "vmin" => Math.Min(_boxes.Styled.Styles.ViewportWidth, _boxes.Styled.Styles.ViewportHeight) / 100,
            "vmax" => Math.Max(_boxes.Styled.Styles.ViewportWidth, _boxes.Styled.Styles.ViewportHeight) / 100,
            "vi" => (v.Frame == FlowFrame.HorizontalTb ? _boxes.Styled.Styles.ViewportWidth : _boxes.Styled.Styles.ViewportHeight) / 100,
            "vb" => (v.Frame == FlowFrame.HorizontalTb ? _boxes.Styled.Styles.ViewportHeight : _boxes.Styled.Styles.ViewportWidth) / 100,
            "pt" => 96.0 / 72,
            "pc" => 16,
            "in" => 96,
            "cm" => 96 / 2.54,
            "mm" => 96 / 25.4,
            "q" => 96 / 101.6,
            "%" => percentBasis / 100,
            _ => double.NaN,
        };
        px = number * unit;
        return double.IsFinite(px) && Math.Abs(px) < 1e7;
    }

    private double MathLineHeight(in ComputedValues v)
    {
        if (v.LineHeight.Kind == LengthKind.Px)
        {
            return v.LineHeight.Value;
        }

        if (v.LineHeight.Kind == LengthKind.Number)
        {
            return v.LineHeight.Value * v.FontSize;
        }

        var metrics = _fonts.GetMetrics(in v);
        return metrics.Ascent + metrics.Descent + metrics.LineGap;
    }

    // ------------------------------------------------------------------ space

    private void MathSpace(Box c, Node element, MathContent content)
    {
        ref readonly ComputedValues v = ref c.Values;
        content.W = TryMathLength(element, "width", in v, double.NaN, out double w) ? Math.Max(0, w) : 0;
        double asc = TryMathLength(element, "height", in v, double.NaN, out double h) ? Math.Max(0, h) : 0;
        double desc = TryMathLength(element, "depth", in v, double.NaN, out double d) ? Math.Max(0, d) : 0;
        content.Asc = content.InkAsc = asc;
        content.Desc = content.InkDesc = desc;
    }

    // ------------------------------------------------------------------ drawing

    // Draws operator glyphs with their baseline at (x, baseline) in parent, as a line of one text run.
    private void MathText(Fragment parent, Box text, FontFace face, double size, in MathGlyphs glyphs, double x, double baseline, bool rtl)
    {
        var area = new Rect(x, baseline - glyphs.Asc, glyphs.W, glyphs.Asc + glyphs.Desc);
        Fragment line = _out.AddLine(parent, area, glyphs.Asc);
        int length = text.Text.Length;
        GlyphRunId run = _out.AddGlyphRun(face, size, 0, length, rtl, glyphs.Ids, glyphs.X, glyphs.Y, new int[glyphs.Ids.Length]);
        _out.AddText(line, text, 0, length, new Rect(0, 0, glyphs.W, area.Height), run);
    }
}

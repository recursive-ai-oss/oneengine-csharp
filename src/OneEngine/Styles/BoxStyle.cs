using System;
using System.Collections.Generic;
using OneRender.Animation;
using OneRender.Painting;
using OneRender.Style;
using RecursiveAI.OneHtml.Css;

namespace RecursiveAI.OneEngine;

public sealed partial record BoxStyle
{
    /// <summary><c>display</c>.</summary>
    public DisplayType Display { get; internal set; } = DisplayType.Inline;

    /// <summary><c>position</c>.</summary>
    public PositionKind Position { get; internal set; }

    /// <summary><c>float</c>.</summary>
    public FloatKind Floating { get; internal set; }

    /// <summary><c>clear</c>.</summary>
    public ClearKind Clear { get; internal set; }

    /// <summary><c>box-sizing</c>.</summary>
    public BoxSizingKind BoxSizing { get; internal set; }

    /// <summary><c>top</c>.</summary>
    public Length Top { get; internal set; } = Length.Auto;

    /// <summary><c>right</c>.</summary>
    public Length Right { get; internal set; } = Length.Auto;

    /// <summary><c>bottom</c>.</summary>
    public Length Bottom { get; internal set; } = Length.Auto;

    /// <summary><c>left</c>.</summary>
    public Length Left { get; internal set; } = Length.Auto;

    /// <summary><c>width</c>.</summary>
    public Length Width { get; internal set; } = Length.Auto;

    /// <summary><c>height</c>.</summary>
    public Length Height { get; internal set; } = Length.Auto;

    /// <summary><c>min-width</c> (<c>auto</c> initially; layout resolves it by the box's formatting context).</summary>
    public Length MinWidth { get; internal set; } = Length.Auto;

    /// <summary><c>min-height</c>.</summary>
    public Length MinHeight { get; internal set; } = Length.Auto;

    /// <summary><c>max-width</c> (<c>none</c> initially).</summary>
    public Length MaxWidth { get; internal set; } = Length.None;

    /// <summary><c>max-height</c>.</summary>
    public Length MaxHeight { get; internal set; } = Length.None;

    /// <summary>True when <c>aspect-ratio</c> contains the keyword <c>auto</c>.</summary>
    public bool AspectRatioAuto { get; internal set; }

    /// <summary>The first number of the <c>aspect-ratio</c> ratio; 0 when the property is <c>auto</c> alone.</summary>
    public double AspectRatioWidth { get; internal set; }

    /// <summary>The second number of the <c>aspect-ratio</c> ratio (1 when only one number was written); 0 when the property is <c>auto</c> alone.</summary>
    public double AspectRatioHeight { get; internal set; }

    /// <summary><c>margin-top</c>.</summary>
    public Length MarginTop { get; internal set; } = Length.Zero;

    /// <summary><c>margin-right</c>.</summary>
    public Length MarginRight { get; internal set; } = Length.Zero;

    /// <summary><c>margin-bottom</c>.</summary>
    public Length MarginBottom { get; internal set; } = Length.Zero;

    /// <summary><c>margin-left</c>.</summary>
    public Length MarginLeft { get; internal set; } = Length.Zero;

    /// <summary><c>padding-top</c>.</summary>
    public Length PaddingTop { get; internal set; } = Length.Zero;

    /// <summary><c>padding-right</c>.</summary>
    public Length PaddingRight { get; internal set; } = Length.Zero;

    /// <summary><c>padding-bottom</c>.</summary>
    public Length PaddingBottom { get; internal set; } = Length.Zero;

    /// <summary><c>padding-left</c>.</summary>
    public Length PaddingLeft { get; internal set; } = Length.Zero;

    /// <summary><c>border-top-width</c> in px; 0 when the style is <c>none</c> or <c>hidden</c> (CSS Backgrounds 3 §4.1).</summary>
    public double BorderTopWidth { get; internal set; }

    /// <summary><c>border-right-width</c> in px.</summary>
    public double BorderRightWidth { get; internal set; }

    /// <summary>
    /// The four border widths as specified (top, right, bottom, left), whatever the border styles: the used widths above are 0 for a none or
    /// hidden style. Transitions of <c>border-width</c> run between these, so a width changes smoothly when the style changes with it
    /// (CSS Backgrounds and Borders 4 §4: the style does not change the computed width, only the used one).
    /// </summary>
    internal double SpecifiedBorderTopWidth { get; set; }

    /// <summary>
    /// The four border widths as specified (top, right, bottom, left), whatever the border styles: the used widths above are 0 for a none or
    /// hidden style. Transitions of <c>border-width</c> run between these, so a width changes smoothly when the style changes with it
    /// (CSS Backgrounds and Borders 4 §4: the style does not change the computed width, only the used one).
    /// </summary>
    internal double SpecifiedBorderRightWidth { get; set; }

    /// <summary>
    /// The four border widths as specified (top, right, bottom, left), whatever the border styles: the used widths above are 0 for a none or
    /// hidden style. Transitions of <c>border-width</c> run between these, so a width changes smoothly when the style changes with it
    /// (CSS Backgrounds and Borders 4 §4: the style does not change the computed width, only the used one).
    /// </summary>
    internal double SpecifiedBorderBottomWidth { get; set; }

    /// <summary>
    /// The four border widths as specified (top, right, bottom, left), whatever the border styles: the used widths above are 0 for a none or
    /// hidden style. Transitions of <c>border-width</c> run between these, so a width changes smoothly when the style changes with it
    /// (CSS Backgrounds and Borders 4 §4: the style does not change the computed width, only the used one).
    /// </summary>
    internal double SpecifiedBorderLeftWidth { get; set; }

    /// <summary><c>border-bottom-width</c> in px.</summary>
    public double BorderBottomWidth { get; internal set; }

    /// <summary><c>border-left-width</c> in px.</summary>
    public double BorderLeftWidth { get; internal set; }

    /// <summary><c>overflow-x</c>, after the visible/clip adjustment of CSS Overflow 3 §3.1.</summary>
    public OverflowKind OverflowX { get; internal set; }

    /// <summary><c>overflow-y</c>.</summary>
    public OverflowKind OverflowY { get; internal set; }

    /// <summary>The length of <c>overflow-clip-margin</c> in px (CSS Overflow 4 §3.2); 0 initially.</summary>
    public double OverflowClipMarginPx { get; internal set; }

    /// <summary>True when a style rule gave <c>overflow</c> the value <c>visible</c> on an axis explicitly. A replaced element then lets its content paint outside its box instead of clipping it.</summary>
    public bool OverflowVisibleDeclared { get; internal set; }

    /// <summary>The reference box of <c>overflow-clip-margin</c>; padding-box when the property omits it.</summary>
    public ClipMarginBoxKind OverflowClipMarginBox { get; internal set; }

    /// <summary>True when <c>z-index</c> is <c>auto</c>.</summary>
    public bool ZIndexAuto { get; internal set; } = true;

    /// <summary>The integer <c>z-index</c>; 0 when <see cref="ZIndexAuto"/>.</summary>
    public int ZIndex { get; internal set; }

    /// <summary>The keyword of <c>vertical-align</c>, or <see cref="VerticalAlignKind.Length"/>.</summary>
    public VerticalAlignKind VerticalAlign { get; internal set; }

    /// <summary>The length or percentage of <c>vertical-align</c> when it is not a keyword.</summary>
    public Length VerticalAlignOffset { get; internal set; } = Length.Zero;

    /// <summary><c>unicode-bidi</c>.</summary>
    public UnicodeBidiKind UnicodeBidi { get; internal set; }

    /// <summary><c>content-visibility</c> (CSS Containment 2); not inherited. <c>hidden</c> keeps the contents laid out but sizes the box as empty and never shows them.</summary>
    public ContentVisibilityKind ContentVisibility { get; internal set; } = ContentVisibilityKind.Visible;

    /// <summary>True for <c>align=middle</c> on an image (HTML §15.4.3): the element's vertical middle sits on the parent's baseline. Set by the HTML front end.</summary>
    internal bool VerticalAlignBaselineMiddle { get; set; }

    /// <summary>CSS Sizing 4 §6 <c>contain-intrinsic-width</c> in px: the width size containment gives the box, NaN for <c>none</c>. After <c>auto</c>, this is the length used while no last remembered size applies.</summary>
    public double ContainIntrinsicWidth { get; internal set; } = double.NaN;

    /// <summary>CSS Sizing 4 §6 <c>contain-intrinsic-height</c> in px, NaN for <c>none</c>.</summary>
    public double ContainIntrinsicHeight { get; internal set; } = double.NaN;

    /// <summary>Which of the two were written with <c>auto</c>: bit 1 the width, bit 2 the height.</summary>
    internal byte ContainIntrinsicAuto { get; set; }

    /// <summary>The computed <c>text-overflow</c> (CSS Overflow 3 §3). Not inherited. It changes only how overflowing inline content is drawn, never a size.</summary>
    public TextOverflowKind TextOverflow { get; internal set; }

    /// <summary>The string of <c>text-overflow</c> when <see cref="TextOverflow"/> is <see cref="TextOverflowKind.Custom"/>; otherwise null.</summary>
    public string? TextOverflowString { get; internal set; }

    /// <summary><c>grid-template-columns</c>.</summary>
    public GridTrackList GridTemplateColumns { get; internal set; } = GridTrackList.None;

    /// <summary><c>grid-template-rows</c>.</summary>
    public GridTrackList GridTemplateRows { get; internal set; } = GridTrackList.None;

    /// <summary><c>grid-template-areas</c>.</summary>
    public GridAreas GridTemplateAreas { get; internal set; } = GridAreas.None;

    /// <summary><c>grid-auto-columns</c>: the pattern of implicit column sizes; never empty.</summary>
    public GridTrackSize[] GridAutoColumns { get; internal set; } = [GridTrackSize.Auto];

    /// <summary><c>grid-auto-rows</c>: the pattern of implicit row sizes; never empty.</summary>
    public GridTrackSize[] GridAutoRows { get; internal set; } = [GridTrackSize.Auto];

    /// <summary><c>flow-tolerance</c> / <c>fit-tolerance</c>: <c>normal</c>, a length, or a percentage of the grid-axis content size.</summary>
    internal Length FlowTolerance { get; set; } = Length.Normal;

    /// <summary><c>flow-tolerance: infinite</c>.</summary>
    internal bool FlowToleranceInfinite { get; set; }

    /// <summary>The orientation of a grid lanes container (<c>grid-lanes-direction</c>).</summary>
    internal LanesAxis GridLanesAxis { get; set; }

    /// <summary><c>fill-reverse</c>: items stack from the end of the stacking axis.</summary>
    internal bool GridLanesFillReverse { get; set; }

    /// <summary><c>track-reverse</c>: tracks are visited from the end of the grid axis.</summary>
    internal bool GridLanesTrackReverse { get; set; }

    /// <summary><c>grid-lanes-pack: dense</c>.</summary>
    internal bool GridLanesDense { get; set; }

    /// <summary>The <c>row</c> or <c>column</c> part of <c>grid-auto-flow</c>.</summary>
    public GridAutoFlowKind GridAutoFlow { get; internal set; }

    /// <summary>True when <c>grid-auto-flow</c> has <c>dense</c>.</summary>
    public bool GridAutoFlowDense { get; internal set; }

    /// <summary><c>grid-row-start</c>.</summary>
    public GridLine GridRowStart { get; internal set; }

    /// <summary><c>grid-row-end</c>.</summary>
    public GridLine GridRowEnd { get; internal set; }

    /// <summary><c>grid-column-start</c>.</summary>
    public GridLine GridColumnStart { get; internal set; }

    /// <summary><c>grid-column-end</c>.</summary>
    public GridLine GridColumnEnd { get; internal set; }

    /// <summary><c>justify-items</c> (<c>legacy</c> computes to <c>normal</c>).</summary>
    public AlignKind JustifyItems { get; internal set; } = AlignKind.Normal;

    /// <summary>The <c>safe</c> or <c>unsafe</c> keyword of <c>justify-items</c>.</summary>
    public AlignOverflowKind JustifyItemsOverflow { get; internal set; }

    /// <summary><c>justify-self</c>.</summary>
    public AlignKind JustifySelf { get; internal set; } = AlignKind.Auto;

    /// <summary>The <c>safe</c> or <c>unsafe</c> keyword of <c>justify-self</c>.</summary>
    public AlignOverflowKind JustifySelfOverflow { get; internal set; }

    /// <summary><c>flex-direction</c>.</summary>
    public FlexDirectionKind FlexDirection { get; internal set; }

    /// <summary><c>flex-wrap</c>.</summary>
    public FlexWrapKind FlexWrap { get; internal set; }

    /// <summary><c>flex-grow</c>: a non-negative number, 0 initially.</summary>
    public double FlexGrow { get; internal set; }

    /// <summary><c>flex-shrink</c>: a non-negative number, 1 initially.</summary>
    public double FlexShrink { get; internal set; } = 1;

    /// <summary><c>flex-basis</c> when it is not <c>content</c>: <c>auto</c>, a length or percentage, or a sizing keyword.</summary>
    public Length FlexBasis { get; internal set; } = Length.Auto;

    /// <summary>True when <c>flex-basis</c> is <c>content</c> (CSS Flexible Box 1 §7.1.1).</summary>
    public bool FlexBasisContent { get; internal set; }

    /// <summary><c>order</c> (CSS Flexible Box 1 §5.4), 0 initially.</summary>
    public int Order { get; internal set; }

    /// <summary><c>justify-content</c>.</summary>
    public AlignKind JustifyContent { get; internal set; } = AlignKind.Normal;

    /// <summary>The <c>safe</c> or <c>unsafe</c> keyword of <c>justify-content</c>.</summary>
    public AlignOverflowKind JustifyContentOverflow { get; internal set; }

    /// <summary><c>align-content</c>.</summary>
    public AlignKind AlignContent { get; internal set; } = AlignKind.Normal;

    /// <summary>The <c>safe</c> or <c>unsafe</c> keyword of <c>align-content</c>.</summary>
    public AlignOverflowKind AlignContentOverflow { get; internal set; }

    /// <summary><c>align-items</c>.</summary>
    public AlignKind AlignItems { get; internal set; } = AlignKind.Normal;

    /// <summary>The <c>safe</c> or <c>unsafe</c> keyword of <c>align-items</c>.</summary>
    public AlignOverflowKind AlignItemsOverflow { get; internal set; }

    /// <summary><c>align-self</c>.</summary>
    public AlignKind AlignSelf { get; internal set; } = AlignKind.Auto;

    /// <summary>The <c>safe</c> or <c>unsafe</c> keyword of <c>align-self</c>.</summary>
    public AlignOverflowKind AlignSelfOverflow { get; internal set; }

    /// <summary><c>row-gap</c>: <c>normal</c> (0 in flex containers), a length or a percentage.</summary>
    public Length RowGap { get; internal set; } = Length.Normal;

    /// <summary><c>column-gap</c>.</summary>
    public Length ColumnGap { get; internal set; } = Length.Normal;

    /// <summary><c>contain</c> (not inherited, initially none).</summary>
    public ContainParts Contain { get; internal set; }

    /// <summary><c>column-count</c>: 0 stands for <c>auto</c>.</summary>
    public int ColumnCount { get; internal set; }

    /// <summary><c>column-width</c>: <c>auto</c> or a length in px.</summary>
    public Length ColumnWidth { get; internal set; } = Length.Auto;

    /// <summary><c>column-height</c> (Multicol 2 §4.2): <c>auto</c> or a length in px.</summary>
    public Length ColumnHeight { get; internal set; } = Length.Auto;

    /// <summary><c>column-wrap</c> (Multicol 2 §4.4).</summary>
    public ColumnWrapKind ColumnWrap { get; internal set; }

    /// <summary><c>column-fill</c>.</summary>
    public ColumnFillKind ColumnFill { get; internal set; }

    /// <summary><c>column-span</c>.</summary>
    public ColumnSpanKind ColumnSpan { get; internal set; }

    /// <summary><c>table-layout</c>.</summary>
    public TableLayoutKind TableLayout { get; internal set; }

    /// <summary><c>text-decoration-inset</c>, start side: a length, a percentage, or <see cref="Length.Auto"/>.</summary>
    internal Length InsetStart { get; set; } = Length.Zero;

    /// <summary><c>text-decoration-inset</c>, end side.</summary>
    internal Length InsetEnd { get; set; } = Length.Zero;

    /// <summary><c>container-type</c> (CSS Containment 3 section 3.1): 0 normal, 1 inline-size, 2 size.</summary>
    internal byte ContainerType { get; set; }

    /// <summary>Whether <c>-webkit-box-orient</c> is <c>vertical</c> or <c>block-axis</c>.</summary>
    internal bool BoxOrientVertical { get; set; }

    /// <summary><c>margin-trim</c> (CSS Box 4 §3.3): the trimmed sides as bits, 1 block-start, 2 block-end, 4 inline-start, 8 inline-end; 0 is <c>none</c>. Not inherited.</summary>
    internal byte MarginTrim { get; set; }

    /// <summary><c>-webkit-box-align</c> (Compatibility Standard section 3.4): 0 stretch (initial), 1 start, 2 center, 3 end, 4 baseline.</summary>
    internal byte BoxAlign { get; set; }

    /// <summary><c>container-type</c> names <c>scroll-state</c>.</summary>
    internal bool ScrollStateContainer { get; set; }
}

// The box model. calc-size() and the flow-relative float and clear keywords are not parsed yet.
public static partial class StyleProperties
{
    static partial void AddBox(List<StyleProperty> to)
    {
        GroupAccess<BoxStyle> g = Groups.Box;
        const Dirt Tree = Dirt.Boxes | Dirt.Layout;
        to.AddRange(
        [
            Size(g, "width", s => s.Width, (s, v) => s.Width = v, "auto", Length.Auto),
            Size(g, "height", s => s.Height, (s, v) => s.Height = v, "auto", Length.Auto),
            Size(g, "min-width", s => s.MinWidth, (s, v) => s.MinWidth = v, "auto", Length.Auto),
            Size(g, "min-height", s => s.MinHeight, (s, v) => s.MinHeight = v, "auto", Length.Auto),
            Size(g, "max-width", s => s.MaxWidth, (s, v) => s.MaxWidth = v, "none", Length.None),
            Size(g, "max-height", s => s.MaxHeight, (s, v) => s.MaxHeight = v, "none", Length.None),
            Edge(g, "margin-top", s => s.MarginTop, (s, v) => s.MarginTop = v, "auto", false),
            Edge(g, "margin-right", s => s.MarginRight, (s, v) => s.MarginRight = v, "auto", false),
            Edge(g, "margin-bottom", s => s.MarginBottom, (s, v) => s.MarginBottom = v, "auto", false),
            Edge(g, "margin-left", s => s.MarginLeft, (s, v) => s.MarginLeft = v, "auto", false),
            Edge(g, "padding-top", s => s.PaddingTop, (s, v) => s.PaddingTop = v, null, true),
            Edge(g, "padding-right", s => s.PaddingRight, (s, v) => s.PaddingRight = v, null, true),
            Edge(g, "padding-bottom", s => s.PaddingBottom, (s, v) => s.PaddingBottom = v, null, true),
            Edge(g, "padding-left", s => s.PaddingLeft, (s, v) => s.PaddingLeft = v, null, true),
            Edge(g, "top", s => s.Top, (s, v) => s.Top = v, "auto", false),
            Edge(g, "right", s => s.Right, (s, v) => s.Right = v, "auto", false),
            Edge(g, "bottom", s => s.Bottom, (s, v) => s.Bottom = v, "auto", false),
            Edge(g, "left", s => s.Left, (s, v) => s.Left = v, "auto", false),

            g.Keyword("box-sizing", Dirt.Layout, s => s.BoxSizing, (s, v) => s.BoxSizing = v, ["content-box", "border-box"]),
            g.Value("position", Tree, s => s.Position, (s, v) => s.Position = v, ParsePosition,
                v => v switch { PositionKind.Relative => "relative", PositionKind.Absolute => "absolute", PositionKind.Fixed => "fixed", PositionKind.Sticky => "sticky", _ => "static" }),
            g.Keyword("float", Tree, s => s.Floating, (s, v) => s.Floating = v, ["none", "left", "right"]),
            g.Keyword("clear", Dirt.Layout, s => s.Clear, (s, v) => s.Clear = v, ["none", "left", "right", "both"]),

            g.Define<int?[], (bool, int)>("z-index", Dirt.Paint, s => (s.ZIndexAuto, s.ZIndex), (s, v) => (s.ZIndexAuto, s.ZIndex) = v,
                ParseZIndex, (_, v) => v[0] is int i ? (false, i) : (true, 0), (v, _) => v.Item1 ? "auto" : StyleParsing.Invariant(v.Item2)),
            g.Value("aspect-ratio", Dirt.Layout, s => (s.AspectRatioAuto, s.AspectRatioWidth, s.AspectRatioHeight),
                (s, v) => (s.AspectRatioAuto, s.AspectRatioWidth, s.AspectRatioHeight) = v, ParseAspectRatio, AspectRatioText),
        ]);
    }

    // auto or none, an intrinsic keyword, fit-content() or a non-negative length-percentage.
    private static StyleProperty Size(GroupAccess<BoxStyle> g, string name, Func<BoxStyle, Length> get, Action<BoxStyle, Length> set, string initial, Length keyword) =>
        g.Define<SpecifiedSize, Length>(name, Dirt.Layout, get, set,
            (ComponentValueList v, out SpecifiedSize s) => ParseSize(v, initial, keyword, out s),
            (b, s) =>
            {
                if (s.Keyword is { } k)
                {
                    return k;
                }

                LengthContext context = b.Lengths;
                Length length = StyleParsing.ToLength(s.Quantity, in context, true);
                return s.FitContent ? new Length(length.Kind == LengthKind.Percent ? LengthKind.FitContentPercent : LengthKind.FitContentPx, length.Value) : length;
            },
            (v, _) => v.ToCss());

    private static bool ParseSize(ComponentValueList v, string initial, Length keyword, out SpecifiedSize size)
    {
        size = default;
        if (!StyleParsing.Single(v, out ComponentValue part))
        {
            return false;
        }

        const QuantityKinds Kinds = QuantityKinds.Length | QuantityKinds.UnitlessZeroLength | QuantityKinds.Percentage | QuantityKinds.NonNegative;
        if (StyleParsing.IsIdent(part))
        {
            Length? k = StyleParsing.IsWord(v, initial) ? keyword
                : StyleParsing.Word(part, ["min-content", "-webkit-min-content"]) >= 0 ? new Length(LengthKind.MinContent, 0)
                : StyleParsing.Word(part, ["max-content", "-webkit-max-content"]) >= 0 ? new Length(LengthKind.MaxContent, 0)
                : StyleParsing.Word(part, ["fit-content", "-webkit-fit-content"]) >= 0 ? new Length(LengthKind.FitContent, 0)
                : StyleParsing.Word(part, ["stretch", "-webkit-fill-available"]) >= 0 ? new Length(LengthKind.Stretch, 0)
                : null;
            size = new SpecifiedSize(k, default, false);
            return k is not null;
        }

        if (part.IsFunctionNamed("fit-content"))
        {
            // A calculation that holds a percentage is not allowed inside.
            bool ok = CssQuantity.TryParse(part.Children, Kinds, out CssQuantity inner) && (inner.Calc is null || !inner.IsPercentage);
            size = new SpecifiedSize(null, inner, true);
            return ok;
        }

        bool parsed = StyleParsing.Quantity(v, Kinds, out CssQuantity q);
        size = new SpecifiedSize(null, q, false);
        return parsed;
    }

    private static StyleProperty Edge(GroupAccess<BoxStyle> g, string name, Func<BoxStyle, Length> get, Action<BoxStyle, Length> set, string? keyword, bool nonNegative) =>
        g.Define<LengthSpec, Length>(name, Dirt.Layout, get, set,
            (ComponentValueList v, out LengthSpec s) => LengthSpec.Parse(v, keyword,
                QuantityKinds.Length | QuantityKinds.UnitlessZeroLength | QuantityKinds.Percentage | (nonNegative ? QuantityKinds.NonNegative : 0), out s),
            (b, s) => s.Compute(b, nonNegative, Length.Auto),
            (v, _) => v.ToCss());

    private static bool ParsePosition(ComponentValueList v, out PositionKind position)
    {
        int i = StyleParsing.Word(v, ["static", "relative", "absolute", "fixed", "sticky", "-webkit-sticky"]);
        position = i switch { 1 => PositionKind.Relative, 2 => PositionKind.Absolute, 3 => PositionKind.Fixed, 4 or 5 => PositionKind.Sticky, _ => PositionKind.Static };
        return i >= 0;
    }

    // A one-element array, so that auto (null) is a value too.
    private static bool ParseZIndex(ComponentValueList v, out int?[] index)
    {
        index = [null];
        if (StyleParsing.IsWord(v, "auto"))
        {
            return true;
        }

        if (!StyleParsing.Quantity(v, QuantityKinds.Number | QuantityKinds.IntegerOnly, out CssQuantity q))
        {
            return false;
        }

        double n = q.Calc is not null ? q.Calc.Resolve(LengthContext.Default, 0) : q.Value;
        index[0] = double.IsNaN(n) ? 0 : (int)Math.Clamp(Math.Floor(n + 0.5), int.MinValue, int.MaxValue);
        return true;
    }

    // auto || <number> [ / <number> ]?
    private static bool ParseAspectRatio(ComponentValueList v, out (bool, double, double) ratio)
    {
        ratio = default;
        List<ComponentValue> parts = StyleParsing.Parts(v);
        bool auto = false, have = false;
        double width = 0, height = 0;
        for (int i = 0; i < parts.Count; i++)
        {
            if (StyleParsing.IsIdent(parts[i]))
            {
                if (auto || StyleParsing.Word(parts[i], ["auto"]) < 0)
                {
                    return false;
                }

                auto = true;
                continue;
            }

            if (have || !Term(parts[i], out width))
            {
                return false;
            }

            height = 1;
            have = true;
            if (i + 1 < parts.Count && parts[i + 1].Raw is "/")
            {
                if (i + 2 >= parts.Count || !Term(parts[i + 2], out height))
                {
                    return false;
                }

                i += 2;
            }
        }

        ratio = (auto, width, height);
        return auto || have;

        static bool Term(ComponentValue part, out double value) =>
            StyleParsing.Number(StyleParsing.ListOf(part), out value) && value >= 0 && !double.IsInfinity(value);
    }

    private static string AspectRatioText((bool Auto, double Width, double Height) v)
    {
        if (v is { Width: 0, Height: 0 })
        {
            return "auto";
        }

        string ratio = StyleParsing.Number(v.Width) + " / " + StyleParsing.Number(v.Height);
        return v.Auto ? "auto " + ratio : ratio;
    }

    private readonly record struct SpecifiedSize(Length? Keyword, CssQuantity Quantity, bool FitContent);
}

using System;
using System.Collections.Generic;
using OneRender.Animation;
using OneRender.Painting;
using OneRender.Style;
using RecursiveAI.OneHtml.Css;
using DisplayKind = RecursiveAI.OneHtml.Css.DisplayKind;

namespace RecursiveAI.OneEngine;

public sealed partial record BoxStyle
{
    /// <summary><c>display</c>.</summary>
    public DisplayType Display { get; internal set; } = DisplayType.Inline;

    /// <summary><c>position</c>.</summary>
    public PositionKind Position { get; internal set; }

    /// <summary><c>float</c>.</summary>
    public FloatKind Floating { get; internal set; }

    // A flow-relative float or clear until the direction is known: 1 inline-start, 2 inline-end.
    internal byte FloatLogical { get; set; }

    internal byte ClearLogical { get; set; }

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
    internal double SpecifiedBorderTopWidth { get; set; } = 3;

    /// <summary>
    /// The four border widths as specified (top, right, bottom, left), whatever the border styles: the used widths above are 0 for a none or
    /// hidden style. Transitions of <c>border-width</c> run between these, so a width changes smoothly when the style changes with it
    /// (CSS Backgrounds and Borders 4 §4: the style does not change the computed width, only the used one).
    /// </summary>
    internal double SpecifiedBorderRightWidth { get; set; } = 3;

    /// <summary>
    /// The four border widths as specified (top, right, bottom, left), whatever the border styles: the used widths above are 0 for a none or
    /// hidden style. Transitions of <c>border-width</c> run between these, so a width changes smoothly when the style changes with it
    /// (CSS Backgrounds and Borders 4 §4: the style does not change the computed width, only the used one).
    /// </summary>
    internal double SpecifiedBorderBottomWidth { get; set; } = 3;

    /// <summary>
    /// The four border widths as specified (top, right, bottom, left), whatever the border styles: the used widths above are 0 for a none or
    /// hidden style. Transitions of <c>border-width</c> run between these, so a width changes smoothly when the style changes with it
    /// (CSS Backgrounds and Borders 4 §4: the style does not change the computed width, only the used one).
    /// </summary>
    internal double SpecifiedBorderLeftWidth { get; set; } = 3;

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

// The box model. calc-size() and -webkit-box are not parsed yet.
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
            g.Value("float", Tree, s => (s.Floating, s.FloatLogical), (s, v) => (s.Floating, s.FloatLogical) = v, ParseFloat,
                v => v.Item1 switch { FloatKind.Left => "left", FloatKind.Right => "right", _ => "none" }),
            g.Value("clear", Dirt.Layout, s => (s.Clear, s.ClearLogical), (s, v) => (s.Clear, s.ClearLogical) = v, ParseClear,
                v => v.Item1 switch { ClearKind.Left => "left", ClearKind.Right => "right", ClearKind.Both => "both", _ => "none" }),
            g.Value("display", Tree, s => s.Display, (s, v) => s.Display = v, ParseDisplay, v => v.ToCss()),
            BorderWidth(g, "border-top-width", s => (s.SpecifiedBorderTopWidth, s.BorderTopWidth), (s, v) => (s.SpecifiedBorderTopWidth, s.BorderTopWidth) = v),
            BorderWidth(g, "border-right-width", s => (s.SpecifiedBorderRightWidth, s.BorderRightWidth), (s, v) => (s.SpecifiedBorderRightWidth, s.BorderRightWidth) = v),
            BorderWidth(g, "border-bottom-width", s => (s.SpecifiedBorderBottomWidth, s.BorderBottomWidth), (s, v) => (s.SpecifiedBorderBottomWidth, s.BorderBottomWidth) = v),
            BorderWidth(g, "border-left-width", s => (s.SpecifiedBorderLeftWidth, s.BorderLeftWidth), (s, v) => (s.SpecifiedBorderLeftWidth, s.BorderLeftWidth) = v),
            g.Value("overflow-x", Tree, s => (s.OverflowX, s.OverflowVisibleDeclared), (s, v) => (s.OverflowX, s.OverflowVisibleDeclared) = (v.OverflowX, s.OverflowVisibleDeclared | v.OverflowVisibleDeclared),
                ParseOverflow, v => OverflowText(v.Item1)),
            g.Value("overflow-y", Tree, s => (s.OverflowY, s.OverflowVisibleDeclared), (s, v) => (s.OverflowY, s.OverflowVisibleDeclared) = (v.OverflowY, s.OverflowVisibleDeclared | v.OverflowVisibleDeclared),
                ParseOverflow, v => OverflowText(v.Item1)),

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

    // <line-width>: a length or thin, medium, thick; snapped to whole device pixels, at least one (CSS Backgrounds 4 section 4.2).
    private static StyleProperty BorderWidth(GroupAccess<BoxStyle> g, string name, Func<BoxStyle, (double, double)> get, Action<BoxStyle, (double, double)> set) =>
        g.Define<LengthSpec, (double, double)>(name, Dirt.Layout | Dirt.Paint, get, set, ParseBorderWidth,
            static (b, s) =>
            {
                double px = s.Compute(b, true, new Length(LengthKind.Px, 3)).Value;
                double dpr = b.Environment.DevicePixelRatio;
                if (px > 0 && dpr > 0)
                {
                    px = Math.Max(1.0, Math.Floor((px * dpr) + 1e-6)) / dpr;
                }

                return (px, px);
            },
            static (v, _) => StyleParsing.Px(v.Item2));

    private static bool ParseBorderWidth(ComponentValueList v, out LengthSpec spec)
    {
        int word = StyleParsing.Word(v, ["thin", "medium", "thick"]);
        if (word >= 0)
        {
            return LengthSpec.Parse(CssTree.ParseComponentValueList(word == 0 ? "1px" : word == 1 ? "3px" : "5px").Values, null, QuantityKinds.Length, out spec);
        }

        return LengthSpec.Parse(v, null, QuantityKinds.Length | QuantityKinds.UnitlessZeroLength | QuantityKinds.NonNegative, out spec);
    }

    private static bool ParseOverflow(ComponentValueList v, out (OverflowKind OverflowX, bool OverflowVisibleDeclared) overflow) =>
        Overflow(v, out overflow.OverflowX, out overflow.OverflowVisibleDeclared);

    private static bool Overflow(ComponentValueList v, out OverflowKind kind, out bool visible)
    {
        // overlay is a legacy alias of auto.
        int i = StyleParsing.Word(v, ["visible", "hidden", "clip", "scroll", "auto", "overlay"]);
        kind = i < 0 ? OverflowKind.Visible : (OverflowKind)(i == 5 ? (int)OverflowKind.Auto : i);
        visible = i == 0;
        return i >= 0;
    }

    private static string OverflowText(OverflowKind k) => k switch
    {
        OverflowKind.Hidden => "hidden",
        OverflowKind.Clip => "clip",
        OverflowKind.Scroll => "scroll",
        OverflowKind.Auto => "auto",
        _ => "visible",
    };

    private static bool ParseFloat(ComponentValueList v, out (FloatKind, byte) value)
    {
        int i = StyleParsing.Word(v, ["none", "left", "right", "inline-start", "inline-end"]);
        value = i is >= 0 and <= 2 ? ((FloatKind)i, (byte)0) : (FloatKind.None, (byte)Math.Max(0, i - 2));
        return i >= 0;
    }

    private static bool ParseClear(ComponentValueList v, out (ClearKind, byte) value)
    {
        int i = StyleParsing.Word(v, ["none", "left", "right", "both", "inline-start", "inline-end"]);
        value = i is >= 0 and <= 3 ? ((ClearKind)i, (byte)0) : (ClearKind.None, (byte)Math.Max(0, i - 3));
        return i >= 0;
    }

    // -webkit-box is not parsed yet: it goes with line clamping.
    private static bool ParseDisplay(ComponentValueList v, out DisplayType display)
    {
        display = DisplayType.None;
        List<ComponentValue> words = StyleParsing.Parts(v);
        if (words.Count is 1 or 2 && StyleParsing.Word(words[^1], ["grid-lanes", "inline-grid-lanes"]) is int lanes and >= 0)
        {
            int first = words.Count == 2 ? StyleParsing.Word(words[0], ["block", "inline"]) : lanes;
            display = new DisplayType(first == 1 ? OuterDisplay.Inline : OuterDisplay.Block, InnerDisplay.GridLanes);
            return first >= 0 && (words.Count == 1 || lanes == 0);
        }

        if (!DisplayValue.TryParse(v, out DisplayValue d))
        {
            return false;
        }

        switch (d.Kind)
        {
            case DisplayKind.None:
                return true;
            case DisplayKind.Contents:
                display = new DisplayType(OuterDisplay.Contents, InnerDisplay.Flow);
                return true;
            case DisplayKind.Internal:
                InnerDisplay part = d.InternalName switch
                {
                    "table-row-group" => InnerDisplay.TableRowGroup,
                    "table-header-group" => InnerDisplay.TableHeaderGroup,
                    "table-footer-group" => InnerDisplay.TableFooterGroup,
                    "table-row" => InnerDisplay.TableRow,
                    "table-cell" => InnerDisplay.TableCell,
                    "table-column-group" => InnerDisplay.TableColumnGroup,
                    "table-column" => InnerDisplay.TableColumn,
                    "table-caption" => InnerDisplay.TableCaption,
                    "ruby-base" => InnerDisplay.RubyBase,
                    "ruby-text" => InnerDisplay.RubyText,
                    "ruby-base-container" => InnerDisplay.RubyBaseContainer,
                    "ruby-text-container" => InnerDisplay.RubyTextContainer,
                    _ => InnerDisplay.Ruby,
                };
                display = new DisplayType(part is >= InnerDisplay.TableRowGroup and <= InnerDisplay.TableCaption && d.InternalName![0] == 't' ? OuterDisplay.TableInternal : OuterDisplay.Inline, part);
                return true;
        }

        if (d.Inside == DisplayInside.WebkitBox)
        {
            return false;
        }

        if (d.Outside == DisplayOutside.RunIn)
        {
            display = new DisplayType(OuterDisplay.Inline, InnerDisplay.Flow, false, true);
            return d.Inside == DisplayInside.Flow;
        }

        // A lone math is inline math.
        OuterDisplay outer = d.Outside == DisplayOutside.Block && !(d.Inside == DisplayInside.Math && words.Count == 1) ? OuterDisplay.Block : OuterDisplay.Inline;
        InnerDisplay inner = d.Inside switch
        {
            DisplayInside.FlowRoot => InnerDisplay.FlowRoot,
            DisplayInside.Table => InnerDisplay.Table,
            DisplayInside.Flex => InnerDisplay.Flex,
            DisplayInside.Grid => InnerDisplay.Grid,
            DisplayInside.Ruby => InnerDisplay.Ruby,
            _ => InnerDisplay.Flow,
        };
        display = new DisplayType(outer, inner, d.IsListItem && inner is InnerDisplay.Flow or InnerDisplay.FlowRoot);
        return true;
    }

    private readonly record struct SpecifiedSize(Length? Keyword, CssQuantity Quantity, bool FitContent);
}

public sealed partial class StyleBuilder
{
    // What one property's computed value takes from another's (CSS 2 section 9.7, CSS Display 3 section 2.7, CSS Overflow 3).
    private static void AdjustBox(StyleBuilder b)
    {
        BoxStyle box = b.Box;
        bool rtl = b.Inherited.Direction == DirectionKind.Rtl;
        FloatKind floating = box.FloatLogical == 0 ? box.Floating : (box.FloatLogical == 1) == rtl ? FloatKind.Right : FloatKind.Left;
        ClearKind clear = box.ClearLogical == 0 ? box.Clear : (box.ClearLogical == 1) == rtl ? ClearKind.Right : ClearKind.Left;
        bool positioned = box.Position is PositionKind.Absolute or PositionKind.Fixed;
        if (positioned)
        {
            floating = FloatKind.None;
        }

        DisplayType display = box.Display;
        if ((floating != FloatKind.None || positioned || b.IsRoot) && !display.IsNone && !display.IsContents)
        {
            display = display.Blockified();
        }

        OverflowKind x = box.OverflowX, y = box.OverflowY;
        if (display.Outside == OuterDisplay.TableInternal && display.Inside is InnerDisplay.TableRow or InnerDisplay.TableRowGroup
            or InnerDisplay.TableHeaderGroup or InnerDisplay.TableFooterGroup or InnerDisplay.TableColumn or InnerDisplay.TableColumnGroup)
        {
            x = y = OverflowKind.Visible;
        }

        bool xScrolls = x is not (OverflowKind.Visible or OverflowKind.Clip);
        bool yScrolls = y is not (OverflowKind.Visible or OverflowKind.Clip);
        x = !xScrolls && yScrolls && x == OverflowKind.Visible ? OverflowKind.Auto : x;
        y = xScrolls && !yScrolls && y == OverflowKind.Visible ? OverflowKind.Auto : y;

        PaintStyle paint = b.Paint;
        double top = Visible(paint.BorderTopStyle) ? box.SpecifiedBorderTopWidth : 0;
        double right = Visible(paint.BorderRightStyle) ? box.SpecifiedBorderRightWidth : 0;
        double bottom = Visible(paint.BorderBottomStyle) ? box.SpecifiedBorderBottomWidth : 0;
        double left = Visible(paint.BorderLeftStyle) ? box.SpecifiedBorderLeftWidth : 0;
        if (floating != box.Floating || clear != box.Clear || box.FloatLogical != 0 || box.ClearLogical != 0 || display != box.Display
            || x != box.OverflowX || y != box.OverflowY || top != box.BorderTopWidth || right != box.BorderRightWidth
            || bottom != box.BorderBottomWidth || left != box.BorderLeftWidth)
        {
            BoxStyle w = b.WriteBox();
            (w.Floating, w.Clear, w.FloatLogical, w.ClearLogical, w.Display, w.OverflowX, w.OverflowY) = (floating, clear, 0, 0, display, x, y);
            (w.BorderTopWidth, w.BorderRightWidth, w.BorderBottomWidth, w.BorderLeftWidth) = (top, right, bottom, left);
        }

        static bool Visible(BorderStyleKind s) => s is not (BorderStyleKind.None or BorderStyleKind.Hidden);
    }
}

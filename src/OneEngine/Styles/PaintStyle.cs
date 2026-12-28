using System;
using System.Collections.Generic;
using OneRender.Animation;
using OneRender.Painting;
using OneRender.Style;

namespace RecursiveAI.OneEngine;

public sealed partial record PaintStyle
{
    /// <summary><c>border-top-style</c>.</summary>
    public BorderStyleKind BorderTopStyle { get; internal set; }

    /// <summary><c>border-right-style</c>.</summary>
    public BorderStyleKind BorderRightStyle { get; internal set; }

    /// <summary><c>border-bottom-style</c>.</summary>
    public BorderStyleKind BorderBottomStyle { get; internal set; }

    /// <summary><c>border-left-style</c>.</summary>
    public BorderStyleKind BorderLeftStyle { get; internal set; }

    /// <summary><c>border-top-color</c> (initially <c>currentcolor</c>).</summary>
    public ColorValue BorderTopColor { get; internal set; } = ColorValue.CurrentColor;

    /// <summary><c>border-right-color</c>.</summary>
    public ColorValue BorderRightColor { get; internal set; } = ColorValue.CurrentColor;

    /// <summary><c>border-bottom-color</c>.</summary>
    public ColorValue BorderBottomColor { get; internal set; } = ColorValue.CurrentColor;

    /// <summary><c>border-left-color</c>.</summary>
    public ColorValue BorderLeftColor { get; internal set; } = ColorValue.CurrentColor;

    /// <summary><c>border-top-left-radius</c>.</summary>
    public CornerRadius BorderTopLeftRadius { get; internal set; } = new(Length.Zero, Length.Zero);

    /// <summary><c>border-top-right-radius</c>.</summary>
    public CornerRadius BorderTopRightRadius { get; internal set; } = new(Length.Zero, Length.Zero);

    /// <summary><c>border-bottom-right-radius</c>.</summary>
    public CornerRadius BorderBottomRightRadius { get; internal set; } = new(Length.Zero, Length.Zero);

    /// <summary><c>border-bottom-left-radius</c>.</summary>
    public CornerRadius BorderBottomLeftRadius { get; internal set; } = new(Length.Zero, Length.Zero);

    /// <summary>CSS Images 4 <c>object-view-box</c>: the part of replaced content that stands for the whole of it.</summary>
    internal ViewBoxSpec ObjectViewBox { get; set; }

    /// <summary><c>opacity</c>, clamped to 0 to 1.</summary>
    public double Opacity { get; internal set; } = 1;

    /// <summary><c>background-color</c>.</summary>
    public ColorValue BackgroundColor { get; internal set; } = ColorValue.Transparent;

    /// <summary>The layered <c>background-*</c> longhands other than the color.</summary>
    public BackgroundSpec Background { get; internal set; } = BackgroundSpec.Default;

    /// <summary>The <c>border-image-*</c> longhands.</summary>
    public BorderImageSpec BorderImage { get; internal set; } = BorderImageSpec.Default;

    /// <summary><c>box-shadow</c>.</summary>
    public ShadowList BoxShadow { get; internal set; } = ShadowList.None;

    /// <summary><c>outline-width</c> in px; 0 when the style is <c>none</c> (CSS UI 4 §4.1).</summary>
    public double OutlineWidth { get; internal set; } = 3;

    /// <summary><c>outline-style</c> other than <c>auto</c>; see <see cref="OutlineAuto"/>.</summary>
    public BorderStyleKind OutlineStyle { get; internal set; }

    /// <summary>True for <c>outline-style: auto</c> (a focus-ring look).</summary>
    public bool OutlineAuto { get; internal set; }

    /// <summary><c>outline-color</c>; <c>invert</c> computes to <c>currentcolor</c>.</summary>
    public ColorValue OutlineColor { get; internal set; } = ColorValue.CurrentColor;

    /// <summary><c>outline-offset</c> in px.</summary>
    public double OutlineOffset { get; internal set; }

    /// <summary><c>outline-offset: inset</c> (CSS UI 4 section 4.3): the outline sits inside the border edge, as far in as its own width (an <c>auto</c> outline lies wholly inside).</summary>
    public bool OutlineOffsetInset { get; internal set; }

    /// <summary><c>text-decoration-line</c>. Not inherited, but it decorates descendant text (Text Decoration 4 §2.1).</summary>
    public TextDecorationLines TextDecorationLine { get; internal set; }

    /// <summary><c>text-decoration-style</c>.</summary>
    public TextDecorationStyleKind TextDecorationStyle { get; internal set; }

    /// <summary><c>text-decoration-color</c>.</summary>
    public ColorValue TextDecorationColor { get; internal set; } = ColorValue.CurrentColor;

    /// <summary><c>text-decoration-thickness</c>: <see cref="Length.Auto"/>, <see cref="Length.Normal"/> for <c>from-font</c>, or a length or percentage of 1em.</summary>
    public Length TextDecorationThickness { get; internal set; } = Length.Auto;

    /// <summary><c>object-fit</c>.</summary>
    public ObjectFitKind ObjectFit { get; internal set; }

    /// <summary><c>object-position</c>.</summary>
    public PositionSpec ObjectPosition { get; internal set; } = PositionSpec.Center;

    /// <summary><c>transform</c>.</summary>
    internal TransformSpec Transform { get; set; } = TransformSpec.None;

    /// <summary>The individual <c>translate</c> property.</summary>
    internal TransformSpec Translate { get; set; } = TransformSpec.None;

    /// <summary>The individual <c>rotate</c> property.</summary>
    internal TransformSpec Rotate { get; set; } = TransformSpec.None;

    /// <summary>The individual <c>scale</c> property.</summary>
    internal TransformSpec Scale { get; set; } = TransformSpec.None;

    /// <summary><c>transform-origin</c> x and y; percentages are of the reference box.</summary>
    internal PositionSpec TransformOrigin { get; set; } = PositionSpec.Center;

    /// <summary>The z offset of <c>transform-origin</c> in px.</summary>
    internal double TransformOriginZ { get; set; }

    /// <summary><c>transform-box</c>.</summary>
    internal TransformBoxKind TransformBox { get; set; } = TransformBoxKind.ViewBox;

    /// <summary><c>offset-path</c> (CSS Motion Path 1 §2.1).</summary>
    internal OffsetPathSpec OffsetPath { get; set; } = OffsetPathSpec.None;

    /// <summary><c>offset-distance</c>: a length or a percentage of the path length (§2.2).</summary>
    internal Length OffsetDistance { get; set; } = Length.Zero;

    /// <summary><c>offset-rotate</c> (§2.5).</summary>
    internal OffsetRotateSpec OffsetRotate { get; set; } = OffsetRotateSpec.Initial;

    /// <summary><c>offset-position</c> (§2.3).</summary>
    internal OffsetPositionSpec OffsetPosition { get; set; } = OffsetPositionSpec.Normal;

    /// <summary><c>offset-anchor</c> (§2.4).</summary>
    internal OffsetAnchorSpec OffsetAnchor { get; set; } = OffsetAnchorSpec.Auto;

    /// <summary><c>perspective</c> in px; 0 for <c>none</c>.</summary>
    internal double Perspective { get; set; }

    /// <summary><c>perspective-origin</c>.</summary>
    internal PositionSpec PerspectiveOrigin { get; set; } = PositionSpec.Center;

    /// <summary><c>transform-style</c>.</summary>
    internal TransformStyleKind TransformStyle { get; set; }

    /// <summary>True for <c>backface-visibility: hidden</c>.</summary>
    internal bool BackfaceHidden { get; set; }

    /// <summary><c>filter</c>.</summary>
    internal FilterSpec Filter { get; set; } = FilterSpec.None;

    /// <summary><c>backdrop-filter</c>.</summary>
    internal FilterSpec BackdropFilter { get; set; } = FilterSpec.None;

    /// <summary><c>clip-path</c>.</summary>
    internal ClipPathSpec ClipPath { get; set; } = ClipPathSpec.None;

    /// <summary><c>clip</c>: null for <c>auto</c>.</summary>
    internal ClipRectSpec? ClipRect { get; set; }

    /// <summary>The <c>mask-*</c> layer longhands.</summary>
    internal MaskSpec Mask { get; set; } = MaskSpec.None;

    /// <summary><c>mix-blend-mode</c>.</summary>
    internal BlendMode MixBlendMode { get; set; }

    /// <summary>True for <c>isolation: isolate</c>.</summary>
    internal bool Isolate { get; set; }

    /// <summary>The computed <c>will-change</c> list as written (lower case), or null for <c>auto</c>.</summary>
    internal string? WillChange { get; set; }

    /// <summary>True when <c>will-change</c> names opacity, a filter, a mask, a clip path, blending or isolation: the element then paints as an isolated group and is a backdrop root (CSS Will Change 1 §3, Filter Effects 2 §2).</summary>
    internal bool WillChangeEffects { get; set; }

    /// <summary>True when <c>will-change</c> names a transform, perspective, filter or backdrop filter: a containing block for fixed and absolute descendants.</summary>
    internal bool WillChangeContainingBlock { get; set; }

    /// <summary>True when <c>will-change</c> names a filter, a backdrop filter or containment: the part of <see cref="WillChangeContainingBlock"/> that also holds for a non-atomic inline box, to which transforms do not apply (CSS Will Change 1 §3).</summary>
    internal bool WillChangeFilterContainingBlock { get; set; }

    /// <summary>True when <c>will-change</c> names a property whose value makes an isolated group (opacity, filters, masks, clip-path, blending); a name that only makes a stacking context (transforms) does not need one.</summary>
    internal bool WillChangeGroup { get; set; }

    /// <summary>True when <c>will-change</c> names <c>z-index</c>: a positioned box, flex item or grid item then makes a stacking context as if z-index were not auto (CSS Will Change 1 §3).</summary>
    internal bool WillChangeZIndex { get; set; }

    /// <summary>True when <c>will-change</c> names <c>position</c>: the element is then a containing block for absolutely positioned boxes (as <c>position: relative</c> would make it), and a stacking context (as fixed or sticky would).</summary>
    internal bool WillChangePosition { get; set; }

    /// <summary><c>background-blend-mode</c> list; layer <i>i</i> takes entry <c>i mod Length</c>.</summary>
    internal BlendMode[] BackgroundBlendModes { get; set; } = [BlendMode.Normal];

    /// <summary>
    /// <c>corner-top-left-shape</c>, <c>-top-right-</c>, <c>-bottom-right-</c> and <c>-bottom-left-</c> (CSS Borders 4 section 3.7), each stored as the
    /// superellipse parameter K minus one so that the zero default is <c>round</c> (K = 1). K may be infinite (<c>square</c>, <c>notch</c>).
    /// </summary>
    internal double CornerTopLeftK1 { get; set; }

    /// <summary>
    /// <c>corner-top-left-shape</c>, <c>-top-right-</c>, <c>-bottom-right-</c> and <c>-bottom-left-</c> (CSS Borders 4 section 3.7), each stored as the
    /// superellipse parameter K minus one so that the zero default is <c>round</c> (K = 1). K may be infinite (<c>square</c>, <c>notch</c>).
    /// </summary>
    internal double CornerTopRightK1 { get; set; }

    /// <summary>
    /// <c>corner-top-left-shape</c>, <c>-top-right-</c>, <c>-bottom-right-</c> and <c>-bottom-left-</c> (CSS Borders 4 section 3.7), each stored as the
    /// superellipse parameter K minus one so that the zero default is <c>round</c> (K = 1). K may be infinite (<c>square</c>, <c>notch</c>).
    /// </summary>
    internal double CornerBottomRightK1 { get; set; }

    /// <summary>
    /// <c>corner-top-left-shape</c>, <c>-top-right-</c>, <c>-bottom-right-</c> and <c>-bottom-left-</c> (CSS Borders 4 section 3.7), each stored as the
    /// superellipse parameter K minus one so that the zero default is <c>round</c> (K = 1). K may be infinite (<c>square</c>, <c>notch</c>).
    /// </summary>
    internal double CornerBottomLeftK1 { get; set; }

    /// <summary><c>border-shape</c> (CSS Borders 4 section 7): the first (outer, or only) shape with its reference box, or null for <c>none</c>.</summary>
    internal ClipPathSpec? BorderShapeOuter { get; set; }

    /// <summary>The second (inner) shape of <c>border-shape</c>, or null when the property names one shape or none.</summary>
    internal ClipPathSpec? BorderShapeInner { get; set; }

    /// <summary><c>view-transition-name</c> is not <c>none</c>.</summary>
    internal bool HasViewTransitionName { get; set; }
}

public static partial class StyleProperties
{
    static partial void AddPaint(List<StyleProperty> to)
    {
        GroupAccess<PaintStyle> g = Groups.Paint;
        const Dirt Both = Dirt.Layout | Dirt.Paint;
        string[] styles = ["none", "hidden", "dotted", "dashed", "solid", "double", "groove", "ridge", "inset", "outset"];
        to.AddRange(
        [
            g.Keyword("border-top-style", Both, s => s.BorderTopStyle, (s, v) => s.BorderTopStyle = v, styles),
            g.Keyword("border-right-style", Both, s => s.BorderRightStyle, (s, v) => s.BorderRightStyle = v, styles),
            g.Keyword("border-bottom-style", Both, s => s.BorderBottomStyle, (s, v) => s.BorderBottomStyle = v, styles),
            g.Keyword("border-left-style", Both, s => s.BorderLeftStyle, (s, v) => s.BorderLeftStyle = v, styles),
        ]);
    }
}

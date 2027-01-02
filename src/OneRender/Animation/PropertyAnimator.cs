using OneRender.Style;
using OneRender.Text;
using RecursiveAI.OneHtml.Css;

namespace OneRender.Animation;

/// <summary>What interpolation needs to know about the element besides the two values (CSS Values 4 §"Interpolation").</summary>
internal readonly struct InterpolationContext
{
    public InterpolationContext(double referenceWidth, double referenceHeight, ColorValue currentColor)
    {
        ReferenceWidth = referenceWidth;
        ReferenceHeight = referenceHeight;
        CurrentColor = currentColor;
    }

    /// <summary>The width percentages in a transform resolve against, when two transform lists have to be interpolated as matrices.</summary>
    public double ReferenceWidth { get; }

    /// <summary>The height percentages in a transform resolve against.</summary>
    public double ReferenceHeight { get; }

    /// <summary>The element's <c>color</c>, which <c>currentcolor</c> resolves to when it meets a real color.</summary>
    public ColorValue CurrentColor { get; }
}

/// <summary>
/// Working objects an animation reuses from tick to tick so interpolating transforms allocates nothing once the first frame has run.
/// </summary>
internal sealed class InterpolationScratch
{
    /// <summary>The interpolated <c>transform</c>, <c>translate</c>, <c>rotate</c> and <c>scale</c>, indexed 0 to 3.</summary>
    public TransformSpec?[] Working { get; } = new TransformSpec?[4];
}

/// <summary>
/// Per-property animation behavior: which properties animate, whether a pair of values can be interpolated, and the interpolation
/// itself, following each property's "Animation type" line (CSS Values 4 §"Combining values", Web Animations 1 §5.3) and the module that
/// defines it.
/// </summary>
internal static partial class PropertyAnimator
{
    private enum Kind : byte
    {
        None,
        Discrete,
        Number,
        Integer,
        Length,
        Px,
        Color,
        Radius,
        Position,
        Shadow,
        Filter,
        ClipPath,
        ShapeOutside,
        Transform,
        Visibility,
        LineHeight,
        ZIndex,
        VerticalAlign,
        Offset,
        AspectRatio,
        Grid,
        Layered,
        Inset,
        RuleWidths,
        RuleColors,
        RuleInset,
        Components,
        ColorPair,
        CornerShape,
        BorderShape,
        FontVariations,
        Palette,
    }

    private static readonly Kind[] Kinds = BuildKinds();

    private static Kind[] BuildKinds()
    {
        var k = new Kind[Properties.Count];
        for (int i = 0; i < k.Length; i++)
        {
            k[i] = Kind.Discrete;
        }

        // Not animatable at all (CSS Transitions 1 §2.1, CSS Animations 1 §3): the transition and animation longhands themselves, direction and
        // unicode-bidi (CSS Writing Modes 4 §2.1 and §2.2: "Animation type: not animatable").
        for (int i = (int)PropertyId.TransitionProperty; i <= (int)PropertyId.AnimationPlayState; i++)
        {
            k[i] = Kind.None;
        }

        k[(int)PropertyId.Direction] = Kind.None;
        k[(int)PropertyId.HostScope] = Kind.None;
        k[(int)PropertyId.UnicodeBidi] = Kind.None;
        k[(int)PropertyId.ReadingFlow] = Kind.None; // CSS Display 4 section 5: not animatable
        k[(int)PropertyId.FrameSizing] = Kind.None; // CSS Sizing 4 section 6: discrete, and only read by layout of a frame
        // CSS Rhythm 1 section 2: block-step-size animates by computed value in the spec; the engine treats all four as discrete.
        k[(int)PropertyId.BlockStepSize] = k[(int)PropertyId.BlockStepInsert] = k[(int)PropertyId.BlockStepAlign] = k[(int)PropertyId.BlockStepRound] = Kind.None;
        k[(int)PropertyId.MarginTrim] = Kind.None; // discrete in the spec
        k[(int)PropertyId.ContainerType] = Kind.None; // discrete in the spec; it only adds containment
        k[(int)PropertyId.InterpolateSize] = Kind.None; // discrete in the spec
        k[(int)PropertyId.ScrollMarkerGroup] = Kind.None; // discrete in the spec; it only decides whether a scroller is keyboard focusable here
        k[(int)PropertyId.ReadingOrder] = Kind.None; // animatable by computed value in the spec; it only orders focus navigation, so the engine does not interpolate it

        void Set(Kind kind, params PropertyId[] ids)
        {
            foreach (PropertyId id in ids)
            {
                k[(int)id] = kind;
            }
        }

        Set(Kind.Number, PropertyId.Opacity, PropertyId.FlexGrow, PropertyId.FlexShrink, PropertyId.FontWeight, PropertyId.FontStretch, PropertyId.FontSizeAdjust);
        Set(Kind.Integer, PropertyId.Order, PropertyId.ColumnCount, PropertyId.Orphans, PropertyId.Widows);
        Set(Kind.ZIndex, PropertyId.ZIndex);
        Set(Kind.Palette, PropertyId.FontPalette);
        Set(Kind.CornerShape, PropertyId.CornerTopLeftShape, PropertyId.CornerTopRightShape, PropertyId.CornerBottomRightShape, PropertyId.CornerBottomLeftShape);
        Set(Kind.Length, PropertyId.Top, PropertyId.Right, PropertyId.Bottom, PropertyId.Left, PropertyId.Width, PropertyId.Height,
            PropertyId.MinWidth, PropertyId.MinHeight, PropertyId.MaxWidth, PropertyId.MaxHeight,
            PropertyId.MarginTop, PropertyId.MarginRight, PropertyId.MarginBottom, PropertyId.MarginLeft,
            PropertyId.PaddingTop, PropertyId.PaddingRight, PropertyId.PaddingBottom, PropertyId.PaddingLeft,
            PropertyId.TextIndent, PropertyId.LetterSpacing, PropertyId.WordSpacing, PropertyId.FlexBasis, PropertyId.ColumnWidth, PropertyId.ColumnHeight,
            PropertyId.TextDecorationThickness, PropertyId.TextUnderlineOffset, PropertyId.OffsetDistance, PropertyId.TabSize);
        Set(Kind.Offset, PropertyId.OffsetPath, PropertyId.OffsetPosition, PropertyId.OffsetAnchor, PropertyId.OffsetRotate);
        Set(Kind.Px, PropertyId.FontSize, PropertyId.BorderTopWidth, PropertyId.BorderRightWidth, PropertyId.BorderBottomWidth, PropertyId.BorderLeftWidth,
            PropertyId.OutlineWidth, PropertyId.OutlineOffset, PropertyId.Perspective);
        Set(Kind.Color, PropertyId.Color, PropertyId.BackgroundColor, PropertyId.BorderTopColor, PropertyId.BorderRightColor, PropertyId.BorderBottomColor,
            PropertyId.BorderLeftColor, PropertyId.OutlineColor, PropertyId.TextDecorationColor, PropertyId.CaretColor, PropertyId.AccentColor,
            PropertyId.TextEmphasisColor, PropertyId.TextFillColor, PropertyId.TextStrokeColor);
        Set(Kind.RuleWidths, PropertyId.ColumnRuleWidth, PropertyId.RowRuleWidth);
        Set(Kind.RuleColors, PropertyId.ColumnRuleColor, PropertyId.RowRuleColor);
        Set(Kind.RuleInset, PropertyId.ColumnRuleInsetCapStart, PropertyId.ColumnRuleInsetCapEnd, PropertyId.ColumnRuleInsetJunctionStart,
            PropertyId.ColumnRuleInsetJunctionEnd, PropertyId.RowRuleInsetCapStart, PropertyId.RowRuleInsetCapEnd, PropertyId.RowRuleInsetJunctionStart,
            PropertyId.RowRuleInsetJunctionEnd);
        Set(Kind.Components, PropertyId.BorderSpacing, PropertyId.BorderImageSlice, PropertyId.BorderImageWidth, PropertyId.BorderImageOutset,
            PropertyId.ShapeMargin, PropertyId.ShapeImageThreshold, PropertyId.Clip, PropertyId.ContainIntrinsicWidth, PropertyId.ContainIntrinsicHeight,
            PropertyId.ObjectViewBox, PropertyId.FontStyle);
        Set(Kind.ColorPair, PropertyId.ScrollbarColor);
        Set(Kind.AspectRatio, PropertyId.AspectRatio);
        Set(Kind.Grid, PropertyId.GridTemplateColumns, PropertyId.GridTemplateRows);
        Set(Kind.Layered, PropertyId.BackgroundPositionX, PropertyId.BackgroundPositionY, PropertyId.BackgroundSize, PropertyId.MaskPosition, PropertyId.MaskSize);
        Set(Kind.Radius, PropertyId.BorderTopLeftRadius, PropertyId.BorderTopRightRadius, PropertyId.BorderBottomRightRadius, PropertyId.BorderBottomLeftRadius);
        Set(Kind.Position, PropertyId.TransformOrigin, PropertyId.PerspectiveOrigin, PropertyId.ObjectPosition);
        Set(Kind.Shadow, PropertyId.BoxShadow, PropertyId.TextShadow);
        Set(Kind.Filter, PropertyId.Filter, PropertyId.BackdropFilter);
        Set(Kind.ClipPath, PropertyId.ClipPath);
        Set(Kind.ShapeOutside, PropertyId.ShapeOutside);
        Set(Kind.BorderShape, PropertyId.BorderShape);
        Set(Kind.Transform, PropertyId.Transform, PropertyId.Translate, PropertyId.Rotate, PropertyId.Scale);
        Set(Kind.Visibility, PropertyId.Visibility);
        Set(Kind.FontVariations, PropertyId.FontVariationSettings);
        Set(Kind.LineHeight, PropertyId.LineHeight);
        Set(Kind.VerticalAlign, PropertyId.VerticalAlign);
        k[(int)PropertyId.BaselineShift] = Kind.None; // shares vertical-align's computed fields, which animate through vertical-align
        Set(Kind.Inset, PropertyId.TextDecorationInset);
        Set(Kind.Discrete, PropertyId.AlignmentBaseline, PropertyId.DominantBaseline, PropertyId.BaselineSource, PropertyId.InitialLetter, PropertyId.FieldSizing);

        // Row and column gap are keywords or lengths; `normal` is not interpolable, so the pair rule below decides.
        Set(Kind.Length, PropertyId.RowGap, PropertyId.ColumnGap);
        return k;
    }

    /// <summary>True when the property may appear in keyframes and be animated (discrete properties flip at the midpoint).</summary>
    public static bool IsAnimatable(PropertyId id) => Kinds[(int)id] != Kind.None;

    /// <summary>
    /// True when the property has an interpolation of its own (a transition on it starts without <c>allow-discrete</c> when the two
    /// values can be interpolated). Discrete-only properties return false.
    /// </summary>
    public static bool IsInterpolable(PropertyId id) => Kinds[(int)id] > Kind.Discrete;

    /// <summary>True for the properties a compositor can animate without relayout: transform, the individual transform properties and opacity.</summary>
    public static bool IsCompositorProperty(PropertyId id) => id is PropertyId.Transform or PropertyId.Translate or PropertyId.Rotate or PropertyId.Scale or PropertyId.Opacity
        or PropertyId.OffsetPath or PropertyId.OffsetDistance or PropertyId.OffsetPosition or PropertyId.OffsetAnchor or PropertyId.OffsetRotate;

    // ---------------------------------------------------------------------------------------------------------------- accessors

    private static Length GetLength(in ComputedValues v, PropertyId id) => id switch
    {
        PropertyId.Top => v.Top,
        PropertyId.Right => v.Right,
        PropertyId.Bottom => v.Bottom,
        PropertyId.Left => v.Left,
        PropertyId.Width => v.Width,
        PropertyId.Height => v.Height,
        PropertyId.MinWidth => v.MinWidth,
        PropertyId.MinHeight => v.MinHeight,
        PropertyId.MaxWidth => v.MaxWidth,
        PropertyId.MaxHeight => v.MaxHeight,
        PropertyId.MarginTop => v.MarginTop,
        PropertyId.MarginRight => v.MarginRight,
        PropertyId.MarginBottom => v.MarginBottom,
        PropertyId.MarginLeft => v.MarginLeft,
        PropertyId.PaddingTop => v.PaddingTop,
        PropertyId.PaddingRight => v.PaddingRight,
        PropertyId.PaddingBottom => v.PaddingBottom,
        PropertyId.PaddingLeft => v.PaddingLeft,
        PropertyId.TextIndent => v.TextIndent,
        PropertyId.LetterSpacing => v.LetterSpacing,
        PropertyId.WordSpacing => v.WordSpacing,
        PropertyId.FlexBasis => v.FlexBasis,
        PropertyId.ColumnWidth => v.ColumnWidth,
        PropertyId.ColumnHeight => v.ColumnHeight,
        PropertyId.TextDecorationThickness => v.TextDecorationThickness,
        PropertyId.TextUnderlineOffset => v.TextUnderlineOffset,
        PropertyId.RowGap => v.RowGap,
        PropertyId.ColumnGap => v.ColumnGap,
        PropertyId.OffsetDistance => v.OffsetDistance,
        PropertyId.TabSize => v.TabSize,
        _ => Length.Auto,
    };

    private static void SetLength(ref ComputedValues v, PropertyId id, Length value)
    {
        switch (id)
        {
            case PropertyId.Top: v.Top = value; break;
            case PropertyId.Right: v.Right = value; break;
            case PropertyId.Bottom: v.Bottom = value; break;
            case PropertyId.Left: v.Left = value; break;
            case PropertyId.Width: v.Width = value; break;
            case PropertyId.Height: v.Height = value; break;
            case PropertyId.MinWidth: v.MinWidth = value; break;
            case PropertyId.MinHeight: v.MinHeight = value; break;
            case PropertyId.MaxWidth: v.MaxWidth = value; break;
            case PropertyId.MaxHeight: v.MaxHeight = value; break;
            case PropertyId.MarginTop: v.MarginTop = value; break;
            case PropertyId.MarginRight: v.MarginRight = value; break;
            case PropertyId.MarginBottom: v.MarginBottom = value; break;
            case PropertyId.MarginLeft: v.MarginLeft = value; break;
            case PropertyId.PaddingTop: v.PaddingTop = value; break;
            case PropertyId.PaddingRight: v.PaddingRight = value; break;
            case PropertyId.PaddingBottom: v.PaddingBottom = value; break;
            case PropertyId.PaddingLeft: v.PaddingLeft = value; break;
            case PropertyId.TextIndent: v.TextIndent = value; break;
            case PropertyId.LetterSpacing: v.LetterSpacing = value; break;
            case PropertyId.WordSpacing: v.WordSpacing = value; break;
            case PropertyId.FlexBasis: v.FlexBasis = value; break;
            case PropertyId.ColumnWidth: v.ColumnWidth = value; break;
            case PropertyId.ColumnHeight: v.ColumnHeight = value; break;
            case PropertyId.TextDecorationThickness: v.TextDecorationThickness = value; break;
            case PropertyId.TextUnderlineOffset: v.TextUnderlineOffset = value; break;
            case PropertyId.RowGap: v.RowGap = value; break;
            case PropertyId.ColumnGap: v.ColumnGap = value; break;
            case PropertyId.OffsetDistance: v.OffsetDistance = value; break;
            case PropertyId.TabSize: v.TabSize = value; break;
        }
    }

    // Lengths whose range is [0, infinity): the interpolated value is clamped to it (CSS Values 4 §10.? "Range restrictions" via the property's
    // "Percentages / value range"); the others (margins, offsets, letter-spacing, text-indent, vertical-align) may be negative.
    private static bool NonNegative(PropertyId id) => id is PropertyId.Width or PropertyId.Height or PropertyId.MinWidth or PropertyId.MinHeight
        or PropertyId.MaxWidth or PropertyId.MaxHeight or PropertyId.PaddingTop or PropertyId.PaddingRight or PropertyId.PaddingBottom
        or PropertyId.PaddingLeft or PropertyId.ColumnWidth or PropertyId.ColumnHeight or PropertyId.TextDecorationThickness or PropertyId.FlexBasis or PropertyId.RowGap
        or PropertyId.ColumnGap or PropertyId.TabSize;

    private static double GetPx(in ComputedValues v, PropertyId id) => id switch
    {
        PropertyId.FontSize => v.FontSize,
        PropertyId.BorderTopWidth => v.BorderTopWidth,
        PropertyId.BorderRightWidth => v.BorderRightWidth,
        PropertyId.BorderBottomWidth => v.BorderBottomWidth,
        PropertyId.BorderLeftWidth => v.BorderLeftWidth,
        PropertyId.OutlineWidth => v.OutlineWidth,
        PropertyId.OutlineOffset => v.OutlineOffset,
        PropertyId.Perspective => v.Perspective,
        _ => 0,
    };

    private static void SetPx(ref ComputedValues v, PropertyId id, double value)
    {
        switch (id)
        {
            case PropertyId.FontSize: v.FontSize = value; v.FontSizeKeyword = 0; break;
            case PropertyId.BorderTopWidth: v.BorderTopWidth = value; break;
            case PropertyId.BorderRightWidth: v.BorderRightWidth = value; break;
            case PropertyId.BorderBottomWidth: v.BorderBottomWidth = value; break;
            case PropertyId.BorderLeftWidth: v.BorderLeftWidth = value; break;
            case PropertyId.OutlineWidth: v.OutlineWidth = value; break;
            case PropertyId.OutlineOffset: v.OutlineOffset = value; v.OutlineOffsetInset = false; break;
            // none is 0, so a perspective interpolated down to 0px is kept as the smallest number above it (it draws as 1px).
            case PropertyId.Perspective: v.Perspective = Math.Max(double.Epsilon, value); break;
        }
    }

    private static bool PxNonNegative(PropertyId id) => id != PropertyId.OutlineOffset;

    private static double GetNumber(in ComputedValues v, PropertyId id) => id switch
    {
        PropertyId.Opacity => v.Opacity,
        PropertyId.FlexGrow => v.FlexGrow,
        PropertyId.FlexShrink => v.FlexShrink,
        PropertyId.FontWeight => v.FontWeight,
        PropertyId.FontStretch => v.FontStretch,
        PropertyId.FontSizeAdjust => v.Ext.FontSizeAdjust,
        PropertyId.Order => v.Order,
        PropertyId.ColumnCount => v.ColumnCount,
        PropertyId.Orphans => v.Orphans,
        PropertyId.Widows => v.Widows,
        _ => 0,
    };

    private static void SetNumber(ref ComputedValues v, PropertyId id, double value)
    {
        switch (id)
        {
            case PropertyId.Opacity: v.Opacity = value; break; // clamped once all effects are composited
            case PropertyId.FlexGrow: v.FlexGrow = Math.Max(0, value); break;
            case PropertyId.FlexShrink: v.FlexShrink = Math.Max(0, value); break;
            case PropertyId.FontWeight: v.FontWeight = Math.Clamp(value, 1, 1000); break;
            case PropertyId.FontStretch: v.FontStretch = Math.Max(0, value); break;
            case PropertyId.FontSizeAdjust: v.Ext.FontSizeAdjust = Math.Max(double.Epsilon, value); break; // 0 is none; the smallest value is the number 0
            case PropertyId.Order: v.Order = ToInt(value); break;
            case PropertyId.ColumnCount: v.ColumnCount = Math.Max(1, ToInt(value)); break;
            case PropertyId.Orphans: v.Orphans = Math.Max(1, ToInt(value)); break;
            case PropertyId.Widows: v.Widows = Math.Max(1, ToInt(value)); break;
        }
    }

    private static double GetCornerK1(in ComputedValues v, PropertyId id) => id switch
    {
        PropertyId.CornerTopLeftShape => v.Ext.CornerTopLeftK1,
        PropertyId.CornerTopRightShape => v.Ext.CornerTopRightK1,
        PropertyId.CornerBottomRightShape => v.Ext.CornerBottomRightK1,
        _ => v.Ext.CornerBottomLeftK1,
    };

    private static void SetCornerK1(ref ComputedValues v, PropertyId id, double k1)
    {
        switch (id)
        {
            case PropertyId.CornerTopLeftShape: v.Ext.CornerTopLeftK1 = k1; break;
            case PropertyId.CornerTopRightShape: v.Ext.CornerTopRightK1 = k1; break;
            case PropertyId.CornerBottomRightShape: v.Ext.CornerBottomRightK1 = k1; break;
            default: v.Ext.CornerBottomLeftK1 = k1; break;
        }
    }

    // CSS Borders 4, "Interpolating corner shapes": the parameter K (stored here as K - 1) is interpolated through the position of its
    // curve's midpoint, so that bevel, round and square are evenly spread.
    private static double LerpCornerK1(double from, double to, double progress)
    {
        // The round trip through the half corner is not exact, and a corner that does not move must stay the shape it is.
        if (from.Equals(to) || progress == 0)
        {
            return from;
        }

        double v = Math.Clamp(Lerp(HalfCorner(1 + from), HalfCorner(1 + to), progress), 0, 1);
        double convex = v < 0.5 ? 1 - v : v;
        double k = v <= 0 ? double.NegativeInfinity
            : v >= 1 ? double.PositiveInfinity
            : v == 0.5 ? 0
            : Math.Log2(Math.Log(0.5) / Math.Log(convex)) * (v < 0.5 ? -1 : 1);
        return k - 1;

        static double HalfCorner(double k)
        {
            double half = Math.Pow(0.5, 1 / Math.Pow(2, Math.Abs(k)));
            return k < 0 ? 1 - half : half;
        }
    }

    // Web Animations 1 §5.3.? "integer": round to the nearest integer, ties toward positive infinity.
    private static int ToInt(double value)
    {
        double r = Math.Floor(value + 0.5);
        return (int)Math.Clamp(r, int.MinValue / 2, int.MaxValue / 2);
    }

    private static ColorValue GetColor(in ComputedValues v, PropertyId id) => id switch
    {
        PropertyId.Color => v.Color,
        PropertyId.BackgroundColor => v.BackgroundColor,
        PropertyId.BorderTopColor => v.BorderTopColor,
        PropertyId.BorderRightColor => v.BorderRightColor,
        PropertyId.BorderBottomColor => v.BorderBottomColor,
        PropertyId.BorderLeftColor => v.BorderLeftColor,
        PropertyId.OutlineColor => v.OutlineColor,
        PropertyId.TextDecorationColor => v.TextDecorationColor,
        PropertyId.CaretColor => v.CaretColor,
        PropertyId.AccentColor => v.AccentColor,
        PropertyId.TextEmphasisColor => v.Ext.EmphasisColor,
        PropertyId.TextFillColor => v.Ext.FillColor,
        PropertyId.TextStrokeColor => v.Ext.StrokeColor,
        _ => ColorValue.Black,
    };

    private static bool ColorAuto(in ComputedValues v, PropertyId id) => (id == PropertyId.CaretColor && v.CaretColorAuto) || (id == PropertyId.AccentColor && v.AccentColorAuto);

    private static void SetColor(ref ComputedValues v, PropertyId id, ColorValue c)
    {
        switch (id)
        {
            case PropertyId.Color: v.Color = c; break;
            case PropertyId.BackgroundColor: v.BackgroundColor = c; break;
            case PropertyId.BorderTopColor: v.BorderTopColor = c; break;
            case PropertyId.BorderRightColor: v.BorderRightColor = c; break;
            case PropertyId.BorderBottomColor: v.BorderBottomColor = c; break;
            case PropertyId.BorderLeftColor: v.BorderLeftColor = c; break;
            case PropertyId.OutlineColor: v.OutlineColor = c; break;
            case PropertyId.TextDecorationColor: v.TextDecorationColor = c; break;
            case PropertyId.CaretColor: v.CaretColor = c; v.CaretColorAuto = false; break;
            case PropertyId.AccentColor: v.AccentColor = c; v.AccentColorAuto = false; break;
            case PropertyId.TextEmphasisColor: v.Ext.EmphasisColor = c; break;
            case PropertyId.TextFillColor: v.Ext.FillColor = c; break;
            case PropertyId.TextStrokeColor: v.Ext.StrokeColor = c; break;
        }
    }

    private static CornerRadius GetRadius(in ComputedValues v, PropertyId id) => id switch
    {
        PropertyId.BorderTopLeftRadius => v.BorderTopLeftRadius,
        PropertyId.BorderTopRightRadius => v.BorderTopRightRadius,
        PropertyId.BorderBottomRightRadius => v.BorderBottomRightRadius,
        _ => v.BorderBottomLeftRadius,
    };

    private static void SetRadius(ref ComputedValues v, PropertyId id, CornerRadius r)
    {
        switch (id)
        {
            case PropertyId.BorderTopLeftRadius: v.BorderTopLeftRadius = r; break;
            case PropertyId.BorderTopRightRadius: v.BorderTopRightRadius = r; break;
            case PropertyId.BorderBottomRightRadius: v.BorderBottomRightRadius = r; break;
            default: v.BorderBottomLeftRadius = r; break;
        }
    }

    private static PositionSpec GetPosition(in ComputedValues v, PropertyId id)
    {
        PositionSpec p = id switch
        {
            PropertyId.TransformOrigin => v.TransformOrigin,
            PropertyId.PerspectiveOrigin => v.PerspectiveOrigin,
            _ => v.ObjectPosition,
        };
        return new PositionSpec(PercentFromStart(p.X), PercentFromStart(p.Y));
    }

    // A percentage measured from the far edge is the rest of 100% from the near one, so two positions add and interpolate alike.
    private static PositionAxis PercentFromStart(PositionAxis a) =>
        a.FromEnd && a.Offset.Kind == LengthKind.Percent ? new PositionAxis(Length.FromPercent(100 - a.Offset.Value), false) : a;

    private static void SetPosition(ref ComputedValues v, PropertyId id, PositionSpec p)
    {
        switch (id)
        {
            case PropertyId.TransformOrigin: v.TransformOrigin = p; break;
            case PropertyId.PerspectiveOrigin: v.PerspectiveOrigin = p; break;
            default: v.ObjectPosition = p; break;
        }
    }

    // ---------------------------------------------------------------------------------------------------------------- comparison

    /// <summary>
    /// Whether two computed values of the property are the same value. Typed properties compare without allocating; the rest compare
    /// by copying the property into a copy of one style and comparing the styles.
    /// </summary>
    public static bool ValuesEqual(StyleTable table, PropertyId id, in ComputedValues a, in ComputedValues b)
    {
        if (id == PropertyId.Overlay)
        {
            // The place in the top layer is not part of the value.
            return a.TopLayerOrder > 0 == b.TopLayerOrder > 0;
        }

        switch (Kinds[(int)id])
        {
            case Kind.Number:
            case Kind.Integer:
                return GetNumber(in a, id).Equals(GetNumber(in b, id));
            case Kind.CornerShape:
                return GetCornerK1(in a, id).Equals(GetCornerK1(in b, id));
            case Kind.ShapeOutside:
                return Equals(a.Ext.ShapeOutline, b.Ext.ShapeOutline) && Equals(a.Ext.ShapeImage, b.Ext.ShapeImage);
            case Kind.BorderShape:
                return Equals(a.Ext.BorderShapeOuter, b.Ext.BorderShapeOuter) && Equals(a.Ext.BorderShapeInner, b.Ext.BorderShapeInner);
            case Kind.Px:
                return GetPx(in a, id).Equals(GetPx(in b, id));
            case Kind.Length:
                return GetLength(in a, id).Equals(GetLength(in b, id)) && (id != PropertyId.FlexBasis || a.FlexBasisContent == b.FlexBasisContent)
                    && SameAnchorExpr(in a, in b, id);
            case Kind.Color:
                return GetColor(in a, id).Equals(GetColor(in b, id)) && ColorAuto(in a, id) == ColorAuto(in b, id);
            case Kind.Transform:
                return TransformOf(in a, id).Equals(TransformOf(in b, id));
            case Kind.None:
                return true;
            default:
            {
                ComputedValues x = a;
                table.CopyProperty(id, ref x, in b);
                return ComputedValues.ValueEquals(in x, in a);
            }
        }
    }

    // ---------------------------------------------------------------------------------------------------------------- pair rules

    /// <summary>
    /// Whether the two values of a property can be interpolated (CSS Values 4 §"Interpolation", Web Animations 1 §5.3). A pair that cannot, such as
    /// <c>auto</c> and a length, is animated discretely.
    /// </summary>
    public static bool CanInterpolate(PropertyId id, in ComputedValues a, in ComputedValues b) => CanInterpolate(id, in a, in b, b.Ext.InterpolateKeywords);

    // Keyframe values know nothing of the element they animate, so whether its sizing keywords interpolate is asked of the element.
    private static bool CanInterpolate(PropertyId id, in ComputedValues a, in ComputedValues b, bool allowKeywords)
    {
        switch (Kinds[(int)id])
        {
            case Kind.None:
            case Kind.RuleWidths:
                return id == PropertyId.ColumnRuleWidth
                    ? RuleListsInterpolable(a.ColumnRules.Widths, b.ColumnRules.Widths)
                    : RuleListsInterpolable(a.RowRules.Widths, b.RowRules.Widths);
            case Kind.RuleColors:
                return id == PropertyId.ColumnRuleColor
                    ? RuleListsInterpolable(a.ColumnRules.Colors, b.ColumnRules.Colors)
                    : RuleListsInterpolable(a.RowRules.Colors, b.RowRules.Colors);
            case Kind.RuleInset:
                return GetRuleInset(in a, id).OverlapJoin == GetRuleInset(in b, id).OverlapJoin;
            case Kind.Discrete:
                return false;
            case Kind.Number:
                // font-size-adjust: none and from-font are keywords.
                return id != PropertyId.FontSizeAdjust || (a.Ext.FontSizeAdjust > 0 && b.Ext.FontSizeAdjust > 0 && a.Ext.FontSizeAdjustMetric == b.Ext.FontSizeAdjustMetric);
            case Kind.Integer:
                // column-count: auto (0) is a keyword.
                return id != PropertyId.ColumnCount || (a.ColumnCount > 0 && b.ColumnCount > 0);
            case Kind.CornerShape:
            case Kind.Palette:
                return true;
            case Kind.ZIndex:
                return !a.ZIndexAuto && !b.ZIndexAuto;
            case Kind.Px:
                return id != PropertyId.Perspective || (a.Perspective > 0 && b.Perspective > 0);
            case Kind.Length:
            {
                if (id == PropertyId.FlexBasis && (a.FlexBasisContent || b.FlexBasisContent))
                {
                    return false;
                }

                if (id == PropertyId.TextIndent && (a.TextIndentHanging != b.TextIndentHanging || a.TextIndentEachLine != b.TextIndentEachLine))
                {
                    return false;
                }

                Length la = GetLength(in a, id), lb = GetLength(in b, id);
                // A size written with anchor-size() computes to auto until layout, so the anchor functions are asked about first.
                AnchorExpr? ea = AnchorExprOf(in a, id), eb = AnchorExprOf(in b, id);
                if (ea is not null || eb is not null)
                {
                    return AnchorSideInterpolable(ea, la) && AnchorSideInterpolable(eb, lb);
                }

                if (IsSizingProperty(id) && (SideOf(la) != SizeSide.Length || SideOf(lb) != SizeSide.Length))
                {
                    return CalcSizePair(la, lb, allowKeywords);
                }

                if (id == PropertyId.TabSize)
                {
                    // CSS Text 3 tab-size: a number of spaces or a length; the two interpolate only with their own kind.
                    return la.Kind == lb.Kind && la.Kind is LengthKind.Number or LengthKind.Px;
                }

                bool zeroOk = id is PropertyId.LetterSpacing or PropertyId.WordSpacing; // `normal` is 0 for the purpose of interpolation
                return LengthLike(la, zeroOk) && LengthLike(lb, zeroOk);
            }

            case Kind.LineHeight:
                return (a.LineHeight.Kind == LengthKind.Number && b.LineHeight.Kind == LengthKind.Number) || (LengthLike(a.LineHeight, false) && LengthLike(b.LineHeight, false));
            case Kind.Inset:
                // Text Decoration 4: text-decoration-inset animates by computed value, as a pair of lengths; `auto` is not interpolable.
                return LengthLike(a.Ext.InsetStart, false) && LengthLike(a.Ext.InsetEnd, false) && LengthLike(b.Ext.InsetStart, false) && LengthLike(b.Ext.InsetEnd, false);
            case Kind.VerticalAlign:
                // `baseline` is the zero offset for interpolation (CSS Inline 3: vertical-align animates as a length-percentage).
                return VerticalOffset(in a, out Length va) && VerticalOffset(in b, out Length vb) && LengthLike(va, false) && LengthLike(vb, false);
            case Kind.Color:
                // caret-color and accent-color: `auto` is a keyword and does not interpolate with a color (CSS UI 4).
                return !ColorAuto(in a, id) && !ColorAuto(in b, id);
            case Kind.FontVariations:
                return SameAxes(a.FontVariationSettings, b.FontVariationSettings);
            case Kind.ColorPair:
                // CSS Scrollbars 1 §2: the thumb and track colors interpolate; `auto` does not.
                return !a.ScrollbarColorAuto && !b.ScrollbarColorAuto;
            case Kind.Components:
                return ComponentsInterpolable(id, in a, in b);
            case Kind.AspectRatio:
                return AspectRatioInterpolable(in a, in b);
            case Kind.Grid:
                return GridInterpolable(GridOf(in a, id), GridOf(in b, id));
            case Kind.Layered:
                return LayeredInterpolable(id, in a, in b);
            case Kind.Radius:
            {
                CornerRadius ra = GetRadius(in a, id), rb = GetRadius(in b, id);
                return LengthLike(ra.Horizontal, false) && LengthLike(ra.Vertical, false) && LengthLike(rb.Horizontal, false) && LengthLike(rb.Vertical, false);
            }

            case Kind.Position:
            {
                PositionSpec pa = GetPosition(in a, id), pb = GetPosition(in b, id);
                return pa.X.FromEnd == pb.X.FromEnd && pa.Y.FromEnd == pb.Y.FromEnd && LengthLike(pa.X.Offset, false) && LengthLike(pb.X.Offset, false)
                    && LengthLike(pa.Y.Offset, false) && LengthLike(pb.Y.Offset, false);
            }

            case Kind.Shadow:
                return ShadowsInterpolable(id == PropertyId.BoxShadow ? a.BoxShadow : a.TextShadow, id == PropertyId.BoxShadow ? b.BoxShadow : b.TextShadow);
            case Kind.Filter:
                return FiltersInterpolable(id == PropertyId.Filter ? a.Filter : a.BackdropFilter, id == PropertyId.Filter ? b.Filter : b.BackdropFilter);
            case Kind.ClipPath:
                return ClipPathsInterpolable(a.ClipPath, b.ClipPath);
            case Kind.ShapeOutside:
                // CSS Shapes 1 section 5: basic shapes interpolate as they do for clip-path; images and lone boxes do not.
                return a.Ext.ShapeOutline is { } shape && b.Ext.ShapeOutline is { } other && ClipPathsInterpolable(shape, other);
            case Kind.BorderShape:
                return BorderShapesInterpolable(in a, in b);
            case Kind.Transform:
                return TransformsInterpolable(TransformOf(in a, id), TransformOf(in b, id), default);
            case Kind.Offset:
                return OffsetInterpolable(id, in a, in b);
            case Kind.Visibility:
                return a.Visibility == VisibilityKind.Visible || b.Visibility == VisibilityKind.Visible;
            default:
                return false;
        }
    }

    private static bool VerticalOffset(in ComputedValues v, out Length offset)
    {
        offset = v.VerticalAlign == VerticalAlignKind.Baseline ? Length.Zero : v.VerticalAlignOffset;
        return v.VerticalAlign is VerticalAlignKind.Baseline or VerticalAlignKind.Length;
    }

    private static bool LengthLike(Length l, bool zeroForNormal) => l.Kind is LengthKind.Px or LengthKind.Percent or LengthKind.Calc || (zeroForNormal && l.Kind == LengthKind.Normal);

    // ---------------------------------------------------------------------------------------------------------------- interpolation

    /// <summary>
    /// Sets property <paramref name="id"/> of <paramref name="result"/> to the value <paramref name="progress"/> of the way from
    /// <paramref name="from"/> to <paramref name="to"/>. Progress may be outside 0 to 1 (easing overshoot). A pair that cannot be interpolated
    /// is animated discretely: the first value below progress 0.5, the second from there on.
    /// </summary>
    /// <returns>True when the value was interpolated, false when the discrete rule applied.</returns>
    public static bool Interpolate(StyleTable table, PropertyId id, in ComputedValues from, in ComputedValues to, double progress, ref ComputedValues result,
        in InterpolationContext context, InterpolationScratch? scratch)
    {
        if (!double.IsFinite(progress))
        {
            progress = double.IsNaN(progress) ? 0 : progress > 0 ? 1 : 0;
        }

        s_zoom = result.Zoom;
        Kind kind = Kinds[(int)id];
        if (kind == Kind.Visibility)
        {
            result.Visibility = InterpolateVisibility(from.Visibility, to.Visibility, progress);
            return CanInterpolate(id, in from, in to);
        }

        bool keywords = result.Ext.InterpolateKeywords;
        if (!CanInterpolate(id, in from, in to, keywords))
        {
            CopyDiscrete(table, id, in from, in to, progress, ref result);
            return false;
        }

        switch (kind)
        {
            case Kind.RuleWidths:
                InterpolateRuleWidths(id, in from, in to, progress, ref result);
                return true;
            case Kind.RuleColors:
                InterpolateRuleColors(id, in from, in to, progress, ref result, context.CurrentColor);
                return true;
            case Kind.RuleInset:
            {
                RuleInset a = GetRuleInset(in from, id), b = GetRuleInset(in to, id);
                SetRuleInset(ref result, id, new RuleInset(Lerp(a.Px, b.Px, progress), Lerp(a.Percent, b.Percent, progress), a.OverlapJoin, a.HasPercent || b.HasPercent));
                return true;
            }

            case Kind.Number:
                SetNumber(ref result, id, Lerp(GetNumber(in from, id), GetNumber(in to, id), progress));
                if (id == PropertyId.FontSizeAdjust)
                {
                    result.Ext.FontSizeAdjustMetric = from.Ext.FontSizeAdjustMetric; // the ends share it, or they would not interpolate
                }

                return true;
            case Kind.Integer:
                SetNumber(ref result, id, Lerp(GetNumber(in from, id), GetNumber(in to, id), progress));
                return true;
            case Kind.CornerShape:
                SetCornerK1(ref result, id, LerpCornerK1(GetCornerK1(in from, id), GetCornerK1(in to, id), progress));
                return true;
            case Kind.ZIndex:
                result.ZIndexAuto = false;
                result.ZIndex = ToInt(Lerp(from.ZIndex, to.ZIndex, progress));
                return true;
            case Kind.Px:
            {
                double v = Lerp(GetPx(in from, id), GetPx(in to, id), progress);
                SetPx(ref result, id, PxNonNegative(id) ? Math.Max(0, v) : v);
                return true;
            }

            case Kind.Length:
            {
                if (AnchorExprOf(in from, id) is not null || AnchorExprOf(in to, id) is not null)
                {
                    InterpolateAnchorExpr(id, in from, in to, progress, ref result);
                    return true;
                }

                Length la = GetLength(in from, id), lb = GetLength(in to, id);
                if (id == PropertyId.TextIndent)
                {
                    (result.TextIndentHanging, result.TextIndentEachLine) = (from.TextIndentHanging, from.TextIndentEachLine);
                }

                SetLength(ref result, id, IsSizingProperty(id) && CalcSizePair(la, lb, keywords)
                    ? CombineCalcSize(la, 1 - progress, lb, progress)
                    : LerpLength(la.Kind == LengthKind.Normal ? Length.Zero : la, lb.Kind == LengthKind.Normal ? Length.Zero : lb, progress, NonNegative(id)));
                if (id == PropertyId.FlexBasis)
                {
                    result.FlexBasisContent = false;
                }

                return true;
            }

            case Kind.LineHeight:
                result.LineHeight = from.LineHeight.Kind == LengthKind.Number
                    ? new Length(LengthKind.Number, Math.Max(0, Lerp(from.LineHeight.Value, to.LineHeight.Value, progress)))
                    : LerpLength(from.LineHeight, to.LineHeight, progress, true);
                return true;
            case Kind.Inset:
                result.Ext.InsetStart = LerpLength(from.Ext.InsetStart, to.Ext.InsetStart, progress, false);
                result.Ext.InsetEnd = LerpLength(from.Ext.InsetEnd, to.Ext.InsetEnd, progress, false);
                return true;
            case Kind.VerticalAlign:
                result.VerticalAlign = VerticalAlignKind.Length;
                VerticalOffset(in from, out Length vf);
                VerticalOffset(in to, out Length vt);
                result.VerticalAlignOffset = LerpLength(vf, vt, progress, false);
                return true;
            case Kind.Color:
            {
                ColorValue a = GetColor(in from, id), b = GetColor(in to, id);
                if (a.IsCurrentColor && b.IsCurrentColor)
                {
                    SetColor(ref result, id, a);
                }
                else
                {
                    SetColor(ref result, id, LerpColor(a.Resolve(context.CurrentColor), b.Resolve(context.CurrentColor), progress));
                }

                return true;
            }

            case Kind.FontVariations:
                result.FontVariationSettings = CombineAxes(from.FontVariationSettings!, to.FontVariationSettings!, 1 - progress, progress);
                return true;
            case Kind.Palette:
                result.Ext.FontPalette = MixPalettes(from.Ext.FontPalette, to.Ext.FontPalette, progress);
                return true;
            case Kind.ColorPair:
                result.ScrollbarColorAuto = false;
                result.ScrollbarThumbColor = LerpColor(from.ScrollbarThumbColor.Resolve(context.CurrentColor), to.ScrollbarThumbColor.Resolve(context.CurrentColor), progress);
                result.ScrollbarTrackColor = LerpColor(from.ScrollbarTrackColor.Resolve(context.CurrentColor), to.ScrollbarTrackColor.Resolve(context.CurrentColor), progress);
                return true;
            case Kind.AspectRatio:
                InterpolateAspectRatio(in from, in to, progress, ref result);
                return true;
            case Kind.Grid:
                if (id == PropertyId.GridTemplateColumns)
                {
                    result.GridTemplateColumns = LerpGrid(from.GridTemplateColumns, to.GridTemplateColumns, progress);
                }
                else
                {
                    result.GridTemplateRows = LerpGrid(from.GridTemplateRows, to.GridTemplateRows, progress);
                }

                return true;
            case Kind.Layered:
                InterpolateLayered(id, in from, in to, progress, ref result);
                return true;
            case Kind.Components:
                CombineComponents(id, in from, in to, progress, false, ref result);
                return true;
            case Kind.Radius:
            {
                CornerRadius ra = GetRadius(in from, id), rb = GetRadius(in to, id);
                SetRadius(ref result, id, new CornerRadius(LerpLength(ra.Horizontal, rb.Horizontal, progress, true), LerpLength(ra.Vertical, rb.Vertical, progress, true)));
                return true;
            }

            case Kind.Offset:
                InterpolateOffset(id, in from, in to, progress, ref result);
                return true;
            case Kind.Position:
            {
                PositionSpec pa = GetPosition(in from, id), pb = GetPosition(in to, id);
                SetPosition(ref result, id, new PositionSpec(
                    new PositionAxis(LerpLength(pa.X.Offset, pb.X.Offset, progress, false), pa.X.FromEnd),
                    new PositionAxis(LerpLength(pa.Y.Offset, pb.Y.Offset, progress, false), pa.Y.FromEnd)));
                if (id == PropertyId.TransformOrigin)
                {
                    result.TransformOriginZ = Lerp(from.TransformOriginZ, to.TransformOriginZ, progress);
                }

                return true;
            }

            case Kind.Shadow:
                if (id == PropertyId.BoxShadow)
                {
                    result.BoxShadow = LerpShadows(from.BoxShadow, to.BoxShadow, progress, context.CurrentColor);
                }
                else
                {
                    result.TextShadow = LerpShadows(from.TextShadow, to.TextShadow, progress, context.CurrentColor);
                }

                return true;
            case Kind.Filter:
                if (id == PropertyId.Filter)
                {
                    result.Filter = LerpFilters(from.Filter, to.Filter, progress, context.CurrentColor);
                }
                else
                {
                    result.BackdropFilter = LerpFilters(from.BackdropFilter, to.BackdropFilter, progress, context.CurrentColor);
                }

                return true;
            case Kind.BorderShape:
                result.Ext.BorderShapeOuter = LerpBorderShape(from.Ext.BorderShapeOuter!, to.Ext.BorderShapeOuter!, progress);
                result.Ext.BorderShapeInner = from.Ext.BorderShapeInner is null ? null : LerpBorderShape(from.Ext.BorderShapeInner, to.Ext.BorderShapeInner!, progress);
                return true;
            case Kind.ClipPath:
                result.ClipPath = LerpClipPaths(from.ClipPath, to.ClipPath, progress);
                return true;
            case Kind.ShapeOutside:
                result.Ext.ShapeOutline = LerpBorderShape(from.Ext.ShapeOutline!, to.Ext.ShapeOutline!, progress);
                result.Ext.ShapeImage = null;
                return true;
            case Kind.Transform:
                SetTransform(ref result, id, InterpolateTransform(id, TransformOf(in from, id), TransformOf(in to, id), progress, in context, scratch));
                return true;
            default:
                CopyDiscrete(table, id, in from, in to, progress, ref result);
                return false;
        }
    }

    private static double Lerp(double a, double b, double t) => a + ((b - a) * t);

    // CSS Fonts 4 section 9.2: palettes interpolate as a palette-mix() of the two ends in Oklab. The percentages stay within 0 and 100, and
    // equal halves are left out, as in the computed value of a written palette-mix().
    private static string? MixPalettes(string? from, string? to, double progress)
    {
        if (progress <= 0 || string.Equals(from, to, StringComparison.Ordinal))
        {
            return from;
        }

        if (progress >= 1)
        {
            return to;
        }

        double second = Math.Round(progress * 100, 4);
        string a = from ?? "normal", b = to ?? "normal";
        // A mix of mixes grows with each retarget, so past a bound the change is discrete.
        if (a.Length + b.Length > MaxPaletteTextLength)
        {
            return progress < 0.5 ? from : to;
        }

        return second == 50
            ? "palette-mix(in oklab, " + a + ", " + b + ")"
            : "palette-mix(in oklab, " + a + " " + CssText.Number(Math.Round(100 - second, 4)) + "%, " + b + " " + CssText.Number(second) + "%)";
    }

    private const int MaxPaletteTextLength = 1024;

    // Web Animations 1 §5.3 "discrete": the first value for progress below 0.5, the second from there on.
    private static void CopyDiscrete(StyleTable table, PropertyId id, in ComputedValues from, in ComputedValues to, double progress, ref ComputedValues result)
    {
        bool displays = id == PropertyId.Display && from.Display.IsNone != to.Display.IsNone;
        if (displays || (id == PropertyId.ContentVisibility
            && (from.ContentVisibility == ContentVisibilityKind.Hidden) != (to.ContentVisibility == ContentVisibilityKind.Hidden)))
        {
            // CSS Display 4 §2.7 and CSS Containment 2 §4: between the ends of the animation the value that is not none (not hidden) applies,
            // so the element stays displayed and its contents drawn.
            bool useTo = progress >= 1 || (progress > 0 && (displays ? from.Display.IsNone : from.ContentVisibility == ContentVisibilityKind.Hidden));
            if (useTo)
            {
                table.CopyProperty(id, ref result, in to);
            }
            else
            {
                table.CopyProperty(id, ref result, in from);
            }

            return;
        }

        if (id == PropertyId.Overlay)
        {
            // CSS Position 4 §3.3: auto at every point between the ends when either end is auto, so the element stays in the top layer
            // until a transition out of it is over.
            bool useFrom = progress <= 0 || (progress < 1 && to.TopLayerOrder == 0);
            table.CopyProperty(id, ref result, in useFrom ? ref from : ref to);
            return;
        }

        if (progress < 0.5)
        {
            table.CopyProperty(id, ref result, in from);
        }
        else
        {
            table.CopyProperty(id, ref result, in to);
        }
    }

    // CSS Color 4 §12: legacy sRGB colors mix premultiplied in sRGB, any other color in Oklab (see ColorInterpolation).
    private static ColorValue LerpColor(ColorValue a, ColorValue b, double t) => ColorInterpolation.Lerp(in a, in b, t);

    private static float Chan(double v) => (float)Math.Clamp(v, 0, 1);

    private static VisibilityKind InterpolateVisibility(VisibilityKind a, VisibilityKind b, double t)
    {
        // CSS Transitions 1 / Web Animations: visible when either end is visible and progress is strictly between 0 and 1.
        if (a == VisibilityKind.Visible || b == VisibilityKind.Visible)
        {
            if (t <= 0)
            {
                return a;
            }

            if (t >= 1)
            {
                return b;
            }

            return VisibilityKind.Visible;
        }

        return t < 0.5 ? a : b;
    }

    // The effective zoom (CSS Viewport 1 section 4) of the element whose value is being interpolated or combined. A calculation that mixes px
    // and percentages is kept in unzoomed units under that zoom, as the same calculation written in a style sheet is.
    [ThreadStatic]
    private static double s_zoom;

    private static double AnimZoom => s_zoom > 0 ? s_zoom : 1;

    private static string UnzoomedCss(Length l) => l.Kind == LengthKind.Px ? CssText.Number(l.Value / AnimZoom) + "px" : l.ToCss();

    /// <summary>Linear interpolation of two lengths; a px and a percentage mix becomes a <c>calc()</c> (CSS Values 4 §10.? addition of lengths).</summary>
    internal static Length LerpLength(Length a, Length b, double t, bool nonNegative)
    {
        // A percentage beside a length (CSS Values 4, addition of percentages and lengths): a sum without a length is a plain percentage,
        // and one whose percentage is zero still says so, at either end of the range: calc(0% + 40px).
        if ((a.Kind == LengthKind.Percent && b.Kind == LengthKind.Px) || (a.Kind == LengthKind.Px && b.Kind == LengthKind.Percent))
        {
            double percent = a.Kind == LengthKind.Percent ? a.Value * (1 - t) : b.Value * t;
            double px = a.Kind == LengthKind.Px ? a.Value * (1 - t) : b.Value * t;
            if (px == 0)
            {
                return Length.FromPercent(nonNegative ? Math.Max(0, percent) : percent);
            }

            if (percent == 0)
            {
                return Length.PxWithZeroPercent(nonNegative ? Math.Max(0, px) : px);
            }
        }
        else if (t == 1 && b.Kind != LengthKind.Calc)
        {
            // At the end of the range the result is the end value itself, not a calc() that adds up to it; a sum that had a percentage
            // still says so.
            return a.Kind == LengthKind.Calc && b.Kind == LengthKind.Px && a.ToCss().Contains('%', StringComparison.Ordinal) ? Length.PxWithZeroPercent(b.Value) : b;
        }

        if (a.Kind == LengthKind.Px && b.Kind == LengthKind.Px)
        {
            double v = Lerp(a.Value, b.Value, t);
            return Length.FromPx(nonNegative ? Math.Max(0, v) : v);
        }

        if (a.Kind == LengthKind.Percent && b.Kind == LengthKind.Percent)
        {
            double v = Lerp(a.Value, b.Value, t);
            return Length.FromPercent(nonNegative ? Math.Max(0, v) : v);
        }

        if (a.Kind == LengthKind.Number && b.Kind == LengthKind.Number)
        {
            double v = Lerp(a.Value, b.Value, t);
            return new Length(LengthKind.Number, nonNegative ? Math.Max(0, v) : v);
        }

        string text = "calc(" + UnzoomedCss(a) + " * " + CssText.Number(1 - t) + " + " + UnzoomedCss(b) + " * " + CssText.Number(t) + ")";
        if (CssQuantity.TryParse(CssTree.ParseComponentValueList(text).Values, QuantityKinds.LengthPercentage, out CssQuantity q))
        {
            var sum = new CalcValue(q, LengthContext.Default, AnimZoom);
            // CSS Values 4 section 10.13: a sum whose length part is zero is its percentage.
            string written = sum.Text;
            return written.StartsWith("calc(", StringComparison.Ordinal) && written.EndsWith("% + 0px)", StringComparison.Ordinal)
                && double.TryParse(written.AsSpan(5, written.Length - 13), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double percent)
                ? Length.FromPercent(nonNegative ? Math.Max(0, percent) : percent)
                : new Length(LengthKind.Calc, 0, sum);
        }

        return t < 0.5 ? a : b;
    }

    // CSS Fonts 4 section 8.2: two settings interpolate axis by axis when they name the same axes; otherwise the change is discrete.
    private static bool SameAxes(FontVariationSettings? a, FontVariationSettings? b)
    {
        if (a is null || b is null || a.Count != b.Count)
        {
            return false;
        }

        for (int i = 0; i < a.Count; i++)
        {
            if (AxisValue(b, a.TagAt(i)) is null)
            {
                return false;
            }
        }

        return true;
    }

    private static float? AxisValue(FontVariationSettings settings, string tag)
    {
        for (int i = 0; i < settings.Count; i++)
        {
            if (string.Equals(settings.TagAt(i), tag, StringComparison.Ordinal))
            {
                return settings.ValueAt(i);
            }
        }

        return null;
    }

    private static FontVariationSettings CombineAxes(FontVariationSettings a, FontVariationSettings b, double weightA, double weightB)
    {
        var tags = new string[a.Count];
        var values = new float[a.Count];
        for (int i = 0; i < tags.Length; i++)
        {
            tags[i] = a.TagAt(i);
            double value = (a.ValueAt(i) * weightA) + (AxisValue(b, tags[i])!.Value * weightB);
            // Three decimals, so that the error of the progress and of the single precision values does not show: 45, not 44.9999.
            values[i] = (float)Math.Clamp(Math.Round(value, 3), -float.MaxValue, float.MaxValue);
        }

        return new FontVariationSettings(tags, values);
    }
}

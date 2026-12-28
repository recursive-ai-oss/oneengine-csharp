using System;
using System.Collections.Generic;
using RecursiveAI.OneHtml.Css;
using OneRender.Style;
using OneRender.Text;

namespace RecursiveAI.OneEngine;

public sealed partial record TextStyle
{
    /// <summary><c>color</c>.</summary>
    public ColorValue Color { get; internal set; } = ColorValue.Black;

    /// <summary><c>font-family</c>.</summary>
    public FontFamilyList FontFamily { get; internal set; } = FontFamilyList.Default;

    /// <summary><c>font-size</c> in px.</summary>
    public double FontSize { get; internal set; } = 16;

    /// <summary>The size keyword (1 <c>xx-small</c> to 8 <c>xxx-large</c>, 4 <c>medium</c>) the size still is, or 0.</summary>
    public byte FontSizeKeyword { get; internal set; } = 4;

    /// <summary>True while the size follows from a keyword, so that a monospace family scales it.</summary>
    public bool FontSizeRelative { get; internal set; } = true;

    /// <summary><c>font-weight</c>.</summary>
    public double FontWeight { get; internal set; } = 400;

    /// <summary><c>font-style</c>.</summary>
    public FontStyleKind FontStyle { get; internal set; }

    /// <summary>The angle of <c>oblique</c> in degrees.</summary>
    public double ObliqueAngle { get; internal set; } = 14;

    /// <summary><c>font-stretch</c> (<c>font-width</c>) as a percentage.</summary>
    public double FontStretch { get; internal set; } = 100;

    /// <summary><c>line-height</c>: <c>normal</c>, a number or px.</summary>
    public Length LineHeight { get; internal set; } = Length.Normal;

    /// <summary>The line height in px that <c>lh</c> reads; 0 for <c>normal</c>.</summary>
    public double UsedLineHeight => LineHeight.Kind switch
    {
        LengthKind.Number => LineHeight.Value * FontSize,
        LengthKind.Px => LineHeight.Value,
        _ => 0,
    };

    /// <summary><c>letter-spacing</c>; a percentage is of the font size.</summary>
    public Length LetterSpacing { get; internal set; } = Length.Normal;

    /// <summary><c>word-spacing</c>.</summary>
    public Length WordSpacing { get; internal set; } = Length.Normal;

    /// <summary><c>text-align</c>.</summary>
    public TextAlignKind TextAlign { get; internal set; }

    /// <summary>The alignment also places block children (<c>-webkit-center</c> and its siblings).</summary>
    public bool TextAlignBlocks { get; internal set; }

    /// <summary><c>text-align-last</c>.</summary>
    public TextAlignLastKind TextAlignLast { get; internal set; }

    /// <summary><c>text-justify</c>.</summary>
    public TextJustifyKind TextJustify { get; internal set; }

    /// <summary>The length of <c>text-indent</c>.</summary>
    public Length TextIndent { get; internal set; } = Length.Zero;

    /// <summary><c>text-indent</c> has <c>hanging</c>.</summary>
    public bool TextIndentHanging { get; internal set; }

    /// <summary><c>text-indent</c> has <c>each-line</c>.</summary>
    public bool TextIndentEachLine { get; internal set; }

    /// <summary>The case of <c>text-transform</c>.</summary>
    public TextTransformKind TextTransform { get; internal set; }

    /// <summary>The rest of <c>text-transform</c>: 1 <c>full-width</c>, 2 <c>full-size-kana</c>.</summary>
    public byte TransformFlags { get; internal set; }

    /// <summary><c>white-space-collapse</c>.</summary>
    public WhiteSpaceCollapseKind WhiteSpaceCollapse { get; internal set; }

    /// <summary><c>text-wrap-mode</c>.</summary>
    public TextWrapModeKind TextWrapMode { get; internal set; }

    /// <summary><c>text-wrap-style</c>: auto, balance, stable, pretty.</summary>
    public byte TextWrapStyle { get; internal set; }

    /// <summary><c>word-break</c>.</summary>
    public WordBreakKind WordBreak { get; internal set; }

    /// <summary><c>overflow-wrap</c>.</summary>
    public OverflowWrapKind OverflowWrap { get; internal set; }

    /// <summary><c>line-break</c>.</summary>
    public LineBreakKind LineBreak { get; internal set; }

    /// <summary><c>hyphens</c>.</summary>
    public HyphensKind Hyphens { get; internal set; }

    /// <summary><c>hyphenate-character</c>, or null for <c>auto</c>.</summary>
    public string? HyphenString { get; internal set; }

    /// <summary><c>tab-size</c>: a number or a length.</summary>
    public Length TabSize { get; internal set; } = new(LengthKind.Number, 8);

    /// <summary><c>text-shadow</c>.</summary>
    public ShadowList TextShadow { get; internal set; } = ShadowList.None;

    /// <summary><c>font-kerning: none</c>.</summary>
    public bool FontKerningNone { get; internal set; }

    /// <summary>The <c>font-synthesis</c> longhands that are <c>none</c>: 1 weight, 2 style, 4 small caps, 8 style <c>oblique-only</c>.</summary>
    public byte FontSynthesisOff { get; internal set; }

    /// <summary><c>font-synthesis-position: none</c>.</summary>
    public bool NoPositionSynthesis { get; internal set; }

    /// <summary><c>font-optical-sizing: none</c>.</summary>
    public bool FontOpticalSizingNone { get; internal set; }

    /// <summary><c>font-variation-settings</c>, or null for <c>normal</c>.</summary>
    public FontVariationSettings? FontVariationSettings { get; internal set; }

    /// <summary><c>font-variant-ligatures</c>, or null for <c>normal</c>.</summary>
    public string? FontVariantLigatures { get; internal set; }

    /// <summary><c>font-variant-caps</c>, or null for <c>normal</c>.</summary>
    public string? FontVariantCaps { get; internal set; }

    /// <summary><c>font-variant-numeric</c>, or null for <c>normal</c>.</summary>
    public string? FontVariantNumeric { get; internal set; }

    /// <summary><c>font-variant-east-asian</c>, or null for <c>normal</c>.</summary>
    public string? FontVariantEastAsian { get; internal set; }

    /// <summary><c>font-variant-position</c>, or null for <c>normal</c>.</summary>
    public string? FontVariantPosition { get; internal set; }

    /// <summary><c>font-variant-alternates</c>, or null for <c>normal</c>.</summary>
    public string? FontVariantAlternates { get; internal set; }

    /// <summary><c>font-variant-emoji</c>, or null for <c>normal</c>.</summary>
    public string? FontVariantEmoji { get; internal set; }

    /// <summary><c>font-feature-settings</c>, or null for <c>normal</c>.</summary>
    public string? FontFeatureSettings { get; internal set; }

    /// <summary><c>font-size-adjust</c>: 0 <c>none</c>, -1 <c>from-font</c>, else the number.</summary>
    public double FontSizeAdjust { get; internal set; }

    /// <summary>Which metric <see cref="FontSizeAdjust"/> is of: ex, cap, ch width, ic width, ic height.</summary>
    public byte FontSizeAdjustMetric { get; internal set; }

    /// <summary><c>font-language-override</c>, or null for <c>normal</c>.</summary>
    public string? LanguageOverride { get; internal set; }

    /// <summary><c>font-palette</c>, or null for <c>normal</c>.</summary>
    public string? FontPalette { get; internal set; }

    /// <summary><c>text-underline-offset</c>; <c>auto</c> initially.</summary>
    public Length TextUnderlineOffset { get; internal set; } = Length.Auto;

    /// <summary><c>text-underline-position</c>: 1 from-font, 2 under, 4 left, 8 right.</summary>
    public byte TextUnderlinePosition { get; internal set; }

    /// <summary><c>text-decoration-skip-ink</c>: auto, none, all.</summary>
    public byte SkipInk { get; internal set; }

    /// <summary>The mark of <c>text-emphasis-style</c>: 0 none, 1 to 5 dot to sesame, 6 a string, 7 the default for the writing mode.</summary>
    public byte EmphasisShape { get; internal set; }

    /// <summary>The mark is <c>open</c>.</summary>
    public bool EmphasisOpen { get; internal set; }

    /// <summary>The string mark.</summary>
    public string? EmphasisString { get; internal set; }

    /// <summary><c>text-emphasis-color</c>.</summary>
    public ColorValue EmphasisColor { get; internal set; } = ColorValue.CurrentColor;

    /// <summary><c>text-emphasis-position</c>: 1 under, 2 left, 4 a side was given, 8 <c>auto</c>.</summary>
    public byte EmphasisPosition { get; internal set; }

    /// <summary><c>-webkit-text-fill-color</c>.</summary>
    public ColorValue FillColor { get; internal set; } = ColorValue.CurrentColor;

    /// <summary><c>ruby-align</c>.</summary>
    public byte RubyAlign { get; internal set; }

    /// <summary><c>ruby-position</c>.</summary>
    public byte RubyPosition { get; internal set; }

    /// <summary><c>ruby-overhang</c>.</summary>
    public byte RubyOverhang { get; internal set; }

    /// <summary><c>ruby-merge</c>.</summary>
    public byte RubyMerge { get; internal set; }

    /// <summary><c>math-depth</c>.</summary>
    public int MathDepth { get; internal set; }

    /// <summary><c>math-style: compact</c>.</summary>
    public bool MathCompact { get; internal set; }

    /// <summary><c>text-autospace</c>: the bits of the spaces it turns off.</summary>
    public byte Autospace { get; internal set; }

    /// <summary><c>text-spacing-trim</c>.</summary>
    public byte SpacingTrim { get; internal set; }

    /// <summary><c>hanging-punctuation</c>: 1 first, 2 last, 4 force-end, 8 allow-end.</summary>
    public byte HangPunct { get; internal set; }

    /// <summary>The over edge of <c>text-box-edge</c>.</summary>
    public byte TextBoxOver { get; internal set; }

    /// <summary>The under edge of <c>text-box-edge</c>.</summary>
    public byte TextBoxUnder { get; internal set; }

    /// <summary><c>word-space-transform</c>: 1 space, 2 ideographic space, 4 <c>auto-phrase</c>.</summary>
    public byte WordSpaceTransform { get; internal set; }
}

public static partial class StyleProperties
{
    private const Dirt Font = Dirt.Layout | Dirt.Paint;
    private static readonly double[] StretchPercents = [50, 62.5, 75, 87.5, 100, 112.5, 125, 150, 200];
    private static readonly string[] StretchWords = ["ultra-condensed", "extra-condensed", "condensed", "semi-condensed", "normal", "semi-expanded", "expanded", "extra-expanded", "ultra-expanded"];
    private static readonly string[] SizeAdjustMetrics = ["ex-height", "cap-height", "ch-width", "ic-width", "ic-height"];
    private static readonly string[] TextBoxOverWords = ["auto", "text", "cap", "ex", "ideographic", "ideographic-ink"];
    private static readonly string[] TextBoxUnderWords = ["auto", "text", "alphabetic", "ideographic", "ideographic-ink"];
    private static readonly string[] HangingWords = ["first", "last", "force-end", "allow-end"];
    private static readonly string[] EmphasisShapes = ["dot", "circle", "double-circle", "triangle", "sesame"];

    static partial void AddText(List<StyleProperty> to)
    {
        GroupAccess<TextStyle> g = Groups.Text;
        to.AddRange([
            g.Define<SpecifiedColor, ColorValue>("color", Dirt.Paint, s => s.Color, (s, v) => s.Color = v, StyleParsing.Color, ComputeColor, (v, _) => v.ToCss(), StyleOrder.Color),

            g.Define<FontFamilyList, FontFamilyList>("font-family", Font, s => s.FontFamily, (s, v) => s.FontFamily = v, ParseFontFamily, (_, f) => f, (v, _) => v.ToCss(), StyleOrder.FontChoice),
            g.Define<SpecifiedFontSize, (double, byte, bool)>("font-size", Font, s => (s.FontSize, s.FontSizeKeyword, s.FontSizeRelative), (s, v) => (s.FontSize, s.FontSizeKeyword, s.FontSizeRelative) = v,
                ParseFontSize, ComputeFontSize, (v, _) => StyleParsing.Px(v.Item1), StyleOrder.FontSize),
            g.Define("font-weight", Font, s => s.FontWeight, (s, v) => s.FontWeight = v,
                (ComponentValueList v, out FontWeightValue w) => TypedProperties.TryParseFontWeight(v, out w!) && w is not null,
                (b, w) => w.Resolve(b.Parent.Text.FontWeight), (v, _) => StyleParsing.Number(v), StyleOrder.Font),
            g.Value("font-style", Font, s => (s.FontStyle, s.ObliqueAngle), (s, v) => (s.FontStyle, s.ObliqueAngle) = v, ParseFontStyle,
                v => v.FontStyle == FontStyleKind.Italic ? "italic" : v.FontStyle == FontStyleKind.Normal ? "normal"
                    : v.ObliqueAngle == 14 ? "oblique" : "oblique " + StyleParsing.Number(v.ObliqueAngle) + "deg", StyleOrder.Font),
            g.Value("font-stretch", Font, s => s.FontStretch, (s, v) => s.FontStretch = v, ParseFontStretch, v => StyleParsing.Number(v) + "%", StyleOrder.Font),
            g.Define("line-height", Dirt.Layout, s => s.LineHeight, (s, v) => s.LineHeight = v,
                (ComponentValueList v, out LengthSpec l) => LengthSpec.Parse(v, "normal", QuantityKinds.Length | QuantityKinds.Percentage | QuantityKinds.Number | QuantityKinds.NonNegative, out l),
                (b, l) =>
                {
                    Length x = l.Compute(b, true, Length.Normal);
                    return x.IsPercentage ? new Length(LengthKind.Px, x.Resolve(b.Text.FontSize)) : x;
                },
                (v, s) => v.Kind == LengthKind.Number ? StyleParsing.Px(v.Value * s.Text.FontSize) : v.ToCss(), StyleOrder.LineHeight),

            Spacing(g, "letter-spacing", s => s.LetterSpacing, (s, v) => s.LetterSpacing = v, "normal"),
            Spacing(g, "word-spacing", s => s.WordSpacing, (s, v) => s.WordSpacing = v, "0px"),

            g.Value("text-align", Dirt.Layout, s => (s.TextAlign, s.TextAlignBlocks), (s, v) => (s.TextAlign, s.TextAlignBlocks) = v, ParseTextAlign,
                v => v.TextAlignBlocks ? "-webkit-" + TextAlignWords[(int)v.TextAlign] : TextAlignWords[(int)v.TextAlign]),
            g.Keyword("text-align-last", Dirt.Layout, s => s.TextAlignLast, (s, v) => s.TextAlignLast = v, ["auto", "start", "end", "left", "right", "center", "justify", "match-parent"]),
            g.Keyword("text-justify", Dirt.Layout, s => s.TextJustify, (s, v) => s.TextJustify = v, ["auto", "none", "inter-word", "inter-character"]),

            g.Define<SpecifiedIndent, (Length, bool, bool)>("text-indent", Dirt.Layout, s => (s.TextIndent, s.TextIndentHanging, s.TextIndentEachLine),
                (s, v) => (s.TextIndent, s.TextIndentHanging, s.TextIndentEachLine) = v,
                ParseTextIndent, (b, v) => (v.Indent.Compute(b, false, Length.Zero), v.Hanging, v.EachLine),
                (v, _) => v.Item1.ToCss() + (v.Item2 ? " hanging" : "") + (v.Item3 ? " each-line" : "")),

            g.Value("text-transform", Font, s => (s.TextTransform, s.TransformFlags), (s, v) => (s.TextTransform, s.TransformFlags) = v, ParseTextTransform, TextTransformText),
            g.Keyword("white-space-collapse", Dirt.Boxes | Dirt.Layout, s => s.WhiteSpaceCollapse, (s, v) => s.WhiteSpaceCollapse = v,
                ["collapse", "preserve", "preserve-breaks", "preserve-spaces", "break-spaces", "discard"]),
            g.Keyword("text-wrap-mode", Dirt.Layout, s => s.TextWrapMode, (s, v) => s.TextWrapMode = v, ["wrap", "nowrap"]),
            Index(g, "text-wrap-style", Dirt.Layout, s => s.TextWrapStyle, (s, v) => s.TextWrapStyle = v, ["auto", "balance", "stable", "pretty"]),
            g.Keyword("word-break", Dirt.Layout, s => s.WordBreak, (s, v) => s.WordBreak = v, ["normal", "break-all", "keep-all", "break-word", "auto-phrase", "manual"]),
            g.Keyword("overflow-wrap", Dirt.Layout, s => s.OverflowWrap, (s, v) => s.OverflowWrap = v, ["normal", "break-word", "anywhere"]),
            g.Keyword("line-break", Dirt.Layout, s => s.LineBreak, (s, v) => s.LineBreak = v, ["auto", "loose", "normal", "strict", "anywhere"]),
            g.Keyword("hyphens", Dirt.Layout, s => s.Hyphens, (s, v) => s.Hyphens = v, ["manual", "none", "auto"]),
            OptionalString(g, "hyphenate-character", s => s.HyphenString, (s, v) => s.HyphenString = v, "auto", 64),

            g.Define("tab-size", Dirt.Layout, s => s.TabSize, (s, v) => s.TabSize = v,
                (ComponentValueList v, out LengthSpec l) => LengthSpec.Parse(v, null, QuantityKinds.Length | QuantityKinds.Number | QuantityKinds.NonNegative, out l),
                (b, l) => l.Compute(b, true, Length.Zero), (v, _) => v.ToCss()),
            g.Define<SpecifiedShadow[], ShadowList>("text-shadow", Dirt.Paint, s => s.TextShadow, (s, v) => s.TextShadow = v, ParseShadows, ComputeShadows, (v, _) => ShadowText(v)),

            Flag(g, "font-kerning", Font, s => s.FontKerningNone, (s, v) => s.FontKerningNone = v, "auto", "none"),
            Synthesis(g, "font-synthesis-weight", 1),
            g.Value("font-synthesis-style", Font, s => (byte)(s.FontSynthesisOff & 10), (s, v) => s.FontSynthesisOff = (byte)((s.FontSynthesisOff & ~10) | v),
                (ComponentValueList v, out byte bits) =>
                {
                    bits = StyleParsing.IsWord(v, "none") ? (byte)2 : StyleParsing.IsWord(v, "oblique-only") ? (byte)8 : (byte)0;
                    return bits != 0 || StyleParsing.IsWord(v, "auto");
                },
                v => v == 2 ? "none" : v == 8 ? "oblique-only" : "auto"),
            Synthesis(g, "font-synthesis-small-caps", 4),
            Flag(g, "font-synthesis-position", Font, s => s.NoPositionSynthesis, (s, v) => s.NoPositionSynthesis = v, "auto", "none"),
            Flag(g, "font-optical-sizing", Font, s => s.FontOpticalSizingNone, (s, v) => s.FontOpticalSizingNone = v, "auto", "none"),
            g.Value("font-variation-settings", Font, s => s.FontVariationSettings, (s, v) => s.FontVariationSettings = v, ParseVariations, VariationsText),

            Variant(g, "font-variant-ligatures", s => s.FontVariantLigatures, (s, v) => s.FontVariantLigatures = v),
            Variant(g, "font-variant-caps", s => s.FontVariantCaps, (s, v) => s.FontVariantCaps = v),
            Variant(g, "font-variant-numeric", s => s.FontVariantNumeric, (s, v) => s.FontVariantNumeric = v),
            Variant(g, "font-variant-east-asian", s => s.FontVariantEastAsian, (s, v) => s.FontVariantEastAsian = v),
            Variant(g, "font-variant-position", s => s.FontVariantPosition, (s, v) => s.FontVariantPosition = v),
            Variant(g, "font-variant-alternates", s => s.FontVariantAlternates, (s, v) => s.FontVariantAlternates = v),
            Variant(g, "font-variant-emoji", s => s.FontVariantEmoji, (s, v) => s.FontVariantEmoji = v),
            Variant(g, "font-feature-settings", s => s.FontFeatureSettings, (s, v) => s.FontFeatureSettings = v),

            g.Value("font-size-adjust", Font, s => (s.FontSizeAdjust, s.FontSizeAdjustMetric), (s, v) => (s.FontSizeAdjust, s.FontSizeAdjustMetric) = v,
                ParseSizeAdjust,
                v => v.FontSizeAdjust == 0 ? "none"
                    : (v.FontSizeAdjustMetric == 0 ? "" : SizeAdjustMetrics[v.FontSizeAdjustMetric] + " ") + (v.FontSizeAdjust < 0 ? "from-font" : StyleParsing.Number(v.FontSizeAdjust)),
                StyleOrder.Font),
            OptionalString(g, "font-language-override", s => s.LanguageOverride, (s, v) => s.LanguageOverride = v, "normal", 4),
            g.Value("font-palette", Dirt.Paint, s => s.FontPalette, (s, v) => s.FontPalette = v,
                (ComponentValueList v, out string? p) =>
                {
                    p = null;
                    if (!StyleParsing.Single(v, out ComponentValue one) || !(StyleParsing.IsIdent(one) || (one.Kind == ComponentValueKind.Function && one.IsFunctionNamed("palette-mix"))))
                    {
                        return false;
                    }

                    p = StyleParsing.IsWord(v, "normal") ? null : one.Raw.ToString();
                    return true;
                },
                p => p ?? "normal"),

            g.Define("text-underline-offset", Dirt.Paint, s => s.TextUnderlineOffset, (s, v) => s.TextUnderlineOffset = v,
                (ComponentValueList v, out LengthSpec l) => LengthSpec.Parse(v, "auto", QuantityKinds.Length | QuantityKinds.Percentage, out l),
                (b, l) => l.Compute(b, false, Length.Auto), (v, _) => v.ToCss()),
            g.Value("text-underline-position", Dirt.Paint, s => s.TextUnderlinePosition, (s, v) => s.TextUnderlinePosition = v,
                (ComponentValueList v, out byte bits) =>
                {
                    bits = 0;
                    if (StyleParsing.IsWord(v, "auto"))
                    {
                        return true;
                    }

                    List<int>? words = StyleParsing.Words(v, ["from-font", "under", "left", "right"]);
                    foreach (int i in words ?? [])
                    {
                        bits |= (byte)(1 << i);
                    }

                    return words is not null && (bits & 3) != 3 && (bits & 12) != 12;
                },
                bits => StyleParsing.Join(bits, ["from-font", "under", "left", "right"], "auto")),
            Index(g, "text-decoration-skip-ink", Dirt.Paint, s => s.SkipInk, (s, v) => s.SkipInk = v, ["auto", "none", "all"]),

            g.Value("text-emphasis-style", Font, s => (s.EmphasisShape, s.EmphasisOpen, s.EmphasisString), (s, v) => (s.EmphasisShape, s.EmphasisOpen, s.EmphasisString) = v,
                ParseEmphasisStyle, EmphasisText),
            g.Define<SpecifiedColor, ColorValue>("text-emphasis-color", Dirt.Paint, s => s.EmphasisColor, (s, v) => s.EmphasisColor = v, StyleParsing.Color, (b, c) => StyleParsing.Compute(b, c), (v, _) => v.ToCss(), StyleOrder.Rest),
            g.Define<SpecifiedColor, ColorValue>("-webkit-text-fill-color", Dirt.Paint, s => s.FillColor, (s, v) => s.FillColor = v, StyleParsing.Color, (b, c) => StyleParsing.Compute(b, c), (v, _) => v.ToCss(), StyleOrder.Rest),
            g.Value("text-emphasis-position", Font, s => s.EmphasisPosition, (s, v) => s.EmphasisPosition = v, ParseEmphasisPosition,
                p => (p & 8) != 0 ? "auto" : ((p & 1) != 0 ? "under" : "over") + ((p & 2) != 0 ? " left" : " right")),

            Index(g, "ruby-align", Dirt.Layout, s => s.RubyAlign, (s, v) => s.RubyAlign = v, OneRender.Style.TextWords.RubyAlign),
            Index(g, "ruby-position", Dirt.Layout, s => s.RubyPosition, (s, v) => s.RubyPosition = v, OneRender.Style.TextWords.RubyPosition),
            Index(g, "ruby-overhang", Dirt.Layout, s => s.RubyOverhang, (s, v) => s.RubyOverhang = v, OneRender.Style.TextWords.RubyOverhang),
            Index(g, "ruby-merge", Dirt.Layout, s => s.RubyMerge, (s, v) => s.RubyMerge = v, OneRender.Style.TextWords.RubyMerge),

            g.Define<(bool, bool, double), int>("math-depth", Font, s => s.MathDepth, (s, v) => s.MathDepth = v, ParseMathDepth, ComputeMathDepth, (v, _) => StyleParsing.Invariant(v), StyleOrder.FontChoice),
            Flag(g, "math-style", Font, s => s.MathCompact, (s, v) => s.MathCompact = v, "normal", "compact"),

            g.Value("text-autospace", Dirt.Layout, s => s.Autospace, (s, v) => s.Autospace = v, ParseAutospace,
                v => v switch { 0 => "normal", 3 => "no-autospace", 1 => "ideograph-numeric", _ => "ideograph-alpha" }),
            Index(g, "text-spacing-trim", Dirt.Layout, s => s.SpacingTrim, (s, v) => s.SpacingTrim = v, ["normal", "space-all", "trim-start", "space-first", "trim-both", "trim-all", "auto"]),
            g.Value("hanging-punctuation", Dirt.Layout, s => s.HangPunct, (s, v) => s.HangPunct = v,
                (ComponentValueList v, out byte bits) =>
                {
                    bits = 0;
                    if (StyleParsing.IsWord(v, "none"))
                    {
                        return true;
                    }

                    List<int>? words = StyleParsing.Words(v, HangingWords);
                    foreach (int i in words ?? [])
                    {
                        bits |= (byte)(1 << i);
                    }

                    return words is not null && (bits & 12) != 12;
                },
                bits => StyleParsing.Join(bits, HangingWords, "none")),
            g.Value("text-box-edge", Dirt.Layout, s => (s.TextBoxOver, s.TextBoxUnder), (s, v) => (s.TextBoxOver, s.TextBoxUnder) = v, ParseTextBoxEdge, TextBoxEdgeText),
            g.Value("word-space-transform", Dirt.Layout, s => s.WordSpaceTransform, (s, v) => s.WordSpaceTransform = v,
                (ComponentValueList v, out byte bits) =>
                {
                    bits = 0;
                    if (StyleParsing.IsWord(v, "none"))
                    {
                        return true;
                    }

                    List<int>? words = StyleParsing.Words(v, ["space", "ideographic-space", "auto-phrase"]);
                    foreach (int i in words ?? [])
                    {
                        bits |= (byte)(1 << i);
                    }

                    return words is not null && (bits & 3) is 1 or 2;
                },
                bits => bits == 0 ? "none" : StyleParsing.Join(bits, ["space", "ideographic-space", "auto-phrase"], "none")),
        ]);
    }

    private static readonly string[] TextAlignWords = ["start", "end", "left", "right", "center", "justify", "match-parent", "justify-all"];

    private static StyleProperty Spacing(GroupAccess<TextStyle> g, string name, Func<TextStyle, Length> get, Action<TextStyle, Length> set, string normal) =>
        g.Define(name, Dirt.Layout, get, set,
            (ComponentValueList v, out LengthSpec l) => LengthSpec.Parse(v, "normal", QuantityKinds.Length | QuantityKinds.Percentage, out l),
            (b, l) => l.Compute(b, false, Length.Normal),
            (v, _) => v.Kind == LengthKind.Normal ? normal : v.ToCss());

    private static StyleProperty OptionalString(GroupAccess<TextStyle> g, string name, Func<TextStyle, string?> get, Action<TextStyle, string?> set, string keyword, int longest) =>
        g.Value(name, Font, get, set,
            (ComponentValueList v, out string? text) =>
            {
                text = null;
                if (StyleParsing.IsWord(v, keyword))
                {
                    return true;
                }

                if (!StyleParsing.Single(v, out ComponentValue p) || !StyleParsing.IsString(p))
                {
                    return false;
                }

                text = p.Token.Value;
                if (longest == 4 && text.Trim().Length is < 1 or > 4)
                {
                    return false;
                }

                text = longest == 4 ? text.Trim() : text.Length > longest ? text[..longest] : text;
                return true;
            },
            text => text is null ? keyword : StyleParsing.Quote(text));

    private static StyleProperty Synthesis(GroupAccess<TextStyle> g, string name, int bit) =>
        g.Value(name, Font, s => (s.FontSynthesisOff & bit) != 0, (s, off) => s.FontSynthesisOff = (byte)(off ? s.FontSynthesisOff | bit : s.FontSynthesisOff & ~bit),
            (ComponentValueList v, out bool off) =>
            {
                off = StyleParsing.IsWord(v, "none");
                return off || StyleParsing.IsWord(v, "auto");
            },
            off => off ? "none" : "auto");

    // The font-variant longhands and font-feature-settings keep their written list, which shaping reads.
    private static StyleProperty Variant(GroupAccess<TextStyle> g, string name, Func<TextStyle, string?> get, Action<TextStyle, string?> set) =>
        g.Value(name, Font, get, set,
            (ComponentValueList v, out string? text) =>
            {
                text = null;
                if (StyleParsing.IsWord(v, "normal"))
                {
                    return true;
                }

                if (!RecursiveAI.OneHtml.Css.TypedProperties.IsValid(name, v))
                {
                    return false;
                }

                text = v.Raw.ToString().Trim();
                return true;
            },
            text => text ?? "normal", StyleOrder.Font);

    private static ColorValue ComputeColor(StyleBuilder b, SpecifiedColor specified)
    {
        // CSS Color 4 §4.5: for `color` itself currentcolor is the inherited color, inside a function too.
        ColorValue inherited = b.IsRoot ? SystemColors.CanvasText(b.Inherited.DarkScheme, b.Environment.SystemColors) : b.Parent.Text.Color;
        ColorValue value = StyleParsing.Compute(b, specified);
        return value.IsCurrentColor ? inherited : value.IsFunctionOfCurrentColor ? value.Resolve(inherited) : value;
    }

    private static bool ParseFontFamily(ComponentValueList v, out FontFamilyList list)
    {
        list = FontFamilyList.Default;
        if (!TypedProperties.TryParseFontFamily(v, out FontFamilyValue? f) || f is null || f.Names.Count > 64)
        {
            return false;
        }

        var names = new string[f.Names.Count];
        var generic = new bool[names.Length];
        for (int i = 0; i < names.Length; i++)
        {
            (names[i], generic[i]) = (f.Names[i], f.IsGeneric[i]);
        }

        list = new FontFamilyList(names, generic);
        return true;
    }

    // --- font-size ---

    internal const double MonospaceScale = 13.0 / 16.0;
    private static readonly double[] KeywordPx = [0, 9, 10, 13, 16, 18, 24, 32, 48];
    private static readonly string[] SizeKeywords = ["xx-small", "x-small", "small", "medium", "large", "x-large", "xx-large", "xxx-large"];

    internal static bool IsMonospaceOnly(FontFamilyList f) => f.Count == 1 && f.IsGeneric(0) && f[0] == "monospace";

    // Value is null for `math`. Relative: em or a percentage, which keeps a keyword-derived size marked as one.
    private readonly record struct SpecifiedFontSize(FontSizeValue? Value, bool Relative, bool Math);

    private static bool ParseFontSize(ComponentValueList v, out SpecifiedFontSize size)
    {
        if (StyleParsing.IsWord(v, "math"))
        {
            size = new SpecifiedFontSize(null, false, false);
            return true;
        }

        size = default;
        if (!TypedProperties.TryParseFontSize(v, out FontSizeValue? fs) || fs is null)
        {
            return false;
        }

        bool math = StyleParsing.Single(v, out ComponentValue only) && only.Kind == ComponentValueKind.Function;
        bool relative = fs.Keyword is not null
            || (only.Kind == ComponentValueKind.Token && (only.Token.Kind == CssTokenKind.Percentage
                || (only.Token.Kind == CssTokenKind.Dimension && only.Raw.EndsWith("em", StringComparison.OrdinalIgnoreCase) && !only.Raw.EndsWith("rem", StringComparison.OrdinalIgnoreCase))));
        size = new SpecifiedFontSize(fs, relative, math);
        return true;
    }

    private static (double, byte, bool) ComputeFontSize(StyleBuilder b, SpecifiedFontSize size)
    {
        TextStyle parent = b.Parent.Text;
        LengthContext context = b.Lengths;
        if (size.Value is not { } fs)
        {
            return (context.FontSize * MathScale(b.Text.MathDepth - parent.MathDepth), 0, parent.FontSizeRelative);
        }

        bool mono = IsMonospaceOnly(b.Text.FontFamily);
        if (parent.FontSizeRelative && mono != IsMonospaceOnly(parent.FontFamily))
        {
            context = context with { FontSize = context.FontSize * (mono ? MonospaceScale : 1 / MonospaceScale) };
        }

        double px = fs.ResolvePx(in context, mono ? 16 * MonospaceScale : 16);
        if (double.IsNaN(px) || px < 0)
        {
            // A negative literal is invalid and leaves the inherited size; a math function is clamped.
            if (!size.Math)
            {
                return (parent.FontSize, parent.FontSizeKeyword, parent.FontSizeRelative);
            }

            px = 0;
        }

        byte keyword = fs.Keyword is null ? (byte)0 : (byte)(StyleParsing.IndexOf(fs.Keyword, SizeKeywords) + 1);
        bool relative = keyword != 0 || (size.Relative && parent.FontSizeRelative);
        return (Snap(px), keyword, relative);
    }

    // Absolute units reach a whole size only up to the rounding of the conversion factor, and huge sizes are capped.
    private static double Snap(double px)
    {
        px = Math.Clamp(px, 0, 10000);
        double snapped = Math.Round(px * 64) / 64;
        return Math.Abs(snapped - px) < 1e-9 * Math.Max(1, px) ? snapped : px;
    }

    // An inherited size follows a change between a monospace-only family and another one.
    internal static void RebaseInheritedFontSize(StyleBuilder b)
    {
        TextStyle parent = b.Parent.Text;
        bool mono = IsMonospaceOnly(b.Text.FontFamily);
        if (!parent.FontSizeRelative || mono == IsMonospaceOnly(parent.FontFamily))
        {
            return;
        }

        byte keyword = parent.FontSizeKeyword;
        b.WriteText().FontSize = keyword != 0 ? KeywordPx[keyword] * (mono ? MonospaceScale : 1) : parent.FontSize * (mono ? MonospaceScale : 1 / MonospaceScale);
    }

    // MathML Core section 3.2.3: 71% for each level when the font has no MATH table.
    private static double MathScale(int delta) => Math.Pow(0.71, Math.Clamp(delta, -400, 400));

    private static bool ParseMathDepth(ComponentValueList v, out (bool AutoAdd, bool Add, double Number) depth)
    {
        depth = default;
        if (StyleParsing.IsWord(v, "auto-add"))
        {
            depth.AutoAdd = true;
            return true;
        }

        bool add = StyleParsing.Single(v, out ComponentValue f) && f.Kind == ComponentValueKind.Function && f.IsFunctionNamed("add");
        if (!CssQuantity.TryParse(add ? f.Children : v, QuantityKinds.Number | QuantityKinds.IntegerOnly, out CssQuantity q))
        {
            return false;
        }

        double n = q.Resolve(LengthContext.Default);
        depth = (false, add, double.IsNaN(n) ? 0 : Math.Round(n));
        return true;
    }

    private static int ComputeMathDepth(StyleBuilder b, (bool AutoAdd, bool Add, double Number) depth)
    {
        const int Limit = 1 << 20;
        TextStyle parent = b.Parent.Text;
        double n = depth.AutoAdd ? parent.MathDepth + (parent.MathCompact ? 1 : 0) : depth.Add ? parent.MathDepth + depth.Number : depth.Number;
        return (int)Math.Clamp(n, -Limit, Limit);
    }

    // --- other text values ---

    private static bool ParseFontStyle(ComponentValueList v, out (FontStyleKind, double) style)
    {
        style = (FontStyleKind.Normal, 14);
        if (!TypedProperties.TryParseFontStyle(v, out FontStyleValue s))
        {
            return false;
        }

        if (s.Keyword == "italic")
        {
            style.Item1 = FontStyleKind.Italic;
        }
        else if (s.Keyword == "oblique")
        {
            style = (s.AngleWritten && s.ObliqueAngleDegrees == 0 ? FontStyleKind.Normal : FontStyleKind.Oblique, s.ObliqueAngleDegrees);
        }

        return true;
    }

    private static bool ParseFontStretch(ComponentValueList v, out double percent)
    {
        percent = 100;
        if (StyleParsing.Single(v, out ComponentValue p) && StyleParsing.IsIdent(p))
        {
            int k = StyleParsing.Word(p, StretchWords);
            percent = k < 0 ? 100 : StretchPercents[k];
            return k >= 0;
        }

        if (!CssQuantity.TryParse(v, QuantityKinds.Percentage | QuantityKinds.NonNegative, out CssQuantity q))
        {
            return false;
        }

        double n = q.Calc is not null ? q.Calc.Resolve(LengthContext.Default, 100) : q.Value;
        percent = double.IsNaN(n) ? 100 : Math.Max(0, n);
        return true;
    }

    private static bool ParseTextAlign(ComponentValueList v, out (TextAlignKind, bool) align)
    {
        align = default;
        int k = StyleParsing.Word(v, TextAlignWords);
        if (k >= 0)
        {
            align = ((TextAlignKind)k, false);
            return true;
        }

        k = StyleParsing.Word(v, ["-webkit-center", "-webkit-left", "-webkit-right"]);
        align = (k == 0 ? TextAlignKind.Center : k == 1 ? TextAlignKind.Left : TextAlignKind.Right, true);
        return k >= 0;
    }

    private readonly record struct SpecifiedIndent(LengthSpec Indent, bool Hanging, bool EachLine);

    private static bool ParseTextIndent(ComponentValueList v, out SpecifiedIndent indent)
    {
        indent = default;
        LengthSpec? length = null;
        bool hanging = false, eachLine = false;
        foreach (ComponentValue p in StyleParsing.Parts(v))
        {
            int k = StyleParsing.Word(p, ["hanging", "each-line"]);
            if (k == 0 && !hanging)
            {
                hanging = true;
            }
            else if (k == 1 && !eachLine)
            {
                eachLine = true;
            }
            else if (length is null && LengthSpec.Parse(StyleParsing.ListOf(p), null, QuantityKinds.Length | QuantityKinds.Percentage, out LengthSpec l))
            {
                length = l;
            }
            else
            {
                return false;
            }
        }

        indent = new SpecifiedIndent(length.GetValueOrDefault(), hanging, eachLine);
        return length is not null;
    }

    private static bool ParseTextTransform(ComponentValueList v, out (TextTransformKind, byte) transform)
    {
        transform = default;
        if (StyleParsing.IsWord(v, "none"))
        {
            return true;
        }

        List<int>? words = StyleParsing.Words(v, ["capitalize", "uppercase", "lowercase", "full-width", "full-size-kana"]);
        if (words is null)
        {
            return false;
        }

        int kind = 0, cases = 0, flags = 0;
        foreach (int i in words)
        {
            if (i < 3)
            {
                kind = i + 1;
                cases++;
            }
            else
            {
                flags |= 1 << (i - 3);
            }
        }

        transform = ((TextTransformKind)kind, (byte)flags);
        return cases <= 1;
    }

    private static string TextTransformText((TextTransformKind Kind, byte Flags) v)
    {
        string kind = v.Kind switch { TextTransformKind.Capitalize => "capitalize", TextTransformKind.Uppercase => "uppercase", TextTransformKind.Lowercase => "lowercase", _ => "" };
        string rest = StyleParsing.Join(v.Flags, ["full-width", "full-size-kana"], "");
        return kind.Length == 0 ? (rest.Length == 0 ? "none" : rest) : rest.Length == 0 ? kind : kind + " " + rest;
    }

    private readonly record struct SpecifiedShadow(SpecifiedColor? Color, CssQuantity X, CssQuantity Y, CssQuantity Blur);

    private static bool ParseShadows(ComponentValueList v, out SpecifiedShadow[] shadows)
    {
        shadows = [];
        if (StyleParsing.IsWord(v, "none"))
        {
            return true;
        }

        var list = new List<SpecifiedShadow>();
        var parts = new List<ComponentValue>(4);
        List<ComponentValue> all = StyleParsing.Parts(v);
        for (int i = 0; i <= all.Count; i++)
        {
            if (i < all.Count && !(all[i].Kind == ComponentValueKind.Token && all[i].Token.Kind == CssTokenKind.Comma))
            {
                parts.Add(all[i]);
                continue;
            }

            SpecifiedColor? color = null;
            var lengths = new List<CssQuantity>(3);
            foreach (ComponentValue p in parts)
            {
                ComponentValueList one = StyleParsing.ListOf(p);
                if (color is null && StyleParsing.Color(one, out SpecifiedColor c))
                {
                    color = c;
                }
                else if (lengths.Count < 3 && CssQuantity.TryParse(one, QuantityKinds.Length, out CssQuantity q))
                {
                    lengths.Add(q);
                }
                else
                {
                    return false;
                }
            }

            if (lengths.Count < 2 || (lengths.Count == 3 && lengths[2].Calc is null && lengths[2].Value < 0))
            {
                return false;
            }

            list.Add(new SpecifiedShadow(color, lengths[0], lengths[1], lengths.Count == 3 ? lengths[2] : default));
            parts.Clear();
        }

        shadows = [.. list];
        return true;
    }

    private static ShadowList ComputeShadows(StyleBuilder b, SpecifiedShadow[] shadows)
    {
        if (shadows.Length == 0)
        {
            return ShadowList.None;
        }

        LengthContext context = b.Lengths;
        var items = new ShadowSpec[shadows.Length];
        for (int i = 0; i < items.Length; i++)
        {
            SpecifiedShadow s = shadows[i];
            ColorValue color = s.Color is { } c ? StyleParsing.Compute(b, c) : ColorValue.CurrentColor;
            items[i] = new ShadowSpec(color, s.X.Resolve(in context), s.Y.Resolve(in context), Math.Max(0, s.Blur.Resolve(in context)), 0, false);
        }

        return new ShadowList(items);
    }

    private static string ShadowText(ShadowList list) =>
        list.Items.Length == 0 ? "none" : string.Join(", ", Array.ConvertAll(list.Items, s =>
            s.Color.ToCss() + " " + StyleParsing.Px(s.OffsetX) + " " + StyleParsing.Px(s.OffsetY) + " " + StyleParsing.Px(s.Blur)));

    private static bool ParseVariations(ComponentValueList v, out FontVariationSettings? settings)
    {
        settings = null;
        if (StyleParsing.IsWord(v, "normal"))
        {
            return true;
        }

        var tags = new List<string>();
        var values = new List<float>();
        List<ComponentValue> parts = StyleParsing.Parts(v);
        for (int i = 0; i < parts.Count; i += 3)
        {
            if (i + 1 >= parts.Count || !StyleParsing.IsString(parts[i]) || !StyleParsing.Number(StyleParsing.ListOf(parts[i + 1]), out double n)
                || (i + 2 < parts.Count && !(parts[i + 2].Kind == ComponentValueKind.Token && parts[i + 2].Token.Kind == CssTokenKind.Comma)) || i + 3 == parts.Count)
            {
                return false;
            }

            string tag = parts[i].Token.Value;
            if (tag.Length != 4 || !tag.AsSpan().ContainsAnyExceptInRange(' ', '~') == false || !float.IsFinite((float)n) || tags.Count == OneRender.Text.FontVariationSettings.MaxEntries)
            {
                return false;
            }

            tags.Add(tag);
            values.Add((float)n);
        }

        settings = new FontVariationSettings([.. tags], [.. values]);
        return tags.Count > 0;
    }

    private static string VariationsText(FontVariationSettings? settings) =>
        settings is null ? "normal" : settings.ToString()!;

    private static bool ParseSizeAdjust(ComponentValueList v, out (double, byte) adjust)
    {
        adjust = default;
        List<ComponentValue> parts = StyleParsing.Parts(v);
        if (parts.Count is < 1 or > 2)
        {
            return false;
        }

        int metric = parts.Count == 2 ? StyleParsing.Word(parts[0], SizeAdjustMetrics) : 0;
        if (metric < 0)
        {
            return false;
        }

        ComponentValue last = parts[^1];
        if (StyleParsing.IsIdent(last))
        {
            if (parts.Count == 1 && StyleParsing.Word(last, ["none"]) == 0)
            {
                return true;
            }

            adjust = (-1, (byte)metric);
            return StyleParsing.Word(last, ["from-font"]) == 0;
        }

        if (!CssQuantity.TryParse(StyleParsing.ListOf(last), QuantityKinds.Number | QuantityKinds.NonNegative, out CssQuantity q))
        {
            return false;
        }

        double n = q.Resolve(LengthContext.Default);
        adjust = (double.IsNaN(n) ? 0 : Math.Max(0, n), (byte)metric);
        return true;
    }

    private static bool ParseEmphasisStyle(ComponentValueList v, out (byte, bool, string?) style)
    {
        style = default;
        List<ComponentValue> parts = StyleParsing.Parts(v);
        if (parts.Count is < 1 or > 2)
        {
            return false;
        }

        if (parts.Count == 1 && StyleParsing.IsString(parts[0]))
        {
            string text = parts[0].Token.Value;
            style = text.Length == 0 ? default : ((byte)6, false, text);
            return true;
        }

        if (StyleParsing.IsWord(v, "none"))
        {
            return true;
        }

        int shape = -1, fill = -1;
        foreach (ComponentValue p in parts)
        {
            int f = StyleParsing.Word(p, ["filled", "open"]);
            int s = StyleParsing.Word(p, EmphasisShapes);
            if (f >= 0 && fill < 0)
            {
                fill = f;
            }
            else if (s >= 0 && shape < 0)
            {
                shape = s;
            }
            else
            {
                return false;
            }
        }

        style = ((byte)(shape < 0 ? 7 : shape + 1), fill == 1, null);
        return true;
    }

    private static string EmphasisText((byte Shape, bool Open, string? Text) v)
    {
        if (v.Shape == 0)
        {
            return "none";
        }

        if (v.Shape == 6)
        {
            return StyleParsing.Quote(v.Text ?? "");
        }

        string fill = v.Open ? "open" : "filled";
        return v.Shape == 7 ? fill : fill + " " + EmphasisShapes[v.Shape - 1];
    }

    private static bool ParseEmphasisPosition(ComponentValueList v, out byte position)
    {
        position = 0;
        if (StyleParsing.IsWord(v, "auto"))
        {
            position = 8;
            return true;
        }

        List<int>? words = StyleParsing.Words(v, ["over", "under", "right", "left"]);
        if (words is null || words.Count > 2 || (words.Count == 2 && (words[0] < 2) == (words[1] < 2)) || (words.Count == 1 && words[0] >= 2))
        {
            return false;
        }

        foreach (int i in words)
        {
            position |= (byte)(i switch { 1 => 1, 2 => 4, 3 => 6, _ => 0 });
        }

        return true;
    }

    private static bool ParseAutospace(ComponentValueList v, out byte off)
    {
        off = 0;
        if (StyleParsing.IsWord(v, "normal") || StyleParsing.IsWord(v, "auto"))
        {
            return true;
        }

        if (StyleParsing.IsWord(v, "no-autospace"))
        {
            off = 3;
            return true;
        }

        List<int>? words = StyleParsing.Words(v, ["ideograph-alpha", "ideograph-numeric", "punctuation", "insert", "replace"]);
        if (words is null)
        {
            return false;
        }

        int on = 0;
        bool any = false;
        foreach (int i in words)
        {
            on |= i < 2 ? 1 << i : 0;
            any |= i < 3;
        }

        off = (byte)(any ? 3 & ~on : 0);
        return true;
    }

    private static bool ParseTextBoxEdge(ComponentValueList v, out (byte, byte) edge)
    {
        edge = default;
        if (StyleParsing.IsWord(v, "auto"))
        {
            return true;
        }

        List<ComponentValue> parts = StyleParsing.Parts(v);
        int over = parts.Count is 1 or 2 ? StyleParsing.Word(parts[0], TextBoxOverWords) : -1;
        if (over <= 0)
        {
            return false;
        }

        int under = parts.Count == 2 ? StyleParsing.Word(parts[1], TextBoxUnderWords) : over switch { 1 => 1, 2 or 3 => 2, 4 => 3, _ => 4 };
        edge = ((byte)over, (byte)under);
        return under > 0;
    }

    private static string TextBoxEdgeText((byte Over, byte Under) v)
    {
        if (v.Over == 0)
        {
            return "auto";
        }

        int implied = v.Over switch { 1 => 1, 2 or 3 => 2, 4 => 3, _ => 4 };
        return v.Under == implied ? TextBoxOverWords[v.Over] : TextBoxOverWords[v.Over] + " " + TextBoxUnderWords[v.Under];
    }
}

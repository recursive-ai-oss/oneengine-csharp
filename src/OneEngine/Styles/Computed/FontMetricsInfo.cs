namespace OneRender.Text;

// The metrics of the first available font of a style, for the computed units that depend on them.
internal delegate FontMetricsInfo FontMetricsSource(in OneRender.Style.ComputedValues style);

/// <summary>
/// The measurements line layout needs from a face at one size, in CSS pixels. Vertical values are distances from the alphabetic
/// baseline, positive in the direction named. Computed from the font's own tables, or from the <c>@font-face</c> override
/// descriptors when the rule gave them.
/// </summary>
/// <remarks>
/// <see cref="Ascent"/>, <see cref="Descent"/> and <see cref="LineGap"/> come from the horizontal header, or from the OS/2
/// typographic metrics when the font sets USE_TYPO_METRICS or has no horizontal header values, or from the Windows metrics as
/// the last resort (CSS Inline 3, "Metrics from the font"). They are not rounded: a layout that wants whole pixels rounds them.
/// </remarks>
public readonly struct FontMetricsInfo
{
    // Upright and mixed orientation in vertical lines is built but not yet on: it loses css-writing-modes tests (see the notes in the repo history).
    internal const bool VerticalOrientation = true;

    internal FontMetricsInfo(float size, float ascent, float descent, float lineGap, float xHeight, float capHeight, float underlinePosition, float underlineThickness, float strikeoutPosition, float strikeoutThickness, float zeroAdvance, float ideographicAdvance, float verticalZeroAdvance = 0, float verticalIdeographicAdvance = 0)
    {
        VerticalZeroAdvance = verticalZeroAdvance;
        VerticalIdeographicAdvance = verticalIdeographicAdvance;
        Size = size;
        Ascent = ascent;
        Descent = descent;
        LineGap = lineGap;
        XHeight = xHeight;
        CapHeight = capHeight;
        UnderlinePosition = underlinePosition;
        UnderlineThickness = underlineThickness;
        StrikeoutPosition = strikeoutPosition;
        StrikeoutThickness = strikeoutThickness;
        ZeroAdvance = zeroAdvance;
        IdeographicAdvance = ideographicAdvance;
    }

    // Whether the face has the zero and the water ideograph at all: an advance of 0 is a measure, a missing glyph is not (CSS Values 4 section 6.1.1).
    internal bool ZeroMeasured { get; init; }

    internal bool IdeographMeasured { get; init; }

    // These metrics with the zero's advances from one face and the ideograph's from another: each is measured in the face that draws it.
    internal FontMetricsInfo WithAdvances(in FontMetricsInfo zero, in FontMetricsInfo ideograph) => new(
        Size, Ascent, Descent, LineGap, XHeight, CapHeight, UnderlinePosition, UnderlineThickness, StrikeoutPosition, StrikeoutThickness,
        zero.ZeroAdvance, ideograph.IdeographicAdvance, zero.VerticalZeroAdvance, ideograph.VerticalIdeographicAdvance)
    {
        ZeroMeasured = zero.ZeroMeasured,
        IdeographMeasured = ideograph.IdeographMeasured,
    };

    /// <summary>The font size the values are scaled to.</summary>
    public float Size { get; }

    /// <summary>The distance from the baseline up to the top of the face's line box. Positive.</summary>
    public float Ascent { get; }

    /// <summary>The distance from the baseline down to the bottom of the face's line box. Positive.</summary>
    public float Descent { get; }

    /// <summary>The extra space the font asks for between lines (<c>line-height: normal</c> adds it). Not negative.</summary>
    public float LineGap { get; }

    /// <summary>The height of a lower-case x above the baseline. Measured from the glyph when the font does not say.</summary>
    public float XHeight { get; }

    /// <summary>The height of a capital H above the baseline. Measured from the glyph when the font does not say.</summary>
    public float CapHeight { get; }

    /// <summary>The distance from the baseline down to the center of the underline. Positive below the baseline.</summary>
    public float UnderlinePosition { get; }

    /// <summary>The thickness of the underline.</summary>
    public float UnderlineThickness { get; }

    /// <summary>The distance from the baseline up to the center of the strikethrough. Positive above the baseline.</summary>
    public float StrikeoutPosition { get; }

    /// <summary>The thickness of the strikethrough.</summary>
    public float StrikeoutThickness { get; }

    /// <summary>The advance of the digit zero, the <c>ch</c> unit. 0 when the face has no zero glyph.</summary>
    public float ZeroAdvance { get; }

    /// <summary>The advance of the water ideograph U+6C34, the <c>ic</c> unit. 0 when the face has no such glyph.</summary>
    public float IdeographicAdvance { get; }

    /// <summary>The distance the digit zero takes along a vertical line when it stands upright (its vertical advance; ascent plus descent for a face without vertical metrics): the <c>ch</c> unit of upright vertical text.</summary>
    public float VerticalZeroAdvance { get; }

    /// <summary>The vertical advance of U+6C34: the <c>ic</c> unit in vertical text, where ideographs stand upright.</summary>
    public float VerticalIdeographicAdvance { get; }

    /// <summary>Ascent plus descent plus line gap: the content height <c>line-height: normal</c> uses.</summary>
    public float NormalLineHeight => Ascent + Descent + LineGap;

    /// <summary>The measurement for a <c>font-size-adjust</c> metric.</summary>
    /// <param name="metric">Which measurement.</param>
    /// <returns>The value in pixels at <see cref="Size"/>; 0 when the face lacks it.</returns>
    public float Measure(FontSizeAdjustMetric metric) => metric switch
    {
        FontSizeAdjustMetric.CapHeight => CapHeight,
        FontSizeAdjustMetric.ChWidth => ZeroAdvance,
        FontSizeAdjustMetric.IcWidth => IdeographicAdvance,
        _ => XHeight,
    };

    /// <summary>
    /// The size to use for <c>font-size-adjust: &lt;metric&gt; &lt;adjust&gt;</c>: the specified size times the adjust value divided by the
    /// face's aspect value (its measurement divided by its size). Returns <paramref name="size"/> when the face has no such measurement.
    /// </summary>
    /// <param name="metric">The metric named by the property.</param>
    /// <param name="adjust">The number from the property (for example 0.5).</param>
    /// <param name="size">The specified font size.</param>
    /// <returns>The adjusted size in pixels.</returns>
    public float AdjustedSize(FontSizeAdjustMetric metric, float adjust, float size)
    {
        float m = Measure(metric);
        if (!(m > 0) || !(Size > 0) || !(adjust > 0))
        {
            return size;
        }

        return size * adjust / (m / Size);
    }
}

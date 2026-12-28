namespace OneRender.Text;

/// <summary>Which font measurement <c>font-size-adjust</c> compares (CSS Fonts 5, <c>font-size-adjust</c>).</summary>
public enum FontSizeAdjustMetric : byte
{
    /// <summary>The x-height (<c>ex-height</c>, the default metric).</summary>
    ExHeight,

    /// <summary>The cap height.</summary>
    CapHeight,

    /// <summary>The advance of the digit zero (<c>ch-width</c>).</summary>
    ChWidth,

    /// <summary>The advance of the water ideograph U+6C34 (<c>ic-width</c>).</summary>
    IcWidth,
}

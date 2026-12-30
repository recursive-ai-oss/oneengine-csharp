using System;

namespace RecursiveAI.OneHtml.Css;

/// <summary>What one font gives the units that are of a font (CSS Values 4 section 6.1.1), each as a fraction of the font size.</summary>
internal readonly record struct CascadeFontRatios(double Ex, double Ch, double Cap, double Ic, double NormalLine);

/// <summary>
/// The fonts of a host that lays the document out. Computed values the cascade answers by itself (an element with no box, a container query) then
/// measure the fonts layout does; without one they take the fallbacks the specification gives for a font that cannot be measured.
/// </summary>
internal abstract class CascadeFontMetrics
{
    /// <summary>The ratios of the font <paramref name="style"/> names at <paramref name="sizePx"/>; null is the initial font. Safe from any thread.</summary>
    public abstract CascadeFontRatios Measure(ComputedStyle? style, double sizePx);

    /// <summary>True once a length in a unit of a font (<c>ex</c>, <c>ch</c>, <c>cap</c>, <c>ic</c>, <c>lh</c>) has been resolved: only then can a computed value depend on what was measured.</summary>
    public bool Used { get; set; }

    /// <summary>
    /// Called when faces have come or gone. True when a font measured before now measures otherwise and a unit of a font has been resolved, so
    /// that computed values made so far may be out of date; the caller then computes them again.
    /// </summary>
    public abstract bool TakeStale();

    internal LengthContext Apply(in LengthContext context, ComputedStyle? style, double sizePx)
    {
        CascadeFontRatios r = Measure(style, sizePx);
        return context with { ExRatio = r.Ex, ChRatio = r.Ch, CapRatio = r.Cap, IcRatio = r.Ic, FontUse = this };
    }
}

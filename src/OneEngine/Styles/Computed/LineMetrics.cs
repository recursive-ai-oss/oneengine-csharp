using OneRender.Text;

namespace OneRender.Style;

internal static class LineMetrics
{
    /// <summary>The ascent, descent and line gap of a face as the line box uses them: whole device pixels.</summary>
    internal static void RoundMetrics(FontMetricsInfo m, double dpr, out double a, out double d, out double gap)
    {
        // The reference browser works with whole-pixel ascent, descent and line gap; matching it keeps line boxes on its pixel grid
        // (evidence: the inline lab differential). Its pixels are device pixels: it lays out at the scaled font size, so at a ratio of 1.5
        // the ascent of a 14px font is rounded as a 21px one and is a multiple of 1/1.5 px.
        double da = Math.Round(m.Ascent * dpr, MidpointRounding.AwayFromZero);
        double dd = Math.Round(m.Descent * dpr, MidpointRounding.AwayFromZero);
        if (dpr != 1 && dd < m.Descent * dpr && da >= 1)
        {
            // Measured against Chrome 156 (testdata/raster/chrome-line-metrics.tsv): off a ratio of exactly 1, a descent that rounded
            // down takes the pixel from the ascent, so the content area keeps its height and the baseline sits one pixel higher.
            da--;
            dd++;
        }

        a = da / dpr;
        d = dd / dpr;
        gap = Math.Round(m.LineGap * dpr, MidpointRounding.AwayFromZero) / dpr;
    }
}

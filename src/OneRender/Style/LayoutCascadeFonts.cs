using System.Collections.Generic;
using OneRender.Layout;
using OneRender.Text;
using RecursiveAI.OneHtml.Css;

namespace OneRender.Style;

// The fonts layout measures, for the computed values the cascade answers by itself.
internal sealed class LayoutCascadeFonts(IFontProvider fonts, double devicePixelRatio) : CascadeFontMetrics
{
    private const int MaxKept = 256;

    private readonly Dictionary<(FontFamilyValue? Family, double Weight, string Style, bool Upright, double Size), CascadeFontRatios> _kept = [];
    private int _version;

    public override CascadeFontRatios Measure(ComputedStyle? style, double sizePx)
    {
        double size = sizePx > 0 && double.IsFinite(sizePx) ? sizePx : 16;
        FontFamilyValue? family = style?.FontFamily;
        double weight = style?.FontWeight ?? 400;
        FontStyleValue slant = style?.FontStyle ?? new FontStyleValue("normal", 0);
        bool upright = style is not null && style.GetComputedValue("writing-mode") is "vertical-rl" or "vertical-lr"
            && style.GetComputedValue("text-orientation") == "upright";
        var key = (family, weight, slant.Keyword, upright, size);

        // One provider serves a page, and the cascade may be read from several threads.
        lock (_kept)
        {
            // A face that has loaded since changes what a family list measures.
            if (_version != fonts.Catalog.Version)
            {
                _kept.Clear();
                _version = fonts.Catalog.Version;
            }

            if (_kept.TryGetValue(key, out CascadeFontRatios known))
            {
                return known;
            }

            ComputedValues v = ComputedValues.Initial;
            if (family is { Names.Count: > 0 })
            {
                var names = new string[family.Names.Count];
                var generic = new bool[names.Length];
                for (int i = 0; i < names.Length; i++)
                {
                    (names[i], generic[i]) = (family.Names[i], family.IsGeneric[i]);
                }

                v.FontFamily = new FontFamilyList(names, generic);
            }

            v.FontSize = size;
            v.FontWeight = weight;
            v.FontStyle = slant.Keyword switch { "italic" => FontStyleKind.Italic, "oblique" => FontStyleKind.Oblique, _ => FontStyleKind.Normal };
            FontMetricsInfo m = fonts.GetMetrics(in v);
            float zero = upright ? m.VerticalZeroAdvance : m.ZeroAdvance;
            float ideograph = upright ? m.VerticalIdeographicAdvance : m.IdeographicAdvance;
            LineMetrics.RoundMetrics(m, devicePixelRatio, out double ascent, out double descent, out double gap);
            LengthContext fallback = LengthContext.Default;
            var made = new CascadeFontRatios(
                m.XHeight > 0 ? m.XHeight / size : fallback.ExRatio,
                zero > 0 || m.ZeroMeasured ? zero / size : upright ? 1 : fallback.ChRatio,
                m.CapHeight > 0 ? m.CapHeight / size : fallback.CapRatio,
                ideograph > 0 || m.IdeographMeasured ? ideograph / size : fallback.IcRatio,
                ascent + descent + gap > 0 ? (ascent + descent + gap) / size : 1.2);
            if (_kept.Count >= MaxKept)
            {
                _kept.Clear();
            }

            _kept[key] = made;
            return made;
        }
    }
}

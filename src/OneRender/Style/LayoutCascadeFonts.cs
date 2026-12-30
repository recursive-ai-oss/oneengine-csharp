using System.Collections.Generic;
using OneRender.Layout;
using OneRender.Text;
using RecursiveAI.OneHtml.Css;

namespace OneRender.Style;

// The fonts layout measures, for the computed values the cascade answers by itself.
internal sealed class LayoutCascadeFonts(IFontProvider fonts, double devicePixelRatio, IFontResourceResolver? files) : CascadeFontMetrics
{
    private const int MaxKept = 1024;

    private readonly Dictionary<Key, (CascadeFontRatios Ratios, int Version)> _kept = [];

    // A font measured before has since measured otherwise.
    private bool _moved;

    private readonly record struct Key(FontFamilyValue? Family, double Weight, string Style, bool Upright, double Size);

    public override CascadeFontRatios Measure(ComputedStyle? style, double sizePx)
    {
        double size = sizePx > 0 && double.IsFinite(sizePx) ? sizePx : 16;
        bool upright = style is not null && style.GetComputedValue("writing-mode") is "vertical-rl" or "vertical-lr"
            && style.GetComputedValue("text-orientation") == "upright";
        var key = new Key(style?.FontFamily, style?.FontWeight ?? 400, style?.FontStyle.Keyword ?? "normal", upright, size);

        // One provider serves a page, and the cascade may be read from several threads.
        lock (_kept)
        {
            // A face that has loaded since changes what a family list measures.
            return _kept.TryGetValue(key, out var known) && known.Version == fonts.Catalog.Version ? known.Ratios : Keep(key);
        }
    }

    public override bool TakeStale()
    {
        lock (_kept)
        {
            // No computed value holds a unit of a font: nothing to compare.
            if (!Used)
            {
                _kept.Clear();
                _moved = false;
                return false;
            }

            foreach (Key key in new List<Key>(_kept.Keys))
            {
                if (_kept[key].Version != fonts.Catalog.Version)
                {
                    Keep(key);
                }
            }

            if (!_moved)
            {
                return false;
            }

            _kept.Clear();
            _moved = false;
            Used = false;
            return true;
        }
    }

    private CascadeFontRatios Keep(in Key key)
    {
        CascadeFontRatios made;
        FontCatalog catalog = fonts.Catalog;
        IFontResourceResolver? saved = catalog.Resolver;
        if (files is not null)
        {
            catalog.ScopeResolver(files);
        }

        try
        {
            made = Read(in key);
        }
        finally
        {
            catalog.ScopeResolver(saved);
        }

        if (_kept.TryGetValue(key, out var before))
        {
            _moved |= before.Ratios != made;
        }
        else if (_kept.Count >= MaxKept)
        {
            // What is dropped can no longer be compared.
            _kept.Clear();
            _moved = true;
        }

        _kept[key] = (made, catalog.Version);
        return made;
    }

    private CascadeFontRatios Read(in Key key)
    {
        (FontFamilyValue? family, double weight, string slant, bool upright, double size) = key;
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
        v.FontStyle = slant switch { "italic" => FontStyleKind.Italic, "oblique" => FontStyleKind.Oblique, _ => FontStyleKind.Normal };
        FontMetricsInfo m = fonts.GetMetrics(in v);
        float zero = upright ? m.VerticalZeroAdvance : m.ZeroAdvance;
        float ideograph = upright ? m.VerticalIdeographicAdvance : m.IdeographicAdvance;
        LineMetrics.RoundMetrics(m, devicePixelRatio, out double ascent, out double descent, out double gap);
        LengthContext fallback = LengthContext.Default;
        return new CascadeFontRatios(
            m.XHeight > 0 ? m.XHeight / size : fallback.ExRatio,
            zero > 0 || m.ZeroMeasured ? zero / size : upright ? 1 : fallback.ChRatio,
            m.CapHeight > 0 ? m.CapHeight / size : fallback.CapRatio,
            ideograph > 0 || m.IdeographMeasured ? ideograph / size : fallback.IcRatio,
            ascent + descent + gap > 0 ? (ascent + descent + gap) / size : 1.2);
    }
}

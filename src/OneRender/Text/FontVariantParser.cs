using OneFont;

namespace OneRender.Text;

// The feature list the shaper takes, from the font-variant-* and font-feature-settings values.
internal static class FontVariantParser
{
    public static FontFeatureSettings Build(string? kerning, string? ligatures, string? caps, string? numeric, string? eastAsian, string? position, string? featureSettings)
    {
        var features = new List<FeatureTag>();
        KerningMode mode = KerningMode.Normal;
        if (!string.IsNullOrWhiteSpace(kerning) && kerning.Trim().Equals("none", StringComparison.OrdinalIgnoreCase))
        {
            mode = KerningMode.None;
        }

        FontVariantSyntax.Variant(ligatures, features, FontVariantSyntax.LigatureMap);
        FontVariantSyntax.Variant(caps, features, FontVariantSyntax.CapsMap);
        FontVariantSyntax.Variant(numeric, features, FontVariantSyntax.NumericMap);
        FontVariantSyntax.Variant(eastAsian, features, FontVariantSyntax.EastAsianMap);
        FontVariantSyntax.Variant(position, features, FontVariantSyntax.PositionMap);
        FontVariantSyntax.FeatureSettingsList(featureSettings, features);
        if (features.Count == 0 && mode == KerningMode.Normal)
        {
            return FontFeatureSettings.Default;
        }

        return new FontFeatureSettings(Features(features), mode);
    }

    /// <summary>Whether the written value of one feature property (a <see cref="Style.FontFeatureSet"/> kind) is valid.</summary>
    public static FontFeature[]? ParseSettings(string text)
    {
        var list = new List<FeatureTag>();
        return FontVariantSyntax.FeatureSettingsList(text, list) ? Features(list) : null;
    }

    private static FontFeature[] Features(List<FeatureTag> tags)
    {
        var features = new FontFeature[tags.Count];
        for (int i = 0; i < features.Length; i++)
        {
            features[i] = new FontFeature(tags[i].Tag, tags[i].Value);
        }

        return features;
    }
}

using OneRender.Style;

namespace OneRender.Text;

// The feature list the shaper takes, from the written font-variant-* and font-feature-settings values.
internal static class FontFeatureSetResolve
{
    /// <summary>The settings the shaper takes, with kerning as <c>font-kerning</c> chose it and the optional ligatures off when letters are spaced.</summary>
    public static FontFeatureSettings Resolve(this FontFeatureSet set, bool kerningNone, bool spaced = false, FontFeatureValues? values = null, ReadOnlySpan<string> families = default)
    {
        FontFeatureSettings plain = ResolveFeatures(set, kerningNone, spaced, values, families);
        return set.Get(FontFeatureSet.Emoji) is { } emoji ? plain.WithEmoji(EmojiCode(emoji)) : plain;
    }

    // font-variant-emoji (CSS Fonts 4 section 6.7) picks which face draws a character, not an OpenType feature: it travels with the features so
    // that requests, resolved font lists and shaped runs that differ in it stay apart.
    private static byte EmojiCode(string written) => written.Equals("text", StringComparison.OrdinalIgnoreCase) ? FontFeatureSettings.EmojiText : written.Equals("emoji", StringComparison.OrdinalIgnoreCase) ? FontFeatureSettings.EmojiEmoji : FontFeatureSettings.EmojiUnicode;

    private static FontFeatureSettings ResolveFeatures(FontFeatureSet set, bool kerningNone, bool spaced, FontFeatureValues? values, ReadOnlySpan<string> families)
    {
        string? settings = set.Get(FontFeatureSet.Settings);
        if (set.Get(FontFeatureSet.Alternates) is { } alternates)
        {
            // font-variant-alternates sits below font-feature-settings: the settings come last and win.
            string alt = FontFeatureValues.ToSettings(alternates, values, families);
            settings = alt.Length == 0 ? settings : settings is null ? alt : alt + ", " + settings;
            string? ligs = SpacedLigatures(set.Get(FontFeatureSet.Ligatures), spaced);
            return FontFeatureSettings.FromCss(kerningNone ? "none" : null, ligs, set.Get(FontFeatureSet.Caps), set.Get(FontFeatureSet.Numeric), set.Get(FontFeatureSet.EastAsian), set.Get(FontFeatureSet.Position), settings);
        }

        if (!kerningNone && !spaced)
        {
            return (FontFeatureSettings)(set.Resolved ??= FontFeatureSettings.FromCss(null, set.Get(FontFeatureSet.Ligatures), set.Get(FontFeatureSet.Caps), set.Get(FontFeatureSet.Numeric), set.Get(FontFeatureSet.EastAsian), set.Get(FontFeatureSet.Position), set.Get(FontFeatureSet.Settings)));
        }

        string? ligatures = SpacedLigatures(set.Get(FontFeatureSet.Ligatures), spaced);
        return FontFeatureSettings.FromCss(kerningNone ? "none" : null, ligatures, set.Get(FontFeatureSet.Caps), set.Get(FontFeatureSet.Numeric), set.Get(FontFeatureSet.EastAsian), set.Get(FontFeatureSet.Position), set.Get(FontFeatureSet.Settings));
    }

    // CSS Text 3 §7.2 and the feature resolution order of CSS Fonts 4 §6.12: letter-spacing sits above font-variant-ligatures, so spaced letters
    // lose the optional ligatures whatever the property asked for; contextual forms stay as the property left them. font-feature-settings,
    // applied after, can still turn them on.
    private static string? SpacedLigatures(string? written, bool spaced)
    {
        const string off = "no-common-ligatures no-discretionary-ligatures no-historical-ligatures";
        if (!spaced)
        {
            return written;
        }

        return written is null or "normal" or "none" ? written is "none" ? written : off : written + " " + off;
    }

    /// <summary>The same features without <c>font-variant-position</c> and any <c>subs</c>/<c>sups</c> setting, for a font that lacks the glyphs.</summary>
    public static FontFeatureSettings ResolveWithoutPosition(this FontFeatureSet set, bool kerningNone) =>
        FontFeatureSettings.FromCss(kerningNone ? "none" : null, set.Get(FontFeatureSet.Ligatures), set.Get(FontFeatureSet.Caps), set.Get(FontFeatureSet.Numeric), set.Get(FontFeatureSet.EastAsian), null, set.Get(FontFeatureSet.Settings));
}

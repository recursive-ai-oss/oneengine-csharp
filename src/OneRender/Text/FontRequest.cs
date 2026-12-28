using OneRender.Style;
using OneFont;

namespace OneRender.Text;

/// <summary>
/// The OpenType features and kerning mode a run is shaped with: the result of <c>font-kerning</c>, the <c>font-variant-*</c>
/// properties and <c>font-feature-settings</c> (CSS Fonts 4 §6, §7). Immutable. Ligatures and kerning are on unless turned off.
/// </summary>
public sealed class FontFeatureSettings : IEquatable<FontFeatureSettings>
{
    private readonly FontFeature[] _features;
    private readonly int _hash;

    internal const byte EmojiText = 1, EmojiEmoji = 2, EmojiUnicode = 3;

    /// <summary>The default: kerning on, the font's default features, nothing else.</summary>
    public static FontFeatureSettings Default { get; } = new([], KerningMode.Normal);

    /// <summary>Creates settings from explicit features. Later entries replace earlier ones for the same tag.</summary>
    /// <param name="features">The features in order; may be empty.</param>
    /// <param name="kerning">Whether pair kerning is applied. <c>font-kerning: none</c> is <see cref="KerningMode.None"/>.</param>
    public FontFeatureSettings(ReadOnlySpan<FontFeature> features, KerningMode kerning)
    {
        _features = features.ToArray();
        Kerning = kerning;
        var h = new HashCode();
        h.Add((int)kerning);
        foreach (FontFeature f in _features)
        {
            h.Add(f.Tag, StringComparer.Ordinal);
            h.Add(f.Value);
        }

        _hash = h.ToHashCode();
    }

    /// <summary>The features, in application order.</summary>
    public ReadOnlySpan<FontFeature> Features => _features;

    /// <summary>The kerning mode.</summary>
    public KerningMode Kerning { get; }

    // font-variant-emoji: 0 normal, else one of the Emoji* constants.
    internal byte EmojiPresentation { get; private init; }

    // The same settings with a font-variant-emoji value.
    internal FontFeatureSettings WithEmoji(byte presentation)
    {
        var h = new HashCode();
        h.Add(_hash);
        h.Add(presentation);
        return new FontFeatureSettings(_features, Kerning, h.ToHashCode()) { EmojiPresentation = presentation };
    }

    private FontFeatureSettings(FontFeature[] features, KerningMode kerning, int hash)
    {
        _features = features;
        Kerning = kerning;
        _hash = hash;
    }

    /// <summary>
    /// Builds the settings from the CSS text of the properties that choose features. A null or empty text is the property's
    /// initial value (<c>normal</c>/<c>auto</c>). Unknown or malformed values are ignored, as an invalid declaration would be.
    /// Variant properties apply first and <c>font-feature-settings</c> last, so it wins (CSS Fonts 4 §7.1).
    /// </summary>
    /// <param name="kerning"><c>font-kerning</c>: <c>auto</c>, <c>normal</c> or <c>none</c>.</param>
    /// <param name="ligatures"><c>font-variant-ligatures</c>.</param>
    /// <param name="caps"><c>font-variant-caps</c>.</param>
    /// <param name="numeric"><c>font-variant-numeric</c>.</param>
    /// <param name="eastAsian"><c>font-variant-east-asian</c>.</param>
    /// <param name="position"><c>font-variant-position</c>.</param>
    /// <param name="featureSettings"><c>font-feature-settings</c>, for example <c>"smcp", "liga" 0, "ss01"</c>.</param>
    /// <returns>The settings; <see cref="Default"/> when nothing changes.</returns>
    public static FontFeatureSettings FromCss(string? kerning = null, string? ligatures = null, string? caps = null, string? numeric = null, string? eastAsian = null, string? position = null, string? featureSettings = null)
        => FontVariantParser.Build(kerning, ligatures, caps, numeric, eastAsian, position, featureSettings);

    /// <inheritdoc/>
    public bool Equals(FontFeatureSettings? other)
    {
        if (ReferenceEquals(this, other))
        {
            return true;
        }

        if (other is null || _hash != other._hash || Kerning != other.Kerning || EmojiPresentation != other.EmojiPresentation || _features.Length != other._features.Length)
        {
            return false;
        }

        for (int i = 0; i < _features.Length; i++)
        {
            if (!_features[i].Equals(other._features[i]))
            {
                return false;
            }
        }

        return true;
    }

    /// <inheritdoc/>
    public override bool Equals(object? obj) => Equals(obj as FontFeatureSettings);

    /// <inheritdoc/>
    public override int GetHashCode() => _hash;
}

/// <summary>
/// The computed font properties a run of text is matched and shaped with. Immutable; create one per computed style and reuse it,
/// because matching and the shaped-run cache recognise equal requests quickly. The <see cref="Size"/> is not part of matching.
/// </summary>
public sealed class FontRequest : IEquatable<FontRequest>
{
    /// <summary>The most family names a request may hold. Longer lists are refused.</summary>
    public const int MaxFamilies = 64;

    private readonly FontFamilyName[] _families;
    private readonly int _styleHash;

    /// <summary>Creates a request.</summary>
    /// <param name="families">The <c>font-family</c> list in order; may be empty (the default faces are used).</param>
    /// <param name="size">The font size in CSS pixels; finite and above 0.</param>
    /// <param name="weight">The <c>font-weight</c> from 1 to 1000. Default 400.</param>
    /// <param name="style">The <c>font-style</c> kind. Default normal.</param>
    /// <param name="obliqueAngle">The angle in degrees for <see cref="FontStyleKind.Oblique"/>, from -90 to 90. Default 14; also the slant used when italic is faked.</param>
    /// <param name="stretch">The <c>font-stretch</c> as a percentage of normal, above 0. Default 100.</param>
    /// <param name="synthesis">What may be faked. Default everything.</param>
    /// <param name="features">Features and kerning; <see cref="FontFeatureSettings.Default"/> when null.</param>
    /// <param name="language">A BCP 47 language tag (the <c>lang</c> of the text), used to choose language-specific glyphs; null for none.</param>
    /// <exception cref="ArgumentException">A value is out of range, or the family list is longer than <see cref="MaxFamilies"/>.</exception>
    public FontRequest(ReadOnlySpan<FontFamilyName> families, float size, float weight = 400, FontStyleKind style = FontStyleKind.Normal, float obliqueAngle = 14, float stretch = 100, FontSynthesis synthesis = FontSynthesis.All, FontFeatureSettings? features = null, string? language = null)
        : this(families, size, weight, style, obliqueAngle, stretch, synthesis, features, language, null, true)
    {
    }

    /// <summary>Creates a request that also carries the variable-font properties.</summary>
    /// <param name="families">The <c>font-family</c> list in order; may be empty (the default faces are used).</param>
    /// <param name="size">The font size in CSS pixels; finite and above 0.</param>
    /// <param name="weight">The <c>font-weight</c> from 1 to 1000.</param>
    /// <param name="style">The <c>font-style</c> kind.</param>
    /// <param name="obliqueAngle">The angle in degrees for <see cref="FontStyleKind.Oblique"/>, from -90 to 90.</param>
    /// <param name="stretch">The <c>font-stretch</c> as a percentage of normal, above 0.</param>
    /// <param name="synthesis">What may be faked.</param>
    /// <param name="features">Features and kerning; <see cref="FontFeatureSettings.Default"/> when null.</param>
    /// <param name="language">A BCP 47 language tag, or null.</param>
    /// <param name="variations"><c>font-variation-settings</c>, applied after every other property; null for <c>normal</c>.</param>
    /// <param name="opticalSizingAuto"><c>font-optical-sizing: auto</c> (true) sets an <c>opsz</c> axis to the font size in CSS pixels; <c>none</c> (false) leaves it at its default.</param>
    /// <exception cref="ArgumentException">A value is out of range, or the family list is longer than <see cref="MaxFamilies"/>.</exception>
    public FontRequest(ReadOnlySpan<FontFamilyName> families, float size, float weight, FontStyleKind style, float obliqueAngle, float stretch, FontSynthesis synthesis, FontFeatureSettings? features, string? language, FontVariationSettings? variations, bool opticalSizingAuto)
        : this(families, size, weight, style, obliqueAngle, stretch, synthesis, features, language, variations, opticalSizingAuto, 0, 0)
    {
    }

    // font-size-adjust (CSS Fonts 5 section 2.5): the aspect value (0 none, -1 from-font) and the metric (0 ex-height, 1 cap-height, 2 ch-width, 3 ic-width)
    // every face of the request is scaled by, so its metric over its size equals the aspect value.
    internal FontRequest(ReadOnlySpan<FontFamilyName> families, float size, float weight, FontStyleKind style, float obliqueAngle, float stretch, FontSynthesis synthesis, FontFeatureSettings? features, string? language, FontVariationSettings? variations, bool opticalSizingAuto, float adjustAspect, byte adjustMetric)
    {
        if (families.Length > MaxFamilies)
        {
            throw new ArgumentException("Too many font families.", nameof(families));
        }

        if (!(size > 0) || float.IsInfinity(size) || !(weight >= 1 && weight <= 1000) || !(stretch > 0) || float.IsInfinity(stretch) || !(obliqueAngle >= -90 && obliqueAngle <= 90))
        {
            throw new ArgumentException("A font property is out of range.");
        }

        _families = families.ToArray();
        Size = size;
        Weight = weight;
        Style = style;
        ObliqueAngle = style == FontStyleKind.Oblique ? obliqueAngle : 0;
        Stretch = stretch;
        Synthesis = synthesis;
        Features = features ?? FontFeatureSettings.Default;
        Language = string.IsNullOrEmpty(language) ? null : language;
        Variations = variations is { Count: > 0 } ? variations : null;
        OpticalSizingAuto = opticalSizingAuto;
        AdjustAspect = adjustAspect;
        AdjustMetric = adjustMetric;

        var h = new HashCode();
        foreach (FontFamilyName f in _families)
        {
            h.Add(f);
        }

        h.Add(weight);
        h.Add((int)style);
        h.Add(ObliqueAngle);
        h.Add(stretch);
        h.Add((int)synthesis);
        h.Add(Features);
        h.Add(Language, StringComparer.OrdinalIgnoreCase);
        h.Add(Variations);
        h.Add(opticalSizingAuto);
        h.Add(adjustAspect);
        h.Add(adjustMetric);
        _styleHash = h.ToHashCode();
    }

    /// <summary>The <c>font-family</c> list.</summary>
    public ReadOnlySpan<FontFamilyName> Families => _families;

    /// <summary>The font size in CSS pixels.</summary>
    public float Size { get; }

    internal float AdjustAspect { get; }

    internal byte AdjustMetric { get; }

    /// <summary>The weight, 1 to 1000.</summary>
    public float Weight { get; }

    /// <summary>The style kind.</summary>
    public FontStyleKind Style { get; }

    /// <summary>The oblique angle in degrees (0 for normal).</summary>
    public float ObliqueAngle { get; }

    /// <summary>The stretch as a percentage of normal.</summary>
    public float Stretch { get; }

    /// <summary>What may be faked.</summary>
    public FontSynthesis Synthesis { get; }

    /// <summary>Features and kerning.</summary>
    public FontFeatureSettings Features { get; }

    /// <summary><c>font-variation-settings</c>, or null for <c>normal</c>. Applied to a variable face after weight, stretch, style and optical size.</summary>
    public FontVariationSettings? Variations { get; }

    /// <summary>True for <c>font-optical-sizing: auto</c>: a variable face's <c>opsz</c> axis follows <see cref="Size"/>.</summary>
    public bool OpticalSizingAuto { get; }

    /// <summary>The language tag, or null.</summary>
    public string? Language { get; }

    /// <summary>The slant, in degrees, applied when an italic or oblique face has to be faked: the requested angle, or 14 for italic.</summary>
    public float SyntheticSlant => Style == FontStyleKind.Oblique ? ObliqueAngle : 14;

    internal int StyleHash => _styleHash;

    /// <summary>The same request at another size.</summary>
    /// <param name="size">The new size in CSS pixels.</param>
    /// <returns>A request equal to this one in everything but size.</returns>
    public FontRequest WithSize(float size) => new(_families, size, Weight, Style, SyntheticSlant, Stretch, Synthesis, Features, Language, Variations, OpticalSizingAuto, AdjustAspect, AdjustMetric);

    internal FontRequest WithAdjust(float aspect, byte metric) => new(_families, Size, Weight, Style, SyntheticSlant, Stretch, Synthesis, Features, Language, Variations, OpticalSizingAuto, aspect, metric);

    /// <summary>Whether two requests match fonts and shape identically, ignoring size.</summary>
    /// <param name="other">The other request.</param>
    /// <returns>True when the style parts are equal.</returns>
    public bool StyleEquals(FontRequest? other)
    {
        if (ReferenceEquals(this, other))
        {
            return true;
        }

        if (other is null || _styleHash != other._styleHash || _families.Length != other._families.Length || Weight != other.Weight || Style != other.Style
            || Stretch != other.Stretch || Synthesis != other.Synthesis || !string.Equals(Language, other.Language, StringComparison.OrdinalIgnoreCase)
            || !Features.Equals(other.Features) || ObliqueAngle != other.ObliqueAngle || OpticalSizingAuto != other.OpticalSizingAuto || AdjustAspect != other.AdjustAspect || AdjustMetric != other.AdjustMetric || !Equals(Variations, other.Variations))
        {
            return false;
        }

        for (int i = 0; i < _families.Length; i++)
        {
            if (!_families[i].Equals(other._families[i]))
            {
                return false;
            }
        }

        return true;
    }

    /// <inheritdoc/>
    public bool Equals(FontRequest? other) => StyleEquals(other) && other!.Size == Size;

    /// <inheritdoc/>
    public override bool Equals(object? obj) => Equals(obj as FontRequest);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(_styleHash, Size);
}

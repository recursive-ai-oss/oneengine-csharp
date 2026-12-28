namespace OneRender.Style;

/// <summary>
/// The written values of the properties that choose OpenType features (CSS Fonts 4 section 6 <c>font-variant-*</c> and section 7
/// <c>font-feature-settings</c>), each a validated keyword list or null for <c>normal</c>. Immutable, so a child shares its parent's.
/// The shaper's feature list is built from it on first use.
/// </summary>
internal sealed class FontFeatureSet : IEquatable<FontFeatureSet>
{
    public const int Ligatures = 0, Caps = 1, Numeric = 2, EastAsian = 3, Position = 4, Settings = 5, Alternates = 6, Emoji = 7, Kinds = 8;

    private readonly string?[] _text;

    // The layout engine's resolved feature list for the plain case, made on first use.
    internal object? Resolved;

    private FontFeatureSet(string?[] text) => _text = text;

    public static FontFeatureSet Empty { get; } = new(new string?[Kinds]);

    public string? Get(int kind) => _text[kind];

    /// <summary>This set with one property changed; <c>normal</c> (or empty text) clears it.</summary>
    public FontFeatureSet With(int kind, string? text)
    {
        if (text is not null && (text.Length == 0 || text.Equals("normal", StringComparison.OrdinalIgnoreCase)))
        {
            text = null;
        }

        if (string.Equals(_text[kind], text, StringComparison.Ordinal))
        {
            return this;
        }

        var copy = (string?[])_text.Clone();
        copy[kind] = text;
        bool any = false;
        foreach (string? t in copy)
        {
            any |= t is not null;
        }

        return any ? new FontFeatureSet(copy) : Empty;
    }

    public bool Equals(FontFeatureSet? other)
    {
        if (ReferenceEquals(this, other))
        {
            return true;
        }

        if (other is null)
        {
            return false;
        }

        for (int i = 0; i < Kinds; i++)
        {
            if (!string.Equals(_text[i], other._text[i], StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }

    public override bool Equals(object? obj) => obj is FontFeatureSet o && Equals(o);

    public override int GetHashCode()
    {
        var h = new HashCode();
        foreach (string? t in _text)
        {
            h.Add(t, StringComparer.Ordinal);
        }

        return h.ToHashCode();
    }
}

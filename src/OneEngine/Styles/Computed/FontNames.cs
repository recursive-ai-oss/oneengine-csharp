
namespace OneRender.Text;

/// <summary>CSS generic font families and the <c>system-ui</c> family (CSS Fonts 4 §2.1.1).</summary>
public enum GenericFamily : byte
{
    /// <summary>Not a generic family: the name is a family name.</summary>
    None = 0,

    /// <summary><c>serif</c>.</summary>
    Serif,

    /// <summary><c>sans-serif</c>.</summary>
    SansSerif,

    /// <summary><c>monospace</c>.</summary>
    Monospace,

    /// <summary><c>cursive</c>.</summary>
    Cursive,

    /// <summary><c>fantasy</c>.</summary>
    Fantasy,

    /// <summary><c>system-ui</c>.</summary>
    SystemUi,

    /// <summary><c>ui-serif</c>.</summary>
    UiSerif,

    /// <summary><c>ui-sans-serif</c>.</summary>
    UiSansSerif,

    /// <summary><c>ui-monospace</c>.</summary>
    UiMonospace,

    /// <summary><c>ui-rounded</c>.</summary>
    UiRounded,

    /// <summary><c>math</c>.</summary>
    Math,

    /// <summary><c>emoji</c>.</summary>
    Emoji,

    /// <summary><c>fangsong</c>.</summary>
    Fangsong,
}

/// <summary>Which faces the engine may fake when a family has no matching one (the <c>font-synthesis</c> property of CSS Fonts 4).</summary>
[Flags]
public enum FontSynthesis : byte
{
    /// <summary>Nothing is synthesized.</summary>
    None = 0,

    /// <summary>A bold face may be faked by emboldening a lighter one (<c>font-synthesis-weight: auto</c>).</summary>
    Weight = 1,

    /// <summary>An italic or oblique face may be faked by slanting an upright one (<c>font-synthesis-style: auto</c>).</summary>
    Style = 2,

    /// <summary>Small caps may be faked. Recorded for the layout; the text service does not change glyphs for it.</summary>
    SmallCaps = 4,

    /// <summary>Sub- and superscripts may be faked. Recorded for the layout.</summary>
    Position = 8,

    /// <summary>Everything (<c>font-synthesis: weight style small-caps position</c>, the initial value).</summary>
    All = 15,

    /// <summary>
    /// <c>font-synthesis-style: oblique-only</c>: a request for italic does not fall back on an oblique face while an upright one exists
    /// (CSS Fonts 4, <c>font-synthesis-style</c>); the engine slants the upright face instead. Combine with <see cref="Style"/>.
    /// </summary>
    ObliqueOnly = 16,
}

/// <summary>One entry of a <c>font-family</c> list: a family name or a generic family.</summary>
public readonly struct FontFamilyName : IEquatable<FontFamilyName>
{
    /// <summary>Creates a named family. The name is matched case-insensitively and exactly (no trimming).</summary>
    /// <param name="name">The family name without quotes.</param>
    public FontFamilyName(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        Name = name;
        Generic = GenericFamily.None;
    }

    private FontFamilyName(GenericFamily generic)
    {
        Name = GenericKeyword(generic);
        Generic = generic;
    }

    /// <summary>The family name, or the keyword of a generic family (for example <c>sans-serif</c>).</summary>
    public string Name { get; }

    /// <summary>The generic family, or <see cref="GenericFamily.None"/> for a named family.</summary>
    public GenericFamily Generic { get; }

    /// <summary>Creates a generic family entry.</summary>
    /// <param name="generic">The generic family; must not be <see cref="GenericFamily.None"/>.</param>
    /// <returns>The entry.</returns>
    public static FontFamilyName OfGeneric(GenericFamily generic)
    {
        if (generic == GenericFamily.None)
        {
            throw new ArgumentException("A generic family is required.", nameof(generic));
        }

        return new FontFamilyName(generic);
    }

    /// <summary>The CSS keyword of a generic family; an empty string for <see cref="GenericFamily.None"/>.</summary>
    /// <param name="generic">The family.</param>
    /// <returns>The keyword.</returns>
    public static string GenericKeyword(GenericFamily generic) => generic switch
    {
        GenericFamily.Serif => "serif",
        GenericFamily.SansSerif => "sans-serif",
        GenericFamily.Monospace => "monospace",
        GenericFamily.Cursive => "cursive",
        GenericFamily.Fantasy => "fantasy",
        GenericFamily.SystemUi => "system-ui",
        GenericFamily.UiSerif => "ui-serif",
        GenericFamily.UiSansSerif => "ui-sans-serif",
        GenericFamily.UiMonospace => "ui-monospace",
        GenericFamily.UiRounded => "ui-rounded",
        GenericFamily.Math => "math",
        GenericFamily.Emoji => "emoji",
        GenericFamily.Fangsong => "fangsong",
        _ => string.Empty,
    };

    /// <summary>Finds the generic family a keyword names (ASCII case-insensitive).</summary>
    /// <param name="keyword">An unquoted identifier.</param>
    /// <returns>The family, or <see cref="GenericFamily.None"/>.</returns>
    public static GenericFamily GenericFromKeyword(ReadOnlySpan<char> keyword)
    {
        for (GenericFamily g = GenericFamily.Serif; g <= GenericFamily.Fangsong; g++)
        {
            if (keyword.Equals(GenericKeyword(g), StringComparison.OrdinalIgnoreCase))
            {
                return g;
            }
        }

        return GenericFamily.None;
    }

    /// <inheritdoc/>
    public bool Equals(FontFamilyName other) => Generic == other.Generic && string.Equals(Name, other.Name, StringComparison.OrdinalIgnoreCase);

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is FontFamilyName f && Equals(f);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine((int)Generic, Name is null ? 0 : StringComparer.OrdinalIgnoreCase.GetHashCode(Name));

    /// <inheritdoc/>
    public override string ToString() => Name ?? string.Empty;

    /// <summary>Equality.</summary>
    /// <param name="left">A family.</param>
    /// <param name="right">A family.</param>
    /// <returns>Whether they are equal.</returns>
    public static bool operator ==(FontFamilyName left, FontFamilyName right) => left.Equals(right);

    /// <summary>Inequality.</summary>
    /// <param name="left">A family.</param>
    /// <param name="right">A family.</param>
    /// <returns>Whether they differ.</returns>
    public static bool operator !=(FontFamilyName left, FontFamilyName right) => !left.Equals(right);
}

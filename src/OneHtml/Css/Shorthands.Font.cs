using System;
using System.Collections.Generic;

namespace RecursiveAI.OneHtml.Css;

public static partial class Shorthands
{
    private static readonly string[] FontWideRest =
    [
        "font-feature-settings", "font-kerning", "font-language-override", "font-optical-sizing", "font-size-adjust", "font-variation-settings",
    ];

    /// <summary>
    /// The text of <c>font</c> or <c>font-variant</c> as its longhands form it (CSSOM "serialize a CSS value"; CSS Fonts 4 sections 2.7 and 6.11),
    /// for a declaration block that holds the longhands rather than the shorthand.
    /// </summary>
    /// <param name="shorthand">A property name in lower case.</param>
    /// <param name="longhand">The value of a longhand by its standard name; an empty string when it has none.</param>
    /// <returns>Null when <paramref name="shorthand"/> is neither of the two; the empty string when the longhands cannot be written with it.</returns>
    public static string? SerializeFonts(string shorthand, Func<string, string> longhand)
    {
        ArgumentNullException.ThrowIfNull(shorthand);
        ArgumentNullException.ThrowIfNull(longhand);
        if (shorthand is not ("font" or "font-variant"))
        {
            return null;
        }

        var names = new List<string>();
        foreach ((string name, _) in FontVariantGroups)
        {
            names.Add(name);
        }

        if (shorthand == "font")
        {
            names.AddRange(["font-style", "font-weight", "font-width", "font-size", "line-height", "font-family"]);
            names.AddRange(FontWideRest);
        }

        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        string? wide = null;
        int wideCount = 0;
        foreach (string name in names)
        {
            string value = longhand(name);
            if (value.Length == 0)
            {
                return string.Empty;
            }

            values[name] = value;
            if (value is "initial" or "inherit" or "unset" or "revert" or "revert-layer")
            {
                wide ??= value;
                wideCount += value == wide ? 1 : 0;
            }
        }

        if (wide is not null)
        {
            return wideCount == names.Count ? wide : string.Empty;
        }

        return shorthand == "font" ? FontText(values) : FontVariantText(values);
    }

    private static string FontVariantText(Dictionary<string, string> values)
    {
        var parts = new List<string>();
        foreach ((string name, _) in FontVariantGroups)
        {
            string value = values[name];
            if (value == "none" && name == "font-variant-ligatures")
            {
                parts.Add(value);
            }
            else if (value != "normal")
            {
                parts.Add(value);
            }
        }

        // none stands for every ligature feature off and cannot be written beside another value.
        if (parts.Count > 1 && values["font-variant-ligatures"] == "none")
        {
            return string.Empty;
        }

        return parts.Count == 0 ? "normal" : string.Join(' ', parts);
    }

    private static string FontText(Dictionary<string, string> values)
    {
        foreach (string name in FontWideRest)
        {
            if (values[name] != (name is "font-kerning" or "font-optical-sizing" ? "auto" : name == "font-size-adjust" ? "none" : "normal"))
            {
                return string.Empty;
            }
        }

        foreach ((string name, _) in FontVariantGroups)
        {
            if (values[name] != "normal" && !(name == "font-variant-caps" && values[name] == "small-caps"))
            {
                return string.Empty;
            }
        }

        // Only the width keywords fit; a percentage that names one of them is written as that keyword.
        string? width = values["font-width"] switch
        {
            "normal" or "100%" or "calc(100%)" => null,
            "50%" or "calc(50%)" => "ultra-condensed",
            "62.5%" or "calc(62.5%)" => "extra-condensed",
            "75%" or "calc(75%)" => "condensed",
            "87.5%" or "calc(87.5%)" => "semi-condensed",
            "112.5%" or "calc(112.5%)" => "semi-expanded",
            "125%" or "calc(125%)" => "expanded",
            "150%" or "calc(150%)" => "extra-expanded",
            "200%" or "calc(200%)" => "ultra-expanded",
            var keyword when FontStretches.Contains(keyword) => keyword,
            _ => string.Empty,
        };
        if (width is { Length: 0 })
        {
            return string.Empty;
        }

        var parts = new List<string>();
        foreach (string name in (string[])["font-style", "font-variant-caps", "font-weight"])
        {
            if (values[name] != "normal")
            {
                parts.Add(values[name]);
            }
        }

        if (width is not null)
        {
            parts.Add(width);
        }

        parts.Add(values["line-height"] == "normal" ? values["font-size"] : values["font-size"] + " / " + values["line-height"]);
        parts.Add(values["font-family"]);
        return string.Join(' ', parts);
    }
}

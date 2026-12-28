using System;
using System.Collections.Generic;
using RecursiveAI.OneHtml.Css;

namespace RecursiveAI.OneEngine;

// CSS Fonts 4 section 6: the grammars of the font-variant longhands and of font-feature-settings. A value is kept as
// text, its keywords in grammar order; null is `normal`.
internal static class FontVariants
{
    // Each entry is a set of alternatives, of which a value takes at most one.
    private static readonly Dictionary<string, string[]> Keywords = new(StringComparer.Ordinal)
    {
        ["font-variant-ligatures"] = ["common-ligatures no-common-ligatures", "discretionary-ligatures no-discretionary-ligatures", "historical-ligatures no-historical-ligatures", "contextual no-contextual"],
        ["font-variant-caps"] = ["small-caps all-small-caps petite-caps all-petite-caps unicase titling-caps"],
        ["font-variant-numeric"] = ["lining-nums oldstyle-nums", "proportional-nums tabular-nums", "diagonal-fractions stacked-fractions", "ordinal", "slashed-zero"],
        ["font-variant-east-asian"] = ["jis78 jis83 jis90 jis04 simplified traditional", "full-width proportional-width", "ruby"],
        ["font-variant-position"] = ["sub super"],
        ["font-variant-alternates"] = ["stylistic()", "historical-forms", "styleset()", "character-variant()", "swash()", "ornaments()", "annotation()"],
        ["font-variant-emoji"] = ["text emoji unicode"],
    };

    public static bool TryParse(string name, ComponentValueList value, out string? text)
    {
        text = null;
        if (StyleParsing.IsWord(value, "normal"))
        {
            return true;
        }

        if (name == "font-feature-settings")
        {
            return TryParseSettings(value, out text);
        }

        if (name == "font-variant-ligatures" && StyleParsing.IsWord(value, "none"))
        {
            text = "none";
            return true;
        }

        string[] sets = Keywords[name];
        var taken = new string?[sets.Length];
        foreach (ComponentValue part in StyleParsing.Parts(value))
        {
            bool function = part.Kind == ComponentValueKind.Function;
            if (!function && !StyleParsing.IsIdent(part))
            {
                return false;
            }

            string raw = part.Raw.ToString();
            string word = function ? raw[..(raw.IndexOf('(', StringComparison.Ordinal) + 1)].ToLowerInvariant() + ")" : raw.ToLowerInvariant();
            int set = Array.FindIndex(sets, s => Array.IndexOf(s.Split(' '), word) >= 0);
            if (set < 0 || taken[set] is not null)
            {
                return false;
            }

            taken[set] = function ? raw : word;
        }

        text = string.Join(' ', Array.FindAll(taken, t => t is not null));
        return text.Length > 0;
    }

    // [ <string> [ <integer> | on | off ]? ]#
    private static bool TryParseSettings(ComponentValueList value, out string? text)
    {
        text = null;
        List<ComponentValue> parts = StyleParsing.Parts(value);
        var items = new List<string>();
        for (int i = 0; i < parts.Count; i++)
        {
            if (!StyleParsing.IsString(parts[i]))
            {
                return false;
            }

            string tag = parts[i].Token.Value;
            if (tag.Length != 4 || tag.AsSpan().ContainsAnyExceptInRange(' ', '~'))
            {
                return false;
            }

            string item = StyleParsing.Quote(tag);
            if (i + 1 < parts.Count && !IsComma(parts[i + 1]))
            {
                ComponentValue setting = parts[++i];
                if (StyleParsing.Word(setting, ["on", "off"]) is var k and >= 0)
                {
                    item += k == 1 ? " 0" : "";
                }
                else if (CssQuantity.TryParse(StyleParsing.ListOf(setting), QuantityKinds.Number | QuantityKinds.IntegerOnly | QuantityKinds.NonNegative, out CssQuantity q))
                {
                    double n = Math.Floor(Math.Clamp(q.Resolve(LengthContext.Default), 0, int.MaxValue) + 0.5);
                    item += n == 1 ? "" : " " + StyleParsing.Number(n);
                }
                else
                {
                    return false;
                }
            }

            items.Add(item);
            if (i + 1 < parts.Count && (!IsComma(parts[++i]) || i + 1 == parts.Count))
            {
                return false;
            }
        }

        text = string.Join(", ", items);
        return items.Count > 0;
    }

    private static bool IsComma(ComponentValue part) => part.Kind == ComponentValueKind.Token && part.Token.Kind == CssTokenKind.Comma;
}

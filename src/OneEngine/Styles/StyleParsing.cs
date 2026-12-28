using System;
using System.Collections.Generic;
using System.Globalization;
using RecursiveAI.OneHtml.Css;
using OneRender.Style;

namespace RecursiveAI.OneEngine;

// What the definitions of every group parse and compute with.
internal static class StyleParsing
{
    private const double MaxZoomedPx = Length.MaxMagnitude;

    // The single component that is not white space.
    public static bool Single(ComponentValueList v, out ComponentValue part)
    {
        part = default;
        bool found = false;
        foreach (ComponentValue cv in v)
        {
            if (cv.IsWhitespace)
            {
                continue;
            }

            if (found)
            {
                return false;
            }

            part = cv;
            found = true;
        }

        return found;
    }

    public static List<ComponentValue> Parts(ComponentValueList v)
    {
        var parts = new List<ComponentValue>(4);
        foreach (ComponentValue cv in v)
        {
            if (!cv.IsWhitespace)
            {
                parts.Add(cv);
            }
        }

        return parts;
    }

    public static bool IsIdent(ComponentValue part) => part.Kind == ComponentValueKind.Token && part.Token.Kind == CssTokenKind.Ident;

    public static bool IsString(ComponentValue part) => part.Kind == ComponentValueKind.Token && part.Token.Kind == CssTokenKind.QuotedString;

    public static int IndexOf(ReadOnlySpan<char> text, string[] words)
    {
        for (int i = 0; i < words.Length; i++)
        {
            if (text.Equals(words[i], StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return -1;
    }

    public static int Word(ComponentValue part, string[] words) => IsIdent(part) ? IndexOf(part.Raw, words) : -1;

    public static int Word(ComponentValueList v, string[] words) => Single(v, out ComponentValue p) ? Word(p, words) : -1;

    public static bool IsWord(ComponentValueList v, string word) =>
        Single(v, out ComponentValue p) && IsIdent(p) && p.Raw.Equals(word, StringComparison.OrdinalIgnoreCase);

    // The words of a list of identifiers, each one of the allowed and none twice; null otherwise.
    public static List<int>? Words(ComponentValueList v, string[] words)
    {
        var found = new List<int>(4);
        foreach (ComponentValue p in Parts(v))
        {
            int i = Word(p, words);
            if (i < 0 || found.Contains(i))
            {
                return null;
            }

            found.Add(i);
        }

        return found.Count > 0 ? found : null;
    }

    public static ComponentValueList ListOf(ComponentValue part) => CssTree.ParseComponentValueList(part.Raw.ToString()).Values;

    public static bool Quantity(ComponentValueList v, QuantityKinds kinds, out CssQuantity q) => CssQuantity.TryParse(v, kinds, out q);

    // A number or a math function of numbers.
    public static bool Number(ComponentValueList v, out double number)
    {
        number = 0;
        if (!CssQuantity.TryParse(v, QuantityKinds.Number, out CssQuantity q))
        {
            return false;
        }

        number = q.Resolve(LengthContext.Default);
        return !double.IsNaN(number);
    }

    // A computed length: absolute ones in px, scaled by the zoom; percentages and calculations that hold one kept.
    public static Length ToLength(CssQuantity q, in LengthContext context, bool nonNegative, double zoom = 1)
    {
        if (q.Calc is not null)
        {
            if (q.Dimension == CssDimension.Number)
            {
                double n = q.Calc.Resolve(in context, 0);
                return new Length(LengthKind.Number, double.IsNaN(n) ? 0 : (nonNegative ? Math.Max(0, n) : n));
            }

            if (q.Calc.ContainsPercentage)
            {
                return new Length(LengthKind.Calc, 0, new CalcValue(q, in context, zoom));
            }
        }
        else if (q.Unit == CssUnit.Percent)
        {
            return new Length(LengthKind.Percent, Length.Clamp(q.Value));
        }
        else if (q.Unit == CssUnit.None && q.Dimension == CssDimension.Number)
        {
            return new Length(LengthKind.Number, q.Value);
        }

        double px = Math.Clamp(Length.Clamp(q.Resolve(in context, 0) * zoom), -MaxZoomedPx, MaxZoomedPx);
        return new Length(LengthKind.Px, nonNegative && q.Calc is not null ? Math.Max(0, px) : px);
    }

    // --- colors ---

    private static readonly ColorParseOptions Dark = new() { DarkScheme = true };

    // A color as specified. One that picks by the used scheme is parsed for each element, which the second member says.
    public static bool Color(ComponentValueList v, out SpecifiedColor color)
    {
        color = default;
        if (!CssColor.TryParse(v, out CssColor parsed, ColorParseOptions.Default))
        {
            return false;
        }

        bool legacyFunction = Single(v, out ComponentValue only) && only.Kind == ComponentValueKind.Function && (only.IsFunctionNamed("rgb") || only.IsFunctionNamed("rgba"));
        color = new SpecifiedColor(parsed, legacyFunction, v.Raw.Contains("light-dark", StringComparison.OrdinalIgnoreCase) ? v : null);
        return true;
    }

    public static ColorValue Compute(StyleBuilder b, in SpecifiedColor specified)
    {
        CssColor c = specified.Color;
        bool dark = b.Inherited.DarkScheme;
        if (dark && specified.BySchemeText is { } text)
        {
            c = CssColor.TryParse(text, out CssColor dimmed, Dark) ? dimmed : c;
        }

        if (c.IsCurrentColor)
        {
            return ColorValue.CurrentColor;
        }

        if (c.Kind == ColorKind.CurrentColorFunction)
        {
            return new ColorValue(c);
        }

        if (c.SystemName is { } system && SystemColors.TryResolve(system, dark, b.Environment.SystemColors, out ColorValue resolved))
        {
            return resolved;
        }

        (double r, double g, double bl, double a) = c.ToSrgb();
        if (!c.IsLegacy && c.Space is not (ColorSpace.Hsl or ColorSpace.Hwb) && !(specified.LegacyFunction && c.MissingMask != 0))
        {
            return new ColorValue((float)r, (float)g, (float)bl, (float)a, (byte)((int)c.Space + 1), (float)c.C1, (float)c.C2, (float)c.C3, c.MissingMask);
        }

        return c.MissingMask == 0 ? new ColorValue((float)r, (float)g, (float)bl, (float)a)
            : new ColorValue((float)r, (float)g, (float)bl, (float)a, 0, 0, 0, 0, (byte)(c.MissingMask | (specified.LegacyFunction ? 0 : ColorValue.FromHslMask)));
    }

    // --- text ---

    public static string Px(double v) => CssText.Px(v);

    public static string Number(double v) => CssText.Number(v);

    public static string Join(int flags, string[] words, string none)
    {
        string text = "";
        for (int i = 0; i < words.Length; i++)
        {
            if ((flags & (1 << i)) != 0)
            {
                text = text.Length == 0 ? words[i] : text + " " + words[i];
            }
        }

        return text.Length == 0 ? none : text;
    }

    public static string Quote(string text) =>
        "\"" + text.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal) + "\"";

    public static string Invariant(int v) => v.ToString(CultureInfo.InvariantCulture);
}

// keyword | <length-percentage> | <number>, as far as the property allows them.
internal readonly record struct LengthSpec(CssQuantity Quantity, bool Keyword)
{
    public static bool Parse(ComponentValueList v, string? keyword, QuantityKinds kinds, out LengthSpec spec)
    {
        if (keyword is not null && StyleParsing.IsWord(v, keyword))
        {
            spec = new LengthSpec(default, true);
            return true;
        }

        bool ok = CssQuantity.TryParse(v, kinds, out CssQuantity q);
        spec = new LengthSpec(q, false);
        return ok;
    }

    public Length Compute(StyleBuilder b, bool nonNegative, Length keyword)
    {
        if (Keyword)
        {
            return keyword;
        }

        LengthContext context = b.Lengths;
        return StyleParsing.ToLength(Quantity, in context, nonNegative);
    }
}

internal readonly record struct SpecifiedColor(CssColor Color, bool LegacyFunction, ComponentValueList? BySchemeText);

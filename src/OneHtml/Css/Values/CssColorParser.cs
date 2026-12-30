using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Linq;
using System.Globalization;

namespace RecursiveAI.OneHtml.Css;

/// <summary>Parses CSS Color 4 <c>&lt;color&gt;</c> values on a token range, with explicit argument handling and a depth counter for nested color functions.</summary>
internal static partial class CssColorParser
{
    // Color functions nest only through color-mix(), light-dark() and relative colors; a hostile input could nest
    // them as deep as the tree allows, so the nesting of color arguments is bounded.
    private const int MaxDepth = 16;

    private static readonly FrozenDictionary<string, int> Named = BuildNamed();
    private static readonly FrozenDictionary<string, int> System = BuildSystem();
    private static readonly FrozenDictionary<string, string>.AlternateLookup<ReadOnlySpan<char>> SystemByName =
        System.Keys.ToFrozenDictionary(static k => k, static k => k, StringComparer.OrdinalIgnoreCase).GetAlternateLookup<ReadOnlySpan<char>>();

    /// <summary>The canonical spelling of a system color keyword (CSS Color 4 section 6.2, deprecated names included), or null when the name is not one. Allocation-free.</summary>
    internal static string? SystemColorName(ReadOnlySpan<char> name) =>
        SystemByName.TryGetValue(name, out string? canonical) ? canonical : null;

    private static FrozenDictionary<string, int> BuildNamed()
    {
        var d = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach ((string name, int rgb) in NamedColorData.All)
        {
            d[name] = rgb;
        }

        return d.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
    }

    // The system colors (CSS Color 4 section 6.2 leaves the values to the user agent): those of Chrome 156, read from computed styles. Highlight is the
    // one that is translucent, see Alpha below.
    private static FrozenDictionary<string, int> BuildSystem()
    {
        var d = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            ["AccentColor"] = 0x0075FF, ["AccentColorText"] = 0xFFFFFF, ["ActiveText"] = 0xFF0000, ["ButtonBorder"] = 0x000000,
            ["ButtonFace"] = 0xEFEFEF, ["ButtonText"] = 0x000000, ["Canvas"] = 0xFFFFFF, ["CanvasText"] = 0x000000,
            ["Field"] = 0xFFFFFF, ["FieldText"] = 0x000000, ["GrayText"] = 0x808080, ["Highlight"] = 0x0041C6,
            ["HighlightText"] = 0xFFFFFF, ["LinkText"] = 0x0000EE, ["Mark"] = 0xFFFF00, ["MarkText"] = 0x000000,
            ["SelectedItem"] = 0x1967D2, ["SelectedItemText"] = 0xFFFFFF, ["VisitedText"] = 0x551A8B,
        };
        AddDeprecated(d);
        return d.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
    }

    // The dark-scheme values of the system colors that differ from the light ones (CSS Color Adjust 1 section 2: the used color scheme picks the palette).
    private static FrozenDictionary<string, int> BuildDarkSystem()
    {
        var d = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            ["ButtonBorder"] = 0xFFFFFF, ["ButtonFace"] = 0x6B6B6B, ["ButtonText"] = 0xFFFFFF, ["Canvas"] = 0x121212, ["CanvasText"] = 0xFFFFFF,
            ["Field"] = 0x3B3B3B, ["FieldText"] = 0xFFFFFF, ["LinkText"] = 0x9E9EFF, ["SelectedItem"] = 0x99C8FF, ["SelectedItemText"] = 0x3B3B3B,
            ["VisitedText"] = 0xD0ADF0,
        };
        AddDeprecated(d);
        return d.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
    }

    // Each deprecated name computes to the color of a current one (CSS Color 4 section 6.2 and its appendix on deprecated system colors).
    private static void AddDeprecated(Dictionary<string, int> d)
    {
        ReadOnlySpan<(string Name, string Current)> deprecated =
        [
            ("ActiveBorder", "ButtonBorder"), ("ActiveCaption", "Canvas"), ("AppWorkspace", "Canvas"), ("Background", "Canvas"),
            ("ButtonHighlight", "ButtonFace"), ("ButtonShadow", "ButtonFace"), ("CaptionText", "CanvasText"), ("InactiveBorder", "ButtonBorder"),
            ("InactiveCaption", "Canvas"), ("InactiveCaptionText", "GrayText"), ("InfoBackground", "Canvas"), ("InfoText", "CanvasText"),
            ("Menu", "Canvas"), ("MenuText", "CanvasText"), ("Scrollbar", "Canvas"), ("ThreeDDarkShadow", "ButtonBorder"),
            ("ThreeDFace", "ButtonFace"), ("ThreeDHighlight", "ButtonBorder"), ("ThreeDLightShadow", "ButtonBorder"),
            ("ThreeDShadow", "ButtonBorder"), ("Window", "Canvas"), ("WindowFrame", "ButtonBorder"), ("WindowText", "CanvasText"),
        ];
        foreach ((string name, string current) in deprecated)
        {
            if (d.TryGetValue(current, out int rgb))
            {
                d[name] = rgb;
            }
        }
    }

    private static double Alpha(string systemName) => systemName.Equals("highlight", StringComparison.OrdinalIgnoreCase) ? 0.8 : 1;

    private static readonly FrozenDictionary<string, int> DarkSystem = BuildDarkSystem();

    private static CssColor FromRgb24(int rgb, string? system = null) =>
        new(ColorSpace.Srgb, ((rgb >> 16) & 255) / 255.0, ((rgb >> 8) & 255) / 255.0, (rgb & 255) / 255.0, system is null ? 1 : Alpha(system), 0, true, ColorKind.Value, system);

    public static bool TryParseAt(TokenRange r, int i, ColorParseOptions opt, int depth, out CssColor color, out int next)
    {
        color = default;
        next = r.Next(i);
        if (depth > MaxDepth)
        {
            return false;
        }

        switch (r.Kind(i))
        {
            case CssTokenKind.Hash:
                return TryHex(r.Text(i)[1..], out color);
            case CssTokenKind.Ident:
            {
                string name = r.IdentString(i);
                return TryKeyword(name, opt, out color);
            }

            case CssTokenKind.Function:
                return TryFunction(r, i, opt, depth, out color);
            default:
                return false;
        }
    }

    private static bool TryKeyword(string name, ColorParseOptions opt, out CssColor color)
    {
        color = default;
        if (name.Equals("currentcolor", StringComparison.OrdinalIgnoreCase))
        {
            color = CssColor.CurrentColor;
            return true;
        }

        if (name.Equals("transparent", StringComparison.OrdinalIgnoreCase))
        {
            color = CssColor.Transparent;
            return true;
        }

        if (Named.TryGetValue(name, out int rgb))
        {
            color = FromRgb24(rgb);
            return true;
        }

        if (System.TryGetValue(name, out rgb))
        {
            if (opt.DarkScheme && DarkSystem.TryGetValue(name, out int darkRgb))
            {
                rgb = darkRgb;
            }

            color = FromRgb24(rgb, name.AsciiLower());
            return true;
        }

        return false;
    }

    private static bool TryHex(ReadOnlySpan<char> h, out CssColor color)
    {
        color = default;
        if (h.Length is not (3 or 4 or 6 or 8))
        {
            return false;
        }

        Span<int> d = stackalloc int[8];
        for (int k = 0; k < h.Length; k++)
        {
            int v = HexValue(h[k]);
            if (v < 0)
            {
                return false;
            }

            d[k] = v;
        }

        int r, g, b, a = 255;
        if (h.Length <= 4)
        {
            r = d[0] * 17;
            g = d[1] * 17;
            b = d[2] * 17;
            if (h.Length == 4)
            {
                a = d[3] * 17;
            }
        }
        else
        {
            r = (d[0] * 16) + d[1];
            g = (d[2] * 16) + d[3];
            b = (d[4] * 16) + d[5];
            if (h.Length == 8)
            {
                a = (d[6] * 16) + d[7];
            }
        }

        color = new CssColor(ColorSpace.Srgb, r / 255.0, g / 255.0, b / 255.0, a / 255.0, 0, true);
        return true;
    }

    private static int HexValue(char c) => c switch
    {
        >= '0' and <= '9' => c - '0',
        >= 'a' and <= 'f' => c - 'a' + 10,
        >= 'A' and <= 'F' => c - 'A' + 10,
        _ => -1,
    };

    // Argument items: >= 0 is the index of a component value; -1 is a comma; -2 is a slash.
    private static bool Split(TokenRange inner, List<int> items)
    {
        int i = inner.From;
        while (true)
        {
            i = inner.SkipWs(i);
            if (i >= inner.To)
            {
                return true;
            }

            CssTokenKind k = inner.Kind(i);
            if (k == CssTokenKind.Comma)
            {
                items.Add(-1);
                i++;
            }
            else if (inner.IsDelim(i, '/'))
            {
                items.Add(-2);
                i++;
            }
            else
            {
                items.Add(i);
                i = inner.Next(i);
            }

            if (items.Count > 64)
            {
                return false;
            }
        }
    }

    private static readonly string[] ColorChannelNames = ["r", "g", "b", "h", "s", "l", "w", "a", "c", "x", "y", "z"];

    // CSS Color 5, alpha( from <color> [ / <alpha-value> | none ]? ): the origin with another alpha, which is the relative color in the
    // origin's own space that keeps every channel.
    private static bool TryAlpha(TokenRange r, int fi, TokenRange inner, ColorParseOptions opt, int depth, out CssColor color)
    {
        color = default;
        int from = inner.SkipWs(inner.From);
        if (depth >= MaxAlphaDepth || from >= inner.To || !inner.IsIdent(from, "from"))
        {
            return false;
        }

        int at = inner.SkipWs(inner.Next(from));
        if (at >= inner.To || !TryParseAt(inner, at, opt, depth + 1, out CssColor origin, out _))
        {
            return false;
        }

        // The alpha is required, and of the origin's channels it may name only alpha.
        int slash = inner.SkipWs(inner.Next(at));
        int value = slash < inner.To ? inner.SkipWs(slash + 1) : inner.To;
        if (slash >= inner.To || !inner.IsDelim(slash, '/') || value >= inner.To || inner.SkipWs(inner.Next(value)) < inner.To)
        {
            return false;
        }

        for (int i = value; i < inner.Next(value); i++)
        {
            foreach (string channel in ColorChannelNames)
            {
                if (inner.IsIdent(i, channel))
                {
                    return false;
                }
            }
        }

        string given = " / " + inner.Sub(value, inner.Next(value)).RawText();
        string shown = " / " + DeferredColor.Channel(inner, value, isSpace: false);

        string space = origin.IsCurrentColor ? "srgb" : origin.Space switch
        {
            ColorSpace.Lab => "lab",
            ColorSpace.Lch => "lch",
            ColorSpace.Oklab => "oklab",
            ColorSpace.Oklch => "oklch",
            ColorSpace.Srgb or ColorSpace.Hsl or ColorSpace.Hwb => "srgb",
            _ => ColorMath.SpaceName(origin.Space),
        };
        // The channels of the origin as it stands, as a relative color. The origin is handed over parsed (the name in its place is
        // never read): parsing it a second time would double the work at every level of nested alpha().
        string channels = space switch
        {
            "srgb" => "rgb(from red r g b",
            "lab" or "oklab" => space + "(from red l a b",
            "lch" or "oklch" => space + "(from red l c h",
            _ => "color(from red " + space + (space.StartsWith("xyz", StringComparison.Ordinal) ? " x y z" : " r g b"),
        };
        TokenRange relative = TokenRange.Of(CssTree.ParseComponentValueList(channels + given + ")").Values).Trim();
        if (relative.IsEmpty || !TryComponents(relative, relative.Inner(relative.From), relative.IdentString(relative.From), opt, depth, out CssColor made, out _, origin))
        {
            return false;
        }

        color = new CssColor(made, new DeferredColor(r, fi, opt, "alpha(from " + DeferredColor.Argument(origin) + shown + ")"));
        return true;
    }

    private const int MaxAlphaDepth = 16;

    private static bool TryFunction(TokenRange r, int fi, ColorParseOptions opt, int depth, out CssColor color)
    {
        color = default;
        string name = r.IdentString(fi).AsciiLower();
        TokenRange inner = r.Inner(fi);
        switch (name)
        {
            case "rgb":
            case "rgba":
            case "hsl":
            case "hsla":
            case "hwb":
            case "lab":
            case "lch":
            case "oklab":
            case "oklch":
            case "color":
            {
                if (!TryComponents(r, inner, name, opt, depth, out color, out CssColor? origin))
                {
                    return false;
                }

                if (origin is { } from)
                {
                    color = new CssColor(color, new DeferredColor(r, fi, opt, DeferredColor.Relative(inner, name, from)));
                }

                return true;
            }

            case "alpha":
                return TryAlpha(r, fi, inner, opt, depth, out color);

            case "color-mix":
            {
                if (!TryMix(inner, opt, depth, out color, out string? css))
                {
                    return false;
                }

                if (css is not null)
                {
                    color = new CssColor(color, new DeferredColor(r, fi, opt, css));
                }

                return true;
            }

            case "light-dark":
                return TryLightDark(inner, opt, depth, out color);
            case "contrast-color":
            {
                if (!TryContrast(inner, opt, depth, out color, out CssColor? argument))
                {
                    return false;
                }

                if (argument is { } unknown)
                {
                    color = new CssColor(color, new DeferredColor(r, fi, opt, DeferredColor.Contrast(unknown)));
                }

                return true;
            }

            default:
                return false;
        }
    }

    private static bool TryLightDark(TokenRange inner, ColorParseOptions opt, int depth, out CssColor color)
    {
        color = default;
        var items = new List<int>();
        if (!Split(inner, items) || items.Count != 3 || items[1] != -1 || items[0] < 0 || items[2] < 0)
        {
            return false;
        }

        if (!TryParseAt(inner, items[0], opt, depth + 1, out CssColor light, out int n0) || inner.SkipWs(n0) != items[1] - 0 && inner.SkipWs(n0) < inner.To && inner.Kind(inner.SkipWs(n0)) != CssTokenKind.Comma)
        {
            return false;
        }

        if (!TryParseAt(inner, items[2], opt, depth + 1, out CssColor dark, out int n2) || inner.SkipWs(n2) != inner.To)
        {
            return false;
        }

        color = opt.DarkScheme ? dark : light;
        return true;
    }

    // CSS Color 5 section 8: black or white, whichever contrasts more with the argument used as a background; white when they tie. The
    // specification leaves the measure to the user agent; this uses the relative luminance ratio of WCAG 2 on the color without its alpha.
    // `dependentArgument` is the argument when it depends on an unknown currentcolor, else null.
    private static bool TryContrast(TokenRange inner, ColorParseOptions opt, int depth, out CssColor color, out CssColor? dependentArgument)
    {
        color = default;
        dependentArgument = null;
        var items = new List<int>();
        if (!Split(inner, items) || items.Count != 1 || items[0] < 0 || !TryParseAt(inner, items[0], opt, depth + 1, out CssColor argument, out _))
        {
            return false;
        }

        if (argument.DependsOnCurrentColor)
        {
            if (Current(opt) is { } current)
            {
                argument = argument.Resolve(current);
            }
            else
            {
                dependentArgument = argument;
                argument = argument.IsCurrentColor ? CssColor.Transparent : argument;
            }
        }

        // The Y of CIE XYZ is the relative luminance; a color outside what a display shows is held to the displayable range.
        double y = ColorMath.ToXyz65(argument)[1];
        y = y > 0 ? Math.Min(y, 1) : 0;
        int channel = 1.05 / (y + 0.05) >= (y + 0.05) / 0.05 ? 255 : 0;
        color = CssColor.FromRgb(channel, channel, channel);
        return true;
    }

    private readonly record struct ChannelSpec(double PercentRef, bool IsHue);

    // The color currentcolor stands for while parsing, when one is known.
    private static CssColor? Current(ColorParseOptions opt) => opt.CurrentColor is { DependsOnCurrentColor: false } c ? c : null;

    // `dependentOrigin` is the origin of a relative color that depends on an unknown currentcolor, else null.
    private static bool TryComponents(TokenRange r, TokenRange inner, string fn, ColorParseOptions opt, int depth, out CssColor color, out CssColor? dependentOrigin, CssColor? parsedOrigin = null)
    {
        color = default;
        dependentOrigin = null;
        var items = new List<int>();
        if (!Split(inner, items) || items.Count == 0)
        {
            return false;
        }

        bool legacySyntax = items.Contains(-1);
        bool isColorFn = fn == "color";
        bool relative = items[0] >= 0 && inner.IsIdent(items[0], "from");
        int p = 0;
        CssColor origin = default;
        if (relative)
        {
            if (items.Count < 2 || items[1] < 0 || legacySyntax)
            {
                return false;
            }

            if (parsedOrigin is { } known)
            {
                origin = known;
            }
            else if (!TryParseAt(inner, items[1], opt, depth + 1, out origin, out _))
            {
                return false;
            }

            p = 2;
        }

        ColorSpace space;
        ChannelSpec[] specs;
        string[] names;
        if (isColorFn)
        {
            if (p >= items.Count || items[p] < 0 || inner.Kind(items[p]) != CssTokenKind.Ident)
            {
                return false;
            }

            if (!TryColorSpace(inner.IdentString(items[p]), out space) || space is ColorSpace.Hsl or ColorSpace.Hwb or ColorSpace.Lab or ColorSpace.Lch or ColorSpace.Oklab or ColorSpace.Oklch)
            {
                return false;
            }

            p++;
            specs = [new(1, false), new(1, false), new(1, false)];
            names = space is ColorSpace.XyzD50 or ColorSpace.XyzD65 ? ["x", "y", "z"] : ["r", "g", "b"];
        }
        else
        {
            switch (fn)
            {
                case "rgb":
                case "rgba":
                    space = ColorSpace.Srgb;
                    specs = [new(255, false), new(255, false), new(255, false)];
                    names = ["r", "g", "b"];
                    break;
                case "hsl":
                case "hsla":
                    space = ColorSpace.Hsl;
                    specs = [new(0, true), new(100, false), new(100, false)];
                    names = ["h", "s", "l"];
                    break;
                case "hwb":
                    space = ColorSpace.Hwb;
                    specs = [new(0, true), new(100, false), new(100, false)];
                    names = ["h", "w", "b"];
                    break;
                case "lab":
                    space = ColorSpace.Lab;
                    specs = [new(100, false), new(125, false), new(125, false)];
                    names = ["l", "a", "b"];
                    break;
                case "lch":
                    space = ColorSpace.Lch;
                    specs = [new(100, false), new(150, false), new(0, true)];
                    names = ["l", "c", "h"];
                    break;
                case "oklab":
                    space = ColorSpace.Oklab;
                    specs = [new(1, false), new(0.4, false), new(0.4, false)];
                    names = ["l", "a", "b"];
                    break;
                default:
                    space = ColorSpace.Oklch;
                    specs = [new(1, false), new(0.4, false), new(0, true)];
                    names = ["l", "c", "h"];
                    break;
            }
        }

        Dictionary<string, double>? symbols = null;
        if (relative)
        {
            if (origin.DependsOnCurrentColor)
            {
                if (Current(opt) is { } current)
                {
                    origin = origin.Resolve(current);
                }
                else
                {
                    dependentOrigin = origin;
                }
            }

            CssColor o = origin.IsCurrentColor ? CssColor.Transparent : origin;
            CssColor conv = o.ConvertTo(space);
            double scale = space == ColorSpace.Srgb && !isColorFn ? 255 : 1;
            symbols = new Dictionary<string, double>(StringComparer.Ordinal)
            {
                [names[0]] = conv.Comp(0) * scale,
                [names[1]] = conv.Comp(1) * scale,
                [names[2]] = conv.Comp(2) * scale,
                ["alpha"] = (conv.MissingMask & 8) != 0 ? 0 : conv.Alpha,
            };

            // Color 5 §4.1: a channel keyword whose origin component is missing is 0 in a calculation, but used on its own
            // it keeps the component missing. The "?" entries record which ones.
            for (int k = 0; k < 3; k++)
            {
                if ((conv.MissingMask & (1 << k)) != 0)
                {
                    symbols["?" + names[k]] = 1;
                }
            }

            if ((conv.MissingMask & 8) != 0)
            {
                symbols["?alpha"] = 1;
            }
        }

        // Channels and alpha
        int rest = items.Count - p;
        bool hasSlash = false;
        int alphaItem = -1;
        int[] ch = new int[3];
        if (legacySyntax)
        {
            if (isColorFn || fn is not ("rgb" or "rgba" or "hsl" or "hsla") || items.Contains(-2))
            {
                return false;
            }

            // a, b, c [, alpha]
            if (rest is not (5 or 7) || items[p + 1] != -1 || items[p + 3] != -1 || items[p] < 0 || items[p + 2] < 0 || items[p + 4] < 0)
            {
                return false;
            }

            ch[0] = items[p];
            ch[1] = items[p + 2];
            ch[2] = items[p + 4];
            if (rest == 7)
            {
                if (items[p + 5] != -1 || items[p + 6] < 0)
                {
                    return false;
                }

                alphaItem = items[p + 6];
            }
        }
        else
        {
            if (rest is not (3 or 5) || items[p] < 0 || items[p + 1] < 0 || items[p + 2] < 0)
            {
                return false;
            }

            ch[0] = items[p];
            ch[1] = items[p + 1];
            ch[2] = items[p + 2];
            if (rest == 5)
            {
                if (items[p + 3] != -2 || items[p + 4] < 0)
                {
                    return false;
                }

                hasSlash = true;
                alphaItem = items[p + 4];
            }
        }

        _ = hasSlash;
        double[] v = new double[3];
        byte missing = 0;
        bool[] isPercent = new bool[3];
        for (int k = 0; k < 3; k++)
        {
            if (!ReadChannel(inner, ch[k], specs[k], symbols, legacySyntax, opt, out v[k], out bool none, out isPercent[k]))
            {
                return false;
            }

            if (none)
            {
                if (legacySyntax)
                {
                    return false;
                }

                missing |= (byte)(1 << k);
            }
        }

        double alpha = 1;
        if (alphaItem >= 0)
        {
            if (!ReadAlpha(inner, alphaItem, symbols, legacySyntax, opt, out alpha, out bool alphaNone))
            {
                return false;
            }

            if (alphaNone)
            {
                missing |= 8;
            }
        }
        else if (relative && symbols is not null)
        {
            alpha = symbols["alpha"];
            missing |= symbols.ContainsKey("?alpha") ? (byte)8 : (byte)0;
        }

        if (legacySyntax)
        {
            // Legacy rgb(): the three channels are all numbers or all percentages. Legacy hsl(): saturation and lightness are percentages.
            if (space == ColorSpace.Srgb && (isPercent[0] != isPercent[1] || isPercent[1] != isPercent[2]))
            {
                return false;
            }

            if (space == ColorSpace.Hsl && (!isPercent[1] || !isPercent[2] || isPercent[0]))
            {
                return false;
            }
        }

        if (relative && !legacySyntax)
        {
            // keep as parsed
        }

        if (isColorFn)
        {
            // CSS Values 4 section 10.9: NaN from a calculation is censored to 0.
            for (int k = 0; k < 3; k++)
            {
                v[k] = double.IsNaN(v[k]) ? 0 : v[k];
            }
        }

        if (space is ColorSpace.Hsl or ColorSpace.Hwb && (double.IsNaN(v[0]) || double.IsInfinity(v[0])))
        {
            v[0] = 0;
        }

        // Build the result
        switch (space)
        {
            case ColorSpace.Srgb when !isColorFn && relative:
            {
                // CSS Color 5 §11.2: a relative rgb() result serializes as color(srgb ...), like the other non-legacy forms, and keeps
                // what lies outside the sRGB gamut: only an infinite channel is brought to an end of the range.
                color = new CssColor(ColorSpace.Srgb, Finite(v[0]) / 255, Finite(v[1]) / 255, Finite(v[2]) / 255, Math.Clamp(alpha, 0, 1), missing, false);
                return true;
            }

            case ColorSpace.Hsl or ColorSpace.Hwb when relative && missing != 0:
            {
                color = new CssColor(space, v[0], Math.Max(0, v[1]), Math.Max(0, v[2]), Math.Clamp(alpha, 0, 1), missing, false);
                return true;
            }

            case ColorSpace.Hsl or ColorSpace.Hwb when relative:
            {
                // An origin outside the sRGB gamut has a lightness, whiteness or blackness outside 0 to 100%, which the result keeps.
                double first = double.IsFinite(v[1]) ? v[1] : Math.Clamp(v[1], 0, 100);
                double second = double.IsFinite(v[2]) ? v[2] : Math.Clamp(v[2], 0, 100);
                var polar = new CssColor(space, v[0], space == ColorSpace.Hsl ? Math.Max(0, first) : first, second, Math.Clamp(alpha, 0, 1), missing, false);
                CssColor srgb = polar.ConvertTo(ColorSpace.Srgb);
                color = new CssColor(ColorSpace.Srgb, srgb.C1, srgb.C2, srgb.C3, srgb.Alpha, srgb.MissingMask, false);
                return true;
            }

            case ColorSpace.Srgb when !isColorFn && missing != 0:
            {
                // CSS Color 4 §16.2.2: rgb() with a missing component serializes as color(srgb ...) so none survives.
                color = new CssColor(ColorSpace.Srgb, Math.Clamp(v[0], 0, 255) / 255, Math.Clamp(v[1], 0, 255) / 255, Math.Clamp(v[2], 0, 255) / 255, Math.Clamp(alpha, 0, 1), missing, false);
                return true;
            }

            case ColorSpace.Srgb when !isColorFn:
            {
                color = new CssColor(ColorSpace.Srgb, Math.Clamp(v[0], 0, 255) / 255, Math.Clamp(v[1], 0, 255) / 255, Math.Clamp(v[2], 0, 255) / 255, Math.Clamp(alpha, 0, 1), (byte)(missing & 8), true);
                return true;
            }

            case ColorSpace.Hsl when missing != 0:
            case ColorSpace.Hwb when missing != 0:
            {
                // §16.2.2: hsl() and hwb() with a missing component keep their own function so none survives.
                color = new CssColor(space, v[0], Math.Max(0, v[1]), Math.Max(0, v[2]), Math.Clamp(alpha, 0, 1), missing, false);
                return true;
            }

            case ColorSpace.Hsl:
            {
                double s = Math.Clamp(v[1], 0, 100);
                double l = Math.Clamp(v[2], 0, 100);
                double[] rgb = ToRgbFromPolar(space, v[0], s, l);
                color = new CssColor(ColorSpace.Srgb, Math.Clamp(rgb[0], 0, 1), Math.Clamp(rgb[1], 0, 1), Math.Clamp(rgb[2], 0, 1), Math.Clamp(alpha, 0, 1), (byte)(missing & 8), true);
                return true;
            }

            case ColorSpace.Hwb:
            {
                // §7: whiteness and blackness are only clamped below at 0; a sum over 100% is normalized to a gray.
                double w = Math.Max(0, v[1]);
                double b = Math.Max(0, v[2]);
                double[] rgb = ToRgbFromPolar(space, v[0], w, b);
                color = new CssColor(ColorSpace.Srgb, Math.Clamp(rgb[0], 0, 1), Math.Clamp(rgb[1], 0, 1), Math.Clamp(rgb[2], 0, 1), Math.Clamp(alpha, 0, 1), (byte)(missing & 8), true);
                return true;
            }

            case ColorSpace.Lch:
            case ColorSpace.Oklch:
                v[2] = ((v[2] % 360) + 360) % 360;
                break;
        }

        if (space is ColorSpace.Lab or ColorSpace.Lch or ColorSpace.Oklab or ColorSpace.Oklch)
        {
            // §9 to §12: lightness is clamped to its range and chroma to be non-negative at parsed-value time; a NaN
            // from math functions becomes 0 and an infinite hue becomes 0 (§4.2, "NaN" and "infinity" in calculations).
            double maxL = space is ColorSpace.Lab or ColorSpace.Lch ? 100 : 1;
            for (int k = 0; k < 3; k++)
            {
                if (double.IsNaN(v[k]))
                {
                    v[k] = 0;
                }
            }

            v[0] = Math.Clamp(v[0], 0, maxL);
            if (space is ColorSpace.Lch or ColorSpace.Oklch)
            {
                v[1] = Math.Max(0, v[1]);
                if (double.IsInfinity(v[2]))
                {
                    v[2] = 0;
                }
            }
        }

        color = new CssColor(space, v[0], v[1], v[2], Math.Clamp(alpha, 0, 1), missing, false);
        return true;
    }

    private static double Finite(double channel) => double.IsFinite(channel) ? channel : Math.Clamp(channel, 0, 255);

    private static double[] ToRgbFromPolar(ColorSpace space, double h, double a, double b) =>
        space == ColorSpace.Hsl ? ColorMath.HslToSrgb(h, a, b) : ColorMath.HwbToSrgb(h, a, b);

    private static bool TryColorSpace(string s, out ColorSpace space)
    {
        switch (s.AsciiLower())
        {
            case "srgb": space = ColorSpace.Srgb; return true;
            case "srgb-linear": space = ColorSpace.SrgbLinear; return true;
            case "display-p3": space = ColorSpace.DisplayP3; return true;
            case "display-p3-linear": space = ColorSpace.DisplayP3Linear; return true;
            case "a98-rgb": space = ColorSpace.A98Rgb; return true;
            case "prophoto-rgb": space = ColorSpace.ProphotoRgb; return true;
            case "rec2020": space = ColorSpace.Rec2020; return true;
            case "xyz":
            case "xyz-d65": space = ColorSpace.XyzD65; return true;
            case "xyz-d50": space = ColorSpace.XyzD50; return true;
            case "hsl": space = ColorSpace.Hsl; return true;
            case "hwb": space = ColorSpace.Hwb; return true;
            case "lab": space = ColorSpace.Lab; return true;
            case "lch": space = ColorSpace.Lch; return true;
            case "oklab": space = ColorSpace.Oklab; return true;
            case "oklch": space = ColorSpace.Oklch; return true;
            default: space = ColorSpace.Srgb; return false;
        }
    }

    private static bool ReadChannel(TokenRange r, int i, ChannelSpec spec, Dictionary<string, double>? symbols, bool legacy, ColorParseOptions opt, out double value, out bool none, out bool percent)
    {
        value = 0;
        none = false;
        percent = false;
        if (r.Kind(i) == CssTokenKind.Ident)
        {
            string id = r.IdentString(i);
            if (id.Equals("none", StringComparison.OrdinalIgnoreCase))
            {
                none = !legacy;
                return !legacy;
            }

            if (symbols is not null && symbols.TryGetValue(id.AsciiLower(), out double sv))
            {
                value = sv;
                none = symbols.ContainsKey("?" + id.AsciiLower());
                return true;
            }

            return false;
        }

        QuantityKinds kinds = QuantityKinds.Number | (spec.IsHue ? QuantityKinds.Angle : QuantityKinds.Percentage);
        if (!CssQuantity.TryParse(r, i, kinds, symbols, out CssQuantity q, out int next) || next != r.Next(i))
        {
            return false;
        }

        if (q.Calc is { } calc)
        {
            // 100% of a channel is a number, so a percentage cannot be added to a length, inside sign() either.
            if (MixesPercentAndLength(calc))
            {
                return false;
            }

            // A calculation that depends on the element (sign() of a font-relative length): the computed value resolves it.
            percent = calc.Dimension == CssDimension.Percent;
            value = calc.Resolve(opt.LengthContext, spec.PercentRef);
        }
        else
        {
            switch (q.Unit)
            {
                case CssUnit.Percent:
                    percent = true;
                    value = q.Value * spec.PercentRef / 100;
                    break;
                case CssUnit.None:
                    value = q.Value;
                    break;
                default:
                    value = q.Value * CssUnits.GetCanonicalFactor(q.Unit);
                    break;
            }
        }

        // CSS Values 4 section 10.9: NaN from a calculation is censored to 0.
        value = double.IsNaN(value) ? 0 : value;
        return true;
    }

    private static bool MixesPercentAndLength(CalcExpression calc)
    {
        foreach (CalcNode node in calc.Nodes)
        {
            if (node.Type.HasPercentHint)
            {
                return true;
            }
        }

        return false;
    }

    private static bool ReadAlpha(TokenRange r, int i, Dictionary<string, double>? symbols, bool legacy, ColorParseOptions opt, out double alpha, out bool none)
    {
        alpha = 1;
        none = false;
        if (r.Kind(i) == CssTokenKind.Ident)
        {
            string id = r.IdentString(i);
            if (id.Equals("none", StringComparison.OrdinalIgnoreCase) && !legacy)
            {
                none = true;
                return true;
            }

            // CSS Color 5 section 4.1: every channel keyword of the origin, alpha included, may stand in any position.
            if (symbols is not null && symbols.TryGetValue(id.AsciiLower(), out double sv))
            {
                alpha = Math.Clamp(sv, 0, 1);
                none = symbols.ContainsKey("?" + id.AsciiLower());
                return true;
            }

            return false;
        }

        if (!CssQuantity.TryParse(r, i, QuantityKinds.Number | QuantityKinds.Percentage, symbols, out CssQuantity q, out _))
        {
            return false;
        }

        if (q.Calc is { } mixed && MixesPercentAndLength(mixed))
        {
            return false;
        }

        double value = q.Calc is { } calc ? calc.Resolve(opt.LengthContext, 1) : q.Unit == CssUnit.Percent ? q.Value / 100 : q.Value;
        alpha = double.IsNaN(value) ? 0 : Math.Clamp(value, 0, 1);
        return true;
    }

    // `deferred` is the computed serialization of a mix that depends on an unknown currentcolor, else null.
    private static bool TryMix(TokenRange inner, ColorParseOptions opt, int depth, out CssColor color, out string? deferred)
    {
        color = default;
        deferred = null;
        var items = new List<int>();
        if (!Split(inner, items))
        {
            return false;
        }

        // Comma-separated groups: an optional "in <space> [<hue> hue]?" (oklab when left out), then "<color> <percentage>?" groups.
        var groups = new List<List<int>> { new() };
        foreach (int it in items)
        {
            if (it == -1)
            {
                groups.Add([]);
            }
            else if (it == -2)
            {
                return false;
            }
            else
            {
                groups[^1].Add(it);
            }
        }

        ColorSpace space = ColorSpace.Oklab;
        int hueMethod = 0;
        if (groups.Count > 1 && groups[0].Count > 0 && inner.IsIdent(groups[0][0], "in"))
        {
            List<int> method = groups[0];
            if (method.Count is not (2 or 4) || inner.Kind(method[1]) != CssTokenKind.Ident || !TryColorSpace(inner.IdentString(method[1]), out space))
            {
                return false;
            }

            if (method.Count == 4)
            {
                if (space is not (ColorSpace.Hsl or ColorSpace.Hwb or ColorSpace.Lch or ColorSpace.Oklch) || !inner.IsIdent(method[3], "hue") || inner.Kind(method[2]) != CssTokenKind.Ident)
                {
                    return false;
                }

                switch (inner.IdentString(method[2]).AsciiLower())
                {
                    case "shorter": hueMethod = 0; break;
                    case "longer": hueMethod = 1; break;
                    case "increasing": hueMethod = 2; break;
                    case "decreasing": hueMethod = 3; break;
                    default: return false;
                }
            }

            groups.RemoveAt(0);
        }

        var colors = new CssColor[groups.Count];
        var percents = new double?[groups.Count];
        double specified = 0;
        int omitted = 0;
        bool unknown = false;
        for (int i = 0; i < colors.Length; i++)
        {
            if (!TryMixOperand(inner, groups[i], opt, depth, out colors[i], out percents[i]))
            {
                return false;
            }

            specified += percents[i] ?? 0;
            omitted += percents[i] is null ? 1 : 0;
            unknown |= colors[i].DependsOnCurrentColor;
        }

        // CSS Color 5 section 3.1: what the percentages leave of 100% is shared by the colors without one; a total below 100% makes the
        // result that much transparent, and percentages that add to 0 mix equal shares.
        double share = omitted > 0 ? Math.Max(0, 100 - specified) / omitted : 0;
        double sum = specified + (share * omitted);
        double alphaMult = sum < 100 ? sum / 100 : 1;

        if (unknown && Current(opt) is null)
        {
            deferred = DeferredColor.Mix(space, hueMethod, colors, percents);
        }

        // Mixed pairwise from the first, each color weighing what it brings against those before it. One color alone is mixed with itself.
        CssColor result = default;
        double weight = 0;
        for (int i = 0; i < colors.Length; i++)
        {
            CssColor next = colors[i];
            if (next.DependsOnCurrentColor)
            {
                next = Current(opt) is { } current ? next.Resolve(current) : next.IsCurrentColor ? CssColor.Transparent : next;
            }

            double own = sum > 0 ? percents[i] ?? share : 1;
            // With nothing to weigh by, each step mixes half and half.
            weight += own;
            double t = sum <= 0 ? 0.5 : weight > 0 ? own / weight : 0;
            if (i == 0)
            {
                result = next;
                if (colors.Length == 1)
                {
                    result = ColorMath.Mix(next, next, 0, space, hueMethod);
                }
            }
            else
            {
                result = ColorMath.Mix(result, next, t, space, hueMethod);
            }
        }

        CssColor m = result;
        if (m.Space is ColorSpace.Hsl or ColorSpace.Hwb && m.MissingMask == 0)
        {
            // Color 5 §3.4: a mix in a legacy polar space is returned in sRGB; with a missing component it keeps its own function, which can say so.
            m = m.ConvertTo(ColorSpace.Srgb);
        }

        color = new CssColor(m.Space, m.C1, m.C2, m.C3, Math.Clamp(m.Alpha * alphaMult, 0, 1), m.MissingMask, false);
        return true;
    }

    private static bool TryMixOperand(TokenRange inner, List<int> group, ColorParseOptions opt, int depth, out CssColor color, out double? percent)
    {
        color = default;
        percent = null;
        if (group.Count is < 1 or > 2)
        {
            return false;
        }

        int colorIdx = -1;
        foreach (int g in group)
        {
            if (inner.Kind(g) == CssTokenKind.Function && CalcParser.IsMathFunctionName(inner.Name(g, out _)))
            {
                // A math function is a <percentage> operand when it computes to one (Color 5 section 3.1 takes <percentage [0,100]>; Values 4 section 10.12
                // clamps a calculation to the range instead of rejecting it).
                if (percent is not null
                    || !CssQuantity.TryParse(inner, g, QuantityKinds.Percentage, null, out CssQuantity pq, out _)
                    || (pq.Calc is null && pq.Unit != CssUnit.Percent))
                {
                    return false;
                }

                double share = pq.Calc is { } calc ? calc.Resolve(opt.LengthContext, 100) : pq.Value;
                percent = double.IsNaN(share) ? 0 : Math.Clamp(share, 0, 100);
            }
            else if (inner.Kind(g) == CssTokenKind.Percentage)
            {
                if (percent is not null)
                {
                    return false;
                }

                double pv = inner.Number(g);
                if (pv is < 0 or > 100)
                {
                    return false;
                }

                percent = pv;
            }
            else if (colorIdx < 0)
            {
                colorIdx = g;
            }
            else
            {
                return false;
            }
        }

        if (colorIdx < 0)
        {
            return false;
        }

        return TryParseAt(inner, colorIdx, opt, depth + 1, out color, out _);
    }
}

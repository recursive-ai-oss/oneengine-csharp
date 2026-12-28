using System;
using System.Collections.Generic;
using RecursiveAI.OneHtml.Css;
using OneRender.Style;

namespace RecursiveAI.OneEngine;

// A property is added in two places of one file: its member in the record, with the initial value, and its definition
// below. Keyword: one word of a list, the list in the enum's order (or, for a byte, the value being the word's index).
// Value: parsed to what it computes to. Define: parsed once, then computed for each element.

public sealed partial record InheritedStyle
{
    /// <summary><c>visibility</c>.</summary>
    public VisibilityKind Visibility { get; internal set; }

    /// <summary><c>pointer-events</c>.</summary>
    public PointerEventsKind PointerEvents { get; internal set; }

    /// <summary><c>cursor</c>'s keyword.</summary>
    public CursorKind Cursor { get; internal set; }

    /// <summary><c>cursor</c>'s first image, as written, or null.</summary>
    public string? CursorUrl { get; internal set; }

    /// <summary>True if the first cursor image has a hotspot.</summary>
    public bool CursorHasHotspot { get; internal set; }

    /// <summary>The hotspot's x.</summary>
    public float CursorHotspotX { get; internal set; }

    /// <summary>The hotspot's y.</summary>
    public float CursorHotspotY { get; internal set; }

    /// <summary><c>color-scheme</c>.</summary>
    public ColorSchemes ColorScheme { get; internal set; }

    /// <summary>The used color scheme is dark.</summary>
    public bool DarkScheme { get; internal set; }

    /// <summary><c>accent-color</c>, when it is not <c>auto</c>.</summary>
    public ColorValue AccentColor { get; internal set; }

    /// <summary><c>accent-color: auto</c>.</summary>
    public bool AccentColorAuto { get; internal set; } = true;

    /// <summary><c>caret-color</c>, when it is not <c>auto</c>.</summary>
    public ColorValue CaretColor { get; internal set; }

    /// <summary><c>caret-color: auto</c>.</summary>
    public bool CaretColorAuto { get; internal set; } = true;

    /// <summary><c>scrollbar-color: auto</c>.</summary>
    public bool ScrollbarColorAuto { get; internal set; } = true;

    /// <summary>The thumb color of <c>scrollbar-color</c>.</summary>
    public ColorValue ScrollbarThumbColor { get; internal set; }

    /// <summary>The track color of <c>scrollbar-color</c>.</summary>
    public ColorValue ScrollbarTrackColor { get; internal set; }

    /// <summary><c>list-style-type</c>: a counter style's name, a <c>symbols()</c> function or a string.</summary>
    public string ListStyleType { get; internal set; } = "disc";

    /// <summary>True if <see cref="ListStyleType"/> is a string.</summary>
    public bool ListStyleTypeIsString { get; internal set; }

    /// <summary><c>list-style-position</c>.</summary>
    public ListStylePositionKind ListStylePosition { get; internal set; }

    /// <summary><c>quotes</c>: <c>auto</c>, <c>none</c>, or the strings separated by U+0001.</summary>
    public string Quotes { get; internal set; } = "auto";

    /// <summary><c>border-collapse</c>.</summary>
    public BorderCollapseKind BorderCollapse { get; internal set; }

    /// <summary>The horizontal <c>border-spacing</c> in px.</summary>
    public double BorderSpacingH { get; internal set; }

    /// <summary>The vertical <c>border-spacing</c> in px.</summary>
    public double BorderSpacingV { get; internal set; }

    /// <summary><c>caption-side</c>.</summary>
    public CaptionSideKind CaptionSide { get; internal set; }

    /// <summary><c>empty-cells</c>.</summary>
    public EmptyCellsKind EmptyCells { get; internal set; }

    /// <summary><c>orphans</c>.</summary>
    public int Orphans { get; internal set; } = 2;

    /// <summary><c>widows</c>.</summary>
    public int Widows { get; internal set; } = 2;

    /// <summary><c>image-rendering</c>: 0 auto, then smooth, high-quality, crisp-edges, pixelated.</summary>
    public byte ImageRendering { get; internal set; }

    /// <summary><c>image-orientation: none</c>.</summary>
    public bool ImageOrientationNone { get; internal set; }

    /// <summary><c>direction</c>.</summary>
    public DirectionKind Direction { get; internal set; }

    /// <summary><c>writing-mode</c>.</summary>
    public WritingModeKind WritingMode { get; internal set; }

    /// <summary><c>text-orientation</c>.</summary>
    public TextOrientationKind TextOrientation { get; internal set; }

    /// <summary><c>text-combine-upright</c>.</summary>
    public TextCombineKind TextCombineUpright { get; internal set; }

    /// <summary><c>forced-color-adjust</c>: 0 auto, 1 none, 2 preserve-parent-color.</summary>
    public byte ForcedColorAdjust { get; internal set; }

    /// <summary><c>print-color-adjust: exact</c>.</summary>
    public bool PrintColorExact { get; internal set; }

    /// <summary><c>interactivity: inert</c>.</summary>
    public bool InteractivityInert { get; internal set; }
}

public static partial class StyleProperties
{
    static partial void AddInherited(List<StyleProperty> to)
    {
        GroupAccess<InheritedStyle> g = Groups.Inherited;
        to.AddRange([
            g.Keyword("visibility", Dirt.Paint | Dirt.Accessibility, s => s.Visibility, (s, v) => s.Visibility = v, ["visible", "hidden", "collapse"]),
            g.Keyword("pointer-events", Dirt.None, s => s.PointerEvents, (s, v) => s.PointerEvents = v, ["auto", "none"]),
            g.Keyword("list-style-position", Dirt.Boxes, s => s.ListStylePosition, (s, v) => s.ListStylePosition = v, ["outside", "inside"]),
            g.Keyword("border-collapse", Dirt.Layout, s => s.BorderCollapse, (s, v) => s.BorderCollapse = v, ["separate", "collapse"]),
            g.Keyword("caption-side", Dirt.Layout, s => s.CaptionSide, (s, v) => s.CaptionSide = v, ["top", "bottom"]),
            g.Keyword("empty-cells", Dirt.Paint, s => s.EmptyCells, (s, v) => s.EmptyCells = v, ["show", "hide"]),
            g.Keyword("direction", Dirt.Layout, s => s.Direction, (s, v) => s.Direction = v, ["ltr", "rtl"]),
            g.Keyword("writing-mode", Dirt.Boxes | Dirt.Layout, s => s.WritingMode, (s, v) => s.WritingMode = v,
                ["horizontal-tb", "vertical-rl", "vertical-lr", "sideways-rl", "sideways-lr"], StyleOrder.Mode),
            g.Keyword("text-orientation", Dirt.Layout, s => s.TextOrientation, (s, v) => s.TextOrientation = v, ["mixed", "upright", "sideways"], StyleOrder.Mode),
            Index(g, "image-rendering", Dirt.Paint, s => s.ImageRendering, (s, v) => s.ImageRendering = v, ["auto", "smooth", "high-quality", "crisp-edges", "pixelated"]),
            Index(g, "forced-color-adjust", Dirt.Paint, s => s.ForcedColorAdjust, (s, v) => s.ForcedColorAdjust = v, ["auto", "none", "preserve-parent-color"]),
            Flag(g, "image-orientation", Dirt.Layout, s => s.ImageOrientationNone, (s, v) => s.ImageOrientationNone = v, "from-image", "none"),
            Flag(g, "print-color-adjust", Dirt.Paint, s => s.PrintColorExact, (s, v) => s.PrintColorExact = v, "economy", "exact"),
            Flag(g, "interactivity", Dirt.Accessibility, s => s.InteractivityInert, (s, v) => s.InteractivityInert = v, "auto", "inert"),
            PositiveInteger(g, "orphans", s => s.Orphans, (s, v) => s.Orphans = v),
            PositiveInteger(g, "widows", s => s.Widows, (s, v) => s.Widows = v),

            g.Value("text-combine-upright", Dirt.Layout, s => s.TextCombineUpright, (s, v) => s.TextCombineUpright = v,
                (ComponentValueList v, out TextCombineKind k) =>
                {
                    k = StyleParsing.IsWord(v, "all") ? TextCombineKind.All : TextCombineKind.None;
                    return k == TextCombineKind.All || StyleParsing.IsWord(v, "none");
                },
                k => k == TextCombineKind.None ? "none" : "all"),

            // CSS Color Adjust 1 §2.2: every color keyword and light-dark() reads the used scheme, so this is first.
            g.Define<ColorSchemes, (ColorSchemes, bool)>("color-scheme", Dirt.Paint, s => (s.ColorScheme, s.DarkScheme), (s, v) => (s.ColorScheme, s.DarkScheme) = v,
                ParseColorScheme,
                (b, v) => (v, (v & ColorSchemes.Dark) != 0 && ((v & ColorSchemes.Light) == 0 || b.Environment.PrefersDark)),
                (v, _) => ColorSchemeText(v.Item1),
                StyleOrder.Scheme),

            AutoColor(g, "accent-color", s => (s.AccentColor, s.AccentColorAuto), (s, v) => (s.AccentColor, s.AccentColorAuto) = v),
            AutoColor(g, "caret-color", s => (s.CaretColor, s.CaretColorAuto), (s, v) => (s.CaretColor, s.CaretColorAuto) = v),

            g.Define("scrollbar-color", Dirt.Paint,
                s => (s.ScrollbarColorAuto, s.ScrollbarThumbColor, s.ScrollbarTrackColor),
                (s, v) => (s.ScrollbarColorAuto, s.ScrollbarThumbColor, s.ScrollbarTrackColor) = v,
                (ComponentValueList v, out (bool Auto, SpecifiedColor Thumb, SpecifiedColor Track) c) =>
                {
                    c = (true, default, default);
                    if (StyleParsing.IsWord(v, "auto"))
                    {
                        return true;
                    }

                    List<ComponentValue> parts = StyleParsing.Parts(v);
                    if (parts.Count != 2 || !StyleParsing.Color(StyleParsing.ListOf(parts[0]), out SpecifiedColor thumb) || !StyleParsing.Color(StyleParsing.ListOf(parts[1]), out SpecifiedColor track))
                    {
                        return false;
                    }

                    c = (false, thumb, track);
                    return true;
                },
                (b, c) => c.Auto ? (true, default, default) : (false, StyleParsing.Compute(b, c.Thumb), StyleParsing.Compute(b, c.Track)),
                (v, _) => v.Item1 ? "auto" : v.Item2.ToCss() + " " + v.Item3.ToCss()),

            g.Value("list-style-type", Dirt.Boxes, s => (s.ListStyleType, s.ListStyleTypeIsString), (s, v) => (s.ListStyleType, s.ListStyleTypeIsString) = v,
                (ComponentValueList v, out (string Name, bool IsString) t) =>
                {
                    t = default;
                    if (!StyleParsing.Single(v, out ComponentValue p))
                    {
                        return false;
                    }

                    if (p.Kind == ComponentValueKind.Function && p.IsFunctionNamed("symbols"))
                    {
                        t = (p.Raw.ToString(), false);
                        return true;
                    }

                    if (!StyleParsing.IsIdent(p) && !StyleParsing.IsString(p))
                    {
                        return false;
                    }

                    t = (p.Token.Value, StyleParsing.IsString(p));
                    return true;
                },
                t => t.Item2 ? StyleParsing.Quote(t.Item1) : t.Item1),

            g.Value("quotes", Dirt.Boxes, s => s.Quotes, (s, v) => s.Quotes = v, ParseQuotes, QuotesText),

            g.Define("border-spacing", Dirt.Layout, s => (s.BorderSpacingH, s.BorderSpacingV), (s, v) => (s.BorderSpacingH, s.BorderSpacingV) = v,
                (ComponentValueList v, out (CssQuantity H, CssQuantity V) q) =>
                {
                    q = default;
                    List<ComponentValue> parts = StyleParsing.Parts(v);
                    const QuantityKinds Kinds = QuantityKinds.Length | QuantityKinds.NonNegative;
                    if (parts.Count is < 1 or > 2 || !CssQuantity.TryParse(StyleParsing.ListOf(parts[0]), Kinds, out CssQuantity h))
                    {
                        return false;
                    }

                    CssQuantity second = h;
                    if (parts.Count == 2 && !CssQuantity.TryParse(StyleParsing.ListOf(parts[1]), Kinds, out second))
                    {
                        return false;
                    }

                    q = (h, second);
                    return true;
                },
                (b, q) =>
                {
                    LengthContext c = b.Lengths;
                    return (StyleParsing.ToLength(q.H, in c, true).Value, StyleParsing.ToLength(q.V, in c, true).Value);
                },
                (v, _) => v.Item1 == v.Item2 ? StyleParsing.Px(v.Item1) : StyleParsing.Px(v.Item1) + " " + StyleParsing.Px(v.Item2)),

            g.Value("cursor", Dirt.None,
                s => (s.Cursor, s.CursorUrl, s.CursorHasHotspot, s.CursorHotspotX, s.CursorHotspotY),
                (s, v) => (s.Cursor, s.CursorUrl, s.CursorHasHotspot, s.CursorHotspotX, s.CursorHotspotY) = v,
                ParseCursor, CursorText),
        ]);
    }

    // A keyword kept as its place in the list.
    private static StyleProperty Index<TGroup>(GroupAccess<TGroup> g, string name, Dirt dirt, Func<TGroup, byte> get, Action<TGroup, byte> set, string[] words)
        where TGroup : class =>
        g.Value(name, dirt, get, set,
            (ComponentValueList v, out byte k) =>
            {
                int i = StyleParsing.Word(v, words);
                k = (byte)Math.Max(i, 0);
                return i >= 0;
            },
            k => words[k]);

    // One of two keywords; true for the second.
    private static StyleProperty Flag<TGroup>(GroupAccess<TGroup> g, string name, Dirt dirt, Func<TGroup, bool> get, Action<TGroup, bool> set, string off, string on)
        where TGroup : class =>
        g.Value(name, dirt, get, set,
            (ComponentValueList v, out bool f) =>
            {
                f = StyleParsing.IsWord(v, on);
                return f || StyleParsing.IsWord(v, off);
            },
            f => f ? on : off);

    private static StyleProperty PositiveInteger(GroupAccess<InheritedStyle> g, string name, Func<InheritedStyle, int> get, Action<InheritedStyle, int> set) =>
        g.Value(name, Dirt.Layout, get, set,
            (ComponentValueList v, out int n) =>
            {
                n = 0;
                if (!CssQuantity.TryParse(v, QuantityKinds.Number | QuantityKinds.IntegerOnly, out CssQuantity q))
                {
                    return false;
                }

                n = (int)Math.Clamp(Math.Floor(q.Resolve(LengthContext.Default) + 0.5), q.Calc is null ? 0 : 1, int.MaxValue);
                return n >= 1;
            },
            StyleParsing.Invariant);

    // auto | <color>; currentcolor stays as the keyword.
    private static StyleProperty AutoColor(GroupAccess<InheritedStyle> g, string name, Func<InheritedStyle, (ColorValue, bool)> get, Action<InheritedStyle, (ColorValue, bool)> set) =>
        g.Define(name, Dirt.Paint, get, set,
            (ComponentValueList v, out (bool Auto, SpecifiedColor Color) c) =>
            {
                c = (true, default);
                if (StyleParsing.IsWord(v, "auto"))
                {
                    return true;
                }

                bool ok = StyleParsing.Color(v, out SpecifiedColor color);
                c = (false, color);
                return ok;
            },
            (b, c) => c.Auto ? (default, true) : (StyleParsing.Compute(b, c.Color), false),
            (v, _) => v.Item2 ? "auto" : v.Item1.ToCss(),
            StyleOrder.Rest);

    private static bool ParseColorScheme(ComponentValueList v, out ColorSchemes result)
    {
        result = default;
        if (StyleParsing.IsWord(v, "normal"))
        {
            return true;
        }

        var schemes = ColorSchemes.Normal;
        int only = 0;
        bool any = false;
        foreach (ComponentValue p in StyleParsing.Parts(v))
        {
            if (!StyleParsing.IsIdent(p) || p.Raw.Equals("normal", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            if (p.Raw.Equals("only", StringComparison.OrdinalIgnoreCase))
            {
                only++;
                continue;
            }

            any = true;
            schemes |= p.Raw.Equals("light", StringComparison.OrdinalIgnoreCase) ? ColorSchemes.Light
                : p.Raw.Equals("dark", StringComparison.OrdinalIgnoreCase) ? ColorSchemes.Dark
                : ColorSchemes.Normal;
        }

        result = schemes | (only == 1 ? ColorSchemes.Only : ColorSchemes.Normal);
        return any && only <= 1;
    }

    private static string ColorSchemeText(ColorSchemes s)
    {
        string words = (s & ColorSchemes.Light) != 0 ? ((s & ColorSchemes.Dark) != 0 ? "light dark" : "light") : (s & ColorSchemes.Dark) != 0 ? "dark" : "normal";
        return (s & ColorSchemes.Only) != 0 && words != "normal" ? words + " only" : words;
    }

    private static bool ParseQuotes(ComponentValueList v, out string quotes)
    {
        quotes = "auto";
        if (StyleParsing.Single(v, out ComponentValue one) && StyleParsing.IsIdent(one))
        {
            quotes = StyleParsing.IsWord(v, "none") ? "none" : "auto";
            return StyleParsing.IsWord(v, "none") || StyleParsing.IsWord(v, "auto");
        }

        List<ComponentValue> parts = StyleParsing.Parts(v);
        if (parts.Count == 0 || parts.Count > 64 || (parts.Count & 1) != 0 || !parts.TrueForAll(StyleParsing.IsString))
        {
            return false;
        }

        quotes = string.Join('\u0001', parts.ConvertAll(p => p.Token.Value));
        return true;
    }

    private static string QuotesText(string quotes)
    {
        if (quotes is "auto" or "none")
        {
            return quotes;
        }

        string[] strings = quotes.Split('\u0001');
        return string.Join(' ', Array.ConvertAll(strings, StyleParsing.Quote));
    }

    // [ url [x y]?, ]* keyword
    private static bool ParseCursor(ComponentValueList v, out (CursorKind, string?, bool, float, float) cursor)
    {
        cursor = default;
        string? url = null;
        bool hasHotspot = false;
        float x = 0, y = 0;
        var segment = new List<ComponentValue>(3);
        int images = 0;
        foreach (ComponentValue p in StyleParsing.Parts(v))
        {
            if (p.Kind != ComponentValueKind.Token || p.Token.Kind != CssTokenKind.Comma)
            {
                segment.Add(p);
                continue;
            }

            if (segment.Count is not (1 or 3) || !CursorImage(segment[0], out string image) || images == 16)
            {
                return false;
            }

            if (segment.Count == 3)
            {
                if (!StyleParsing.Number(StyleParsing.ListOf(segment[1]), out double hx) || !StyleParsing.Number(StyleParsing.ListOf(segment[2]), out double hy))
                {
                    return false;
                }

                if (images == 0)
                {
                    (hasHotspot, x, y) = (true, (float)hx, (float)hy);
                }
            }

            url ??= image;
            images++;
            segment.Clear();
        }

        int k = segment.Count == 1 ? StyleParsing.Word(segment[0], CursorWords.All) : -1;
        if (k < 0)
        {
            return false;
        }

        cursor = ((CursorKind)k, url, hasHotspot, x, y);
        return true;
    }

    private static bool CursorImage(ComponentValue p, out string url)
    {
        url = "";
        if (p.Kind == ComponentValueKind.Token && p.Token.Kind == CssTokenKind.Url)
        {
            url = p.Token.Value;
            return true;
        }

        if (p.Kind == ComponentValueKind.Function && p.IsFunctionNamed("url"))
        {
            foreach (ComponentValue a in p.Children)
            {
                if (StyleParsing.IsString(a))
                {
                    url = a.Token.Value;
                    return true;
                }
            }
        }

        return false;
    }

    private static string CursorText((CursorKind, string?, bool, float, float) v)
    {
        (CursorKind kind, string? url, bool hotspot, float x, float y) = v;
        string word = CursorWords.All[(int)kind];
        return url is null ? word
            : "url(" + StyleParsing.Quote(url) + ")" + (hotspot ? " " + StyleParsing.Number(x) + " " + StyleParsing.Number(y) : "") + ", " + word;
    }
}

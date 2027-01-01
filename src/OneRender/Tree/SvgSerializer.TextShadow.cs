using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using OneRender.Style;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Css;

namespace OneRender.Tree;

// CSS Text Decoration 4 §5: a text shadow is the text painted again, fill, stroke and dashes, in the shadow's color and under the
// text. An unblurred shadow is written into the markup that way, so its edges are exactly those of the text. A blurred one, or text
// with an effect that applies to it as a whole, is left to the renderer.
internal static partial class SvgSerializer
{
    private const int MaxTextShadows = 8;
    private const double MaxOffset = 1e6;

    private static readonly int TextShadowId = PropertyIds.Get("text-shadow"), FillId = PropertyIds.Get("fill"), StrokeId = PropertyIds.Get("stroke"),
        FillOpacityId = PropertyIds.Get("fill-opacity"), StrokeOpacityId = PropertyIds.Get("stroke-opacity");

    // Declarations that apply to the element as one picture, shadow included; a copy of its own would apply them apart.
    private static readonly string[] WholeEffects = ["clip-path", "filter", "mask", "mix-blend-mode", "opacity", "transform", "translate", "rotate", "scale"];

    private readonly record struct CopiedShadow(double X, double Y, string Color);

    /// <summary>The unblurred shadows of a text element that can be written as copies of it, first on top; null otherwise.</summary>
    private static CopiedShadow[]? ShadowCopies(Node text, ComputedStyle style, StyleSource styles, bool dark, SvgLengthEnv? lengths)
    {
        if (text.LocalName != "text" || text.Parent.LocalName is "text" or "tspan" or "textPath"
            || style.GetValue(TextShadowId) is not { IsInitial: false } value || ParseCopies(value.Text, style, dark, lengths) is not { } shadows
            || HasWholeEffect(text, style) || !PaintsSolid(text, style, styles))
        {
            return null;
        }

        // The text's own content may declare neither another shadow nor an effect.
        var pending = new Stack<Node>();
        pending.Push(text);
        int seen = 0;
        while (pending.Count > 0)
        {
            for (Node child = pending.Pop().FirstChild; !child.IsNull; child = child.NextSibling)
            {
                if (child.Kind != NodeKind.Element)
                {
                    continue;
                }

                if (++seen > MaxNodes || child.LocalName == "text")
                {
                    return null;
                }

                ComputedStyle? own = styles.GetStyle(child);
                if (own is null || own.IsDeclared(TextShadowId) || HasWholeEffect(child, own) || !PaintsSolid(child, own, styles))
                {
                    return null;
                }

                pending.Push(child);
            }
        }

        return shadows;
    }

    // A shadow has the alpha of what it is cast by, which a copy in one color only has when every paint is opaque or none.
    private static bool PaintsSolid(Node element, ComputedStyle style, StyleSource styles) =>
        IsSolid(PaintValue(element, styles, FillId, "fill"), style) && IsSolid(PaintValue(element, styles, StrokeId, "stroke"), style)
        && IsOne(PaintValue(element, styles, FillOpacityId, "fill-opacity")) && IsOne(PaintValue(element, styles, StrokeOpacityId, "stroke-opacity"));

    private static bool IsOne(string? opacity) =>
        opacity is null || opacity == "100%" || (double.TryParse(opacity, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) && value >= 1);

    private static bool IsSolid(string? paint, ComputedStyle style) =>
        paint is null || paint.Equals("none", StringComparison.OrdinalIgnoreCase)
        || (CssColor.TryParse(paint, out CssColor color) && (color.IsCurrentColor ? style.Color.Alpha : color.Alpha) >= 1);

    private static bool HasWholeEffect(Node element, ComputedStyle style)
    {
        foreach (string name in WholeEffects)
        {
            if (element.HasAttribute(name) || style.IsDeclared(PropertyIds.Get(name)))
            {
                return true;
            }
        }

        return false;
    }

    private static CopiedShadow[]? ParseCopies(string text, ComputedStyle style, bool dark, SvgLengthEnv? lengths)
    {
        if (text.Length > 512 || text.Trim() is "none" or "")
        {
            return null;
        }

        var shadows = new List<CopiedShadow>();
        CssColor current = style.Color;
        Span<double> numbers = stackalloc double[3];
        foreach (string item in SplitOutsideParentheses(text, ','))
        {
            CssColor color = default;
            bool colored = false;
            numbers.Clear();
            int count = 0;
            foreach (string part in SplitOutsideParentheses(item, ' '))
            {
                if (TryPixels(part, style, lengths, out double px))
                {
                    if (count == numbers.Length)
                    {
                        return null;
                    }

                    numbers[count++] = px;
                }
                else if (!colored && CssColor.TryParse(part, out color, dark ? DarkOptions : ColorParseOptions.Default))
                {
                    colored = true;
                }
                else
                {
                    return null;
                }
            }

            if (count < 2 || numbers[2] != 0 || shadows.Count == MaxTextShadows)
            {
                return null;
            }

            if (!colored || color.IsCurrentColor)
            {
                color = current;
            }
            else if (color.DependsOnCurrentColor)
            {
                color = color.Resolve(current);
            }

            shadows.Add(new CopiedShadow(numbers[0], numbers[1], Rgb(ToColorValue(in color, dark))));
        }

        return shadows.Count == 0 ? null : [.. shadows];
    }

    private static bool TryPixels(string part, ComputedStyle style, SvgLengthEnv? lengths, out double px)
    {
        // Backgrounds 3 section 7.2: an offset is a length, and only zero may leave out its unit.
        if (double.TryParse(part, NumberStyles.Float, CultureInfo.InvariantCulture, out px))
        {
            return px == 0;
        }

        string text = lengths?.Lower(part, style.FontSizePx) ?? part;
        ReadOnlySpan<char> number = text.EndsWith("px", StringComparison.OrdinalIgnoreCase) ? text.AsSpan(0, text.Length - 2) : text;
        if (!double.TryParse(number, NumberStyles.Float, CultureInfo.InvariantCulture, out px) || !double.IsFinite(px))
        {
            return false;
        }

        px = Math.Clamp(px, -MaxOffset, MaxOffset);
        return true;
    }

    private static List<string> SplitOutsideParentheses(string text, char separator)
    {
        var parts = new List<string>();
        int depth = 0, start = 0;
        for (int i = 0; i <= text.Length; i++)
        {
            char c = i < text.Length ? text[i] : separator;
            if (c == '(')
            {
                depth++;
            }
            else if (c == ')')
            {
                depth--;
            }
            else if (depth <= 0 && (c == separator || (separator == ' ' && char.IsWhiteSpace(c))))
            {
                if (text.AsSpan(start, i - start).Trim().Length > 0)
                {
                    parts.Add(text[start..i].Trim());
                }

                start = i + 1;
            }
        }

        return parts;
    }

    private static string? Trailer(string? offsetTransform, string? shadow) =>
        offsetTransform is null ? shadow : shadow is null ? "transform-origin:0 0" : "transform-origin:0 0;" + shadow;

    // The declarations that repaint one element of a shadow's copy: what it paints, it paints in the shadow's color.
    private static string ShadowPaint(Node element, StyleSource styles, string color) =>
        "fill:" + (PaintsNothing(element, styles, FillId, "fill", initiallyNone: false) ? "none" : color)
        + " !important;stroke:" + (PaintsNothing(element, styles, StrokeId, "stroke", initiallyNone: true) ? "none" : color)
        + " !important;color:" + color + " !important;pointer-events:none;text-shadow:none";

    private static bool PaintsNothing(Node element, StyleSource styles, int id, string name, bool initiallyNone) =>
        PaintValue(element, styles, id, name) is { } value ? value.Equals("none", StringComparison.OrdinalIgnoreCase) : initiallyNone;

    // fill and stroke inherit: the nearest element that declares one decides. Null when none does.
    private static string? PaintValue(Node element, StyleSource styles, int id, string name)
    {
        int steps = 0;
        for (Node e = element; !e.IsNull && e.Kind == NodeKind.Element && e.Namespace == ElementNamespace.Svg && steps++ < 256; e = e.Parent)
        {
            ComputedStyle? style = styles.GetStyle(e);
            string? value = style is not null && style.IsDeclared(id) && style.GetValue(id) is { IsInitial: false } v ? v.Text : e.GetAttribute(name);
            if (value is not null && !value.Trim().Equals("inherit", StringComparison.OrdinalIgnoreCase))
            {
                return value.Trim();
            }
        }

        return null;
    }

    // Writes the copies, the last shadow first, each moved by its offset.
    private static bool AppendShadowCopies(StringBuilder sb, Node text, CopiedShadow[] shadows, StyleSource styles, ColorValue rootColor, bool dark, SvgLengthEnv? lengths,
        Func<Node, ComputedStyle>? cascade, Func<Node, StyledTree.SvgMotionState?>? animated, Func<Node, Animation.Smil.SmilOverride?>? smil)
    {
        var copy = new StringBuilder();
        for (int i = shadows.Length - 1; i >= 0; i--)
        {
            CopiedShadow shadow = shadows[i];
            if (Serialize(text, copy, styles, rootColor, dark, lengths: lengths, referenced: true, shadowColor: shadow.Color, cascade: cascade, animated: animated, smil: smil) is not { } markup
                || sb.Length + markup.Length > MaxChars)
            {
                return false;
            }

            sb.Append(CultureInfo.InvariantCulture, $"<g {HtmlFrontEnd.SvgCopyMarker}=\"\" transform=\"translate({shadow.X} {shadow.Y})\">").Append(markup).Append("</g>");
        }

        return true;
    }
}

using System;
using System.Globalization;
using RecursiveAI.OneHtml.Css;

namespace OneRender.Style;

// The permission elements' limits on computed values (WICG Page Embedded Permission Control section 3.2.3): a page styles the
// button, but cannot make its label unreadable or stretch it into something else. A user agent sheet cannot say this, since it
// bounds whatever the author's declarations computed to.
internal sealed partial class StyleComputer
{
    private const double MinimumBorderContrast = 3;

    internal static bool IsPermissionElement(string localName) =>
        localName is "geolocation" or "usermedia" or "camera" or "microphone" or "install";

    /// <summary>The style <paramref name="id"/> with a permission element's limits applied.</summary>
    internal static StyleId BoundPermissionElement(StyleTable table, StyleId id)
    {
        ref readonly ComputedValues held = ref table[id];
        if (held.Ext.PermissionBounds)
        {
            return id;
        }

        ComputedValues v = held;
        new StyleComputer().ApplyPermissionBounds(ref v);
        return table.Derive(id, in v);
    }

    private void ApplyPermissionBounds(ref ComputedValues v)
    {
        double em = v.FontSize;
        v.Ext.PermissionBounds = true;
        v.FontWeight = Math.Max(v.FontWeight, 200);
        if (v.FontStyle == FontStyleKind.Oblique)
        {
            v.FontStyle = FontStyleKind.Normal;
        }

        v.WordSpacing = Held(v.WordSpacing, 0, 0.5 * em, em);
        v.LetterSpacing = Held(v.LetterSpacing, -0.05 * em, 0.2 * em, em);
        v.Ext.LetterSpacingRelative = false;
        foreach (ShadowSpec shadow in v.BoxShadow.Items)
        {
            if (shadow.Inset)
            {
                v.BoxShadow = ShadowList.None;
                break;
            }
        }

        // An outline drawn inwards would cross the label out.
        v.OutlineOffset = Math.Max(v.OutlineOffset, 0);

        bool autoHeight = v.Height.IsAuto, autoWidth = v.Width.IsAuto;
        v.MinHeight = Length.FromPx(v.MinHeight.IsPx ? Math.Clamp(v.MinHeight.Value, em, 3 * em) : em);
        v.MaxHeight = Length.FromPx(v.MaxHeight.IsPx ? Math.Clamp(v.MaxHeight.Value, em, 3 * em) : 3 * em);

        // The widths are bounded by the label's own width, which only layout knows.
        v.MinWidth = FitContentBounds(v.MinWidth);
        if (!HasContrastingBorder(in v))
        {
            v.MaxWidth = v.MaxWidth.IsPx ? FitContentBounds(v.MaxWidth) : Parsed("calc-size(fit-content, size * 3)", v.MaxWidth);
        }

        // A size that follows from the content takes a bounded padding, the same on both sides.
        if (autoHeight)
        {
            v.PaddingTop = v.PaddingBottom = Smaller(v.PaddingTop, Px(em));
        }

        if (autoWidth)
        {
            v.PaddingLeft = v.PaddingRight = Smaller(v.PaddingLeft, Px(5 * em));
        }

        v.BorderTopLeftRadius = Bounded(v.BorderTopLeftRadius);
        v.BorderTopRightRadius = Bounded(v.BorderTopRightRadius);
        v.BorderBottomRightRadius = Bounded(v.BorderBottomRightRadius);
        v.BorderBottomLeftRadius = Bounded(v.BorderBottomLeftRadius);

        CornerRadius Bounded(CornerRadius r) => new(Smaller(r.Horizontal, "25%"), Smaller(r.Vertical, "50%"));
    }

    // A percentage or a calculation with one is taken against the font size and bounded like a length: none gets past the limits.
    private static Length Held(Length value, double min, double max, double em) =>
        value.Kind is LengthKind.Px or LengthKind.Percent or LengthKind.Calc ? Length.FromPx(Math.Clamp(value.Resolve(em), min, max)) : value;

    private static string Px(double value) => value.ToString("0.######", CultureInfo.InvariantCulture) + "px";

    private Length FitContentBounds(Length declared) =>
        declared.IsPx
            ? Parsed("calc-size(fit-content, min(max(size, " + Px(declared.Value) + "), size * 3))", declared)
            : Parsed("calc-size(fit-content, size)", declared);

    private Length Smaller(Length value, string bound)
    {
        if (value.IsPx && value.Value == 0)
        {
            return value;
        }

        if (value.IsPx && bound.EndsWith("px", StringComparison.Ordinal))
        {
            return Length.FromPx(Math.Min(value.Value, double.Parse(bound.AsSpan(0, bound.Length - 2), CultureInfo.InvariantCulture)));
        }

        return Parsed("min(" + value.ToCss() + ", " + bound + ")", value);
    }

    private Length Parsed(string text, Length otherwise)
    {
        LengthContext context = LengthContext.Default;
        return Len(CssTree.ParseComponentValueList(text).Values, LengthAllow.Percent | LengthAllow.Sizing, in context, out Length parsed) ? parsed : otherwise;
    }

    private static bool HasContrastingBorder(in ComputedValues v)
    {
        ColorValue color = v.Color, background = v.BackgroundColor.Resolve(color);
        return Stands(v.BorderTopWidth, v.BorderTopStyle, v.BorderTopColor.Resolve(color), background)
            && Stands(v.BorderRightWidth, v.BorderRightStyle, v.BorderRightColor.Resolve(color), background)
            && Stands(v.BorderBottomWidth, v.BorderBottomStyle, v.BorderBottomColor.Resolve(color), background)
            && Stands(v.BorderLeftWidth, v.BorderLeftStyle, v.BorderLeftColor.Resolve(color), background);

        // Wide enough, opaque and unlike the background (the WCAG contrast ratio, with a see-through background taken over white).
        static bool Stands(double width, BorderStyleKind style, ColorValue border, ColorValue background)
        {
            if (width < 1 || style is BorderStyleKind.None or BorderStyleKind.Hidden || border.A < 1)
            {
                return false;
            }

            double a = Luminance(border.R, border.G, border.B);
            float alpha = background.A, rest = 1 - alpha;
            double b = Luminance((background.R * alpha) + rest, (background.G * alpha) + rest, (background.B * alpha) + rest);
            return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05) >= MinimumBorderContrast;
        }

        static double Luminance(float r, float g, float b)
        {
            static double Linear(float c) => c <= 0.04045f ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
            return (0.2126 * Linear(r)) + (0.7152 * Linear(g)) + (0.0722 * Linear(b));
        }
    }
}

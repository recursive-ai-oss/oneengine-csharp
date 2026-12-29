using System.Buffers;

namespace OneRender;

/// <summary>A viewport: a size in CSS px and the device pixels per CSS px.</summary>
/// <param name="Width">The width in CSS px.</param>
/// <param name="Height">The height in CSS px.</param>
/// <param name="DevicePixelRatio">Device pixels per CSS px.</param>
public readonly record struct DeviceViewport(double Width, double Height, double DevicePixelRatio);

/// <summary>
/// The <c>&lt;meta name="viewport"&gt;</c> element as mobile browsers read it (CSS Viewport Module, "the viewport meta element"). Desktop
/// browsers ignore the element, so only a host that shows a page as a phone or tablet does asks.
/// </summary>
public static class ViewportMeta
{
    /// <summary>The layout width of a page that does not say.</summary>
    public const double DefaultWidth = 980;

    private const double MinWidth = 1, MaxWidth = 10_000, MinScale = 0.1, MaxScale = 10;

    /// <summary>
    /// The layout viewport of a page on a screen area of <paramref name="device"/>. Its width is what <c>width</c> names, or what fills the
    /// screen at <c>initial-scale</c>, or else <see cref="DefaultWidth"/>; with both it is never narrower than the screen at that scale. The
    /// height follows the screen's shape, and the pixel ratio shrinks as the width grows, so that the layout viewport fills the same device
    /// pixels. There is no pinch zoom: a layout narrower than the screen is shown at the screen's width.
    /// </summary>
    /// <param name="device">The screen area the page gets.</param>
    /// <param name="content">The element's <c>content</c> attribute, or null when the document has none.</param>
    /// <returns>The layout viewport; <paramref name="device"/> itself when the page asks for the screen's width.</returns>
    public static DeviceViewport Resolve(DeviceViewport device, string? content)
    {
        double? width = null, scale = null;
        double minimum = MinScale, maximum = MaxScale;
        ReadOnlySpan<char> rest = content;
        while (NextPair(ref rest, out ReadOnlySpan<char> name, out ReadOnlySpan<char> value))
        {
            if (name.Equals("width", StringComparison.OrdinalIgnoreCase))
            {
                width = value.Equals("device-width", StringComparison.OrdinalIgnoreCase) ? device.Width
                    : value.Equals("device-height", StringComparison.OrdinalIgnoreCase) ? device.Height
                    : Number(value) is { } pixels && pixels > 0 ? Math.Clamp(pixels, MinWidth, MaxWidth) : width;
            }
            else if (name.Equals("initial-scale", StringComparison.OrdinalIgnoreCase))
            {
                scale = Scale(value) ?? scale;
            }
            else if (name.Equals("minimum-scale", StringComparison.OrdinalIgnoreCase))
            {
                minimum = Scale(value) ?? minimum;
            }
            else if (name.Equals("maximum-scale", StringComparison.OrdinalIgnoreCase))
            {
                maximum = Scale(value) ?? maximum;
            }
        }

        if (scale is { } asked)
        {
            double held = Math.Clamp(asked, minimum, Math.Max(minimum, maximum));
            width = Math.Max(width ?? 0, device.Width / held);
        }

        double layout = Math.Round(width ?? DefaultWidth);
        if (Math.Abs(layout - device.Width) < 1)
        {
            return device;
        }

        // A layout narrower than the screen is magnified to fill it, which keeps the device pixels too.
        double shrink = device.Width / layout;
        return new DeviceViewport(Math.Max(1, layout), Math.Max(1, Math.Round(device.Height / shrink)), device.DevicePixelRatio * shrink);
    }

    private static readonly SearchValues<char> NameEnds = SearchValues.Create(" \t\r\n\f,;=");

    private static readonly SearchValues<char> ValueEnds = SearchValues.Create(" \t\r\n\f,;");

    // Pairs are set apart by commas, semicolons or white space; white space may surround the equals sign.
    private static bool NextPair(ref ReadOnlySpan<char> rest, out ReadOnlySpan<char> name, out ReadOnlySpan<char> value)
    {
        const string Separators = " \t\r\n\f,;";
        const string Space = " \t\r\n\f";
        while (true)
        {
            rest = rest.TrimStart(Separators);
            if (rest.IsEmpty)
            {
                name = value = default;
                return false;
            }

            int end = rest.IndexOfAny(NameEnds);
            end = end < 0 ? rest.Length : end;
            name = rest[..end];
            rest = rest[end..].TrimStart(Space);
            if (rest.IsEmpty || rest[0] != '=')
            {
                continue;
            }

            rest = rest[1..].TrimStart(Space);
            end = rest.IndexOfAny(ValueEnds);
            end = end < 0 ? rest.Length : end;
            value = rest[..end];
            rest = rest[end..];
            return true;
        }
    }

    // The number a value starts with, as browsers read "1.0x".
    private static double? Number(ReadOnlySpan<char> value)
    {
        int end = 0;
        while (end < value.Length && (char.IsAsciiDigit(value[end]) || value[end] == '.' || (end == 0 && value[end] is '-' or '+')))
        {
            end++;
        }

        return double.TryParse(value[..end], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double number)
            && double.IsFinite(number) ? number : null;
    }

    private static double? Scale(ReadOnlySpan<char> value) => Number(value) is { } n && n >= 0 ? Math.Clamp(n, MinScale, MaxScale) : null;
}

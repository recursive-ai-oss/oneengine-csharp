using System;
using System.Globalization;
using RecursiveAI.OneHtml;

namespace OneRender.Interaction;

// HTML 4.8.14 (image maps): the areas of the map an img names with usemap, as targets of the pointer and as focusable areas.
internal static class ImageMaps
{
    private static bool Is(Node n, string name) => n.IsElement && n.Namespace == ElementNamespace.Html && n.LocalName.Equals(name, StringComparison.Ordinal);

    private static Node RootOf(Node n)
    {
        while (!n.Parent.IsNull)
        {
            n = n.Parent;
        }

        return n;
    }

    // "Rules for parsing a hash-name reference": the first map of the tree whose id or name is what follows the number sign.
    private static Node MapOf(Node img)
    {
        string? usemap = img.GetAttribute("usemap");
        int hash = usemap?.IndexOf('#', StringComparison.Ordinal) ?? -1;
        if (hash < 0 || hash == usemap!.Length - 1)
        {
            return default;
        }

        string name = usemap[(hash + 1)..];
        foreach (Node n in RootOf(img).Descendants)
        {
            if (Is(n, "map") && (string.Equals(n.GetAttribute("id"), name, StringComparison.Ordinal) || string.Equals(n.GetAttribute("name"), name, StringComparison.Ordinal)))
            {
                return n;
            }
        }

        return default;
    }

    /// <summary>The first img that uses the map an area stands in and that <paramref name="shown"/> accepts, or the null node.</summary>
    public static Node ImageOf(Node area, Func<Node, bool> shown)
    {
        Node map = area.Parent;
        while (!map.IsNull && !Is(map, "map"))
        {
            map = map.Parent;
        }

        if (map.IsNull)
        {
            return default;
        }

        foreach (Node n in RootOf(area).Descendants)
        {
            if (Is(n, "img") && n.HasAttribute("usemap") && MapOf(n).Equals(map) && shown(n))
            {
                return n;
            }
        }

        return default;
    }

    /// <summary>The area under a point of the image's content box, in CSS px from its top left corner: the first in tree order.</summary>
    public static Node AreaAt(Node img, double x, double y)
    {
        if (!Is(img, "img") || !img.HasAttribute("usemap"))
        {
            return default;
        }

        Node map = MapOf(img);
        if (map.IsNull)
        {
            return default;
        }

        foreach (Node n in map.Descendants)
        {
            if (Is(n, "area") && Contains(n, x, y))
            {
                return n;
            }
        }

        return default;
    }

    private static bool Contains(Node area, double x, double y)
    {
        string shape = (area.GetAttribute("shape") ?? string.Empty).Trim().ToUpperInvariant();
        if (shape == "DEFAULT")
        {
            return true;
        }

        Span<double> c = stackalloc double[64];
        int count = 0;
        foreach (string part in (area.GetAttribute("coords") ?? string.Empty).Split([',', ';', ' ', '\t', '\n', '\r', '\f'], StringSplitOptions.RemoveEmptyEntries))
        {
            if (count == c.Length)
            {
                break;
            }

            c[count++] = double.TryParse(part, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && double.IsFinite(v) ? v : 0;
        }

        switch (shape)
        {
            case "CIRCLE" or "CIRC":
                return count >= 3 && c[2] > 0 && ((x - c[0]) * (x - c[0])) + ((y - c[1]) * (y - c[1])) <= c[2] * c[2];
            case "POLY" or "POLYGON":
                bool inside = false;
                int points = count / 2;
                for (int i = 0, j = points - 1; points >= 3 && i < points; j = i++)
                {
                    double xi = c[2 * i], yi = c[(2 * i) + 1], xj = c[2 * j], yj = c[(2 * j) + 1];
                    if ((yi > y) != (yj > y) && x < ((xj - xi) * (y - yi) / (yj - yi)) + xi)
                    {
                        inside = !inside;
                    }
                }

                return inside;
            default:
                return count >= 4 && x >= Math.Min(c[0], c[2]) && x < Math.Max(c[0], c[2]) && y >= Math.Min(c[1], c[3]) && y < Math.Max(c[1], c[3]);
        }
    }
}

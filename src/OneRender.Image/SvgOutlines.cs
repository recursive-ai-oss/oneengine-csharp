using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using OneImage.Svg;

namespace OneRender.Image;

// CSS UI 4 section 3: outlines of elements inside an svg. The SVG renderer has no outline, and the box of a text is only known once it is
// laid out, so the serializer marks such an element with its outline and the rectangle is added here, after the element and under its
// transform, before the document is drawn. Only the picture gets it: element boxes and hit testing read the unmarked elements.
internal static class SvgOutlines
{
    internal const string Mark = "data-onerender-outline";

    // The most outlines one drawing gets; the rest are left out, so a hostile document costs a bounded amount of work.
    private const int MaxOutlines = 1000;

    public static string Expand(string markup, SvgElementGeometry geometry, float width, float height)
    {
        XDocument document;
        SvgElementBounds bounds;
        try
        {
            document = XDocument.Parse(markup, LoadOptions.PreserveWhitespace);
            bounds = geometry.Load(markup, width, height);
        }
        catch (Exception e) when (e is XmlException or OneImage.ImageFormatException or OneImage.ImageLimitException)
        {
            return markup;
        }

        // Element handles of the bounds are places in a pre-order walk of the SVG elements, the root first.
        var marked = new List<(XElement Element, int Handle)>();
        int handle = 0;
        // The serialized root may leave its namespace to be added when the drawing is sized.
        XNamespace svg = document.Root!.Name.Namespace;
        foreach (XElement element in document.Descendants())
        {
            if (element.Name.Namespace != svg)
            {
                continue;
            }

            if (element.Attribute(Mark) is not null && marked.Count < MaxOutlines)
            {
                marked.Add((element, handle));
            }

            handle++;
        }

        foreach ((XElement element, int at) in marked)
        {
            // "inflation width colour": how far the middle of the line lies outside the element's box, its width, and its paint.
            string[] parts = element.Attribute(Mark)!.Value.Split(' ', 3);
            if (parts.Length != 3 || !double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double d)
                || !double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double w) || !bounds.TryGetBox(at, out SvgBox box)
                // A page can write the attribute itself: only a plain colour goes into the style.
                || !parts[2].StartsWith("rgb", StringComparison.Ordinal) || parts[2].Contains(';'))
            {
                continue;
            }

            double boxWidth = box.User.Width + (2 * d), boxHeight = box.User.Height + (2 * d);
            if (!(boxWidth > 0 && boxHeight > 0 && w > 0))
            {
                continue;
            }

            var line = new XElement(
                element.Name.Namespace + "rect",
                new XAttribute("x", box.User.X - d),
                new XAttribute("y", box.User.Y - d),
                new XAttribute("width", boxWidth),
                new XAttribute("height", boxHeight),
                new XAttribute("style", string.Create(CultureInfo.InvariantCulture, $"fill:none;stroke:{parts[2]};stroke-width:{w};stroke-dasharray:none;stroke-opacity:1")));
            if (element.Attribute("transform") is { } transform)
            {
                line.Add(new XAttribute("transform", transform.Value));
            }

            element.AddAfterSelf(line);
        }

        return marked.Count == 0 ? markup : document.ToString(SaveOptions.DisableFormatting);
    }
}

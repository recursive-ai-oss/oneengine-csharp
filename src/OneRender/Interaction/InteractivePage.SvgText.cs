using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Mutation;
using OneRender.Painting;

namespace OneRender.Interaction;

public sealed partial class InteractivePage
{
    /// <summary>
    /// Lays out the characters of an element of an inline <c>svg</c> (<c>text</c>, <c>tspan</c>, <c>textPath</c>), for the text content
    /// methods of the SVG DOM. Pending edits are shown first. Needs <see cref="HtmlPageOptions.SvgGeometry"/>.
    /// </summary>
    /// <param name="element">An element of the mutable document the page follows.</param>
    /// <param name="into">Receives one entry per UTF-16 code unit of the element's text, in the user space of its <c>text</c> element.</param>
    /// <returns>False when the element lays out no text, or the page has nothing to measure it with.</returns>
    public bool TryMeasureSvgText(MutableNode element, List<SvgCharacterGeometry> into)
    {
        ArgumentNullException.ThrowIfNull(into);
        // NodeOf may rebuild the page and replace the query object, so the node is taken first.
        Node node = NodeOf(element);
        FlushPending();
        return _queries.TryMeasureSvgText(node, into);
    }

    /// <summary>
    /// Tells where a point of an element's content box shows in the viewport, through the scrolling and the CSS transforms of the element
    /// and its ancestors, as <c>getScreenCTM</c> of the SVG DOM needs. Pending edits are shown first.
    /// </summary>
    /// <param name="element">An element of the mutable document the page follows.</param>
    /// <param name="x">Horizontal offset from the left of the content box, in CSS px.</param>
    /// <param name="y">Vertical offset from the top of the content box, in CSS px.</param>
    /// <param name="viewportX">The point's viewport x in CSS px.</param>
    /// <param name="viewportY">The point's viewport y in CSS px.</param>
    /// <returns>False when the element has no box.</returns>
    public bool TryMapContentPoint(MutableNode element, double x, double y, out double viewportX, out double viewportY)
    {
        Node node = NodeOf(element);
        FlushPending();
        return _queries.TryMapContentPoint(node, x, y, out viewportX, out viewportY);
    }
}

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
}

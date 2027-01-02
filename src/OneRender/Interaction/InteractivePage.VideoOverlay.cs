using OneRender.Painting;
using OneRender.Tree;
using RecursiveAI.OneHtml;

namespace OneRender.Interaction;

public sealed partial class InteractivePage
{
    /// <summary>
    /// Sets what the host draws over the picture of a <c>video</c> element, such as its caption cues: a display list whose origin is the top
    /// left corner of the element's content box, in CSS px. It is painted into the page's own list, clipped to the content box, over the poster
    /// or frame and under the built-in controls, so it blends with them as page content does.
    /// </summary>
    /// <param name="video">The <c>video</c> element, a node of the page's document.</param>
    /// <param name="overlay">
    /// A finished list, or null to take the overlay away. The page keeps the list itself: paint a new one and call again rather than painting
    /// into it. Image handles in it must be ones the page's image source resolves. Nothing is laid out, so paint it again for a new content box.
    /// </param>
    /// <returns><see cref="InputOutcome.Relaid"/> (paint again), or <see cref="InputOutcome.None"/> when nothing changed or the node is no video.</returns>
    /// <exception cref="ArgumentException">The list has a clip, transform or group still open.</exception>
    public InputOutcome SetVideoOverlay(Node video, DisplayList? overlay)
    {
        if (overlay is { OpenDepth: not 0 })
        {
            throw new ArgumentException("The list has a scope still open.", nameof(overlay));
        }

        FlushPending();
        if (video.IsNull)
        {
            return InputOutcome.None;
        }

        Node node = Renode(video);
        if (node.IsNull || !node.IsElement || node.Namespace != ElementNamespace.Html || !node.LocalName.Equals("video", StringComparison.Ordinal)
            || !_page.Form.SetVideoOverlay(node.Index, overlay))
        {
            return InputOutcome.None;
        }

        MarkMediaPaint();
        return InputOutcome.Relaid;
    }
}

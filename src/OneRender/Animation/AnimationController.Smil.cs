using OneRender.Animation.Smil;
using OneRender.Tree;
using RecursiveAI.OneHtml;

namespace OneRender.Animation;

// The animation elements of the page's drawings (SVG Animations 2). They run on the same clock as CSS animations and are kept with
// them, so that they live as long as the page does.
internal sealed partial class AnimationController
{
    private readonly List<Node> _smilChanged = [];

    public SmilController Smil { get; } = new();

    /// <summary>The front end that writes the drawings of the current tree.</summary>
    internal HtmlFrontEnd? Drawings { get; set; }

    /// <summary>
    /// Gives the identity of a document's nodes across edits; null from it means the document is not yet the page's and is looked at
    /// later. Null itself for a document that does not change.
    /// </summary>
    internal Func<Document, Func<Node, ulong>?>? NodeIdentity { get; set; }

    /// <summary>
    /// Brings the SVG animations to <paramref name="now"/> (milliseconds on the animation clock) and marks the drawings that show
    /// something else to be written again; true when any do.
    /// </summary>
    internal bool SampleSmil(double now)
    {
        if (_styles.IsNull || Drawings is null || _tree is null)
        {
            return false;
        }

        Document document = _styles.Document;
        // Asked for only when the document is another one: making it allocates, and a frame must not.
        if (Smil.IsStale(document))
        {
            Func<Node, ulong>? identity = null;
            if (NodeIdentity is { } identities)
            {
                identity = identities(document);
                if (identity is null)
                {
                    return false;
                }
            }

            Smil.Sync(document, identity);
        }

        if (!Smil.HasTimelines)
        {
            return false;
        }

        Smil.Advance(now / 1000);
        _smilChanged.Clear();
        Smil.Sample(_styles, _smilChanged);
        foreach (Node element in _smilChanged)
        {
            Drawings.MarkTimed(_tree, element);
        }

        return _smilChanged.Count > 0;
    }
}

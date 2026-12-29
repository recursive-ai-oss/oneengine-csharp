using OneRender.Layout;
using OneRender.Style;

namespace OneRender.Tree;

public sealed partial class HtmlFrontEnd
{
    // What an interactive page found out about content-visibility: auto elements; it outlives the front end, so a page built again agrees.
    internal RememberedSizes? Relevance { get; init; }

    private StyleId WithRelevance(StyleId sid, int sourceIndex)
    {
        if (Relevance is null || !Relevance.IsSkipped(sourceIndex) || _tree.Styles[sid].ContentVisibility != ContentVisibilityKind.Auto)
        {
            return sid;
        }

        ComputedValues v = _tree.Styles[sid];
        v.AutoSkipped = true;
        return _tree.Styles.Derive(sid, in v);
    }
}

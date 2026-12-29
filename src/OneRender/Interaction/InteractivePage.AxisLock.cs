using OneRender.Tree;

namespace OneRender.Interaction;

public sealed partial class InteractivePage
{
    // CSS Overflow 5, scroll-axis-lock: whether a gesture that starts over this fragment may be held to one axis. The property of the
    // nearest scroll container decides; for the viewport it is the root element's (body's is not propagated to it). The computed value
    // is read from the cascade, so a tree made without one keeps the default.
    private bool LocksScrollAxis(int fragment)
    {
        int cur = fragment;
        while (cur >= 0 && !_hits.IsScrollContainer(cur))
        {
            cur = _hits.ContainingOf(cur);
        }

        StyledNode node = cur >= 0 ? _page.Boxes.Make(_page.Fragments.Make(cur).Box.Index).Node : _page.Boxes.Root.Node;
        return node.IsNull || node.Tree?.ComputedSourceOf(node.Index) is not { } style
            || !style.GetPropertyValue("scroll-axis-lock").Equals("none", StringComparison.OrdinalIgnoreCase);
    }
}

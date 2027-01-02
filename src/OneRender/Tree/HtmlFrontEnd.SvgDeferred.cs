using OneRender.Style;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Css;
using LayoutNode = RecursiveAI.OneHtml.Node;

namespace OneRender.Tree;

public sealed partial class HtmlFrontEnd
{
    /// <summary>
    /// Leaves the markup of a restyled drawing to be written when it is read. Only where writing it does nothing else: no elements are
    /// styled, moved or loaded by it.
    /// </summary>
    private bool TryDeferDrawing(StyledTree tree, int node, LayoutNode element, StyleSource styles)
    {
        if (tree.FirstChildOf(node) >= 0 || tree.HasSvgMotion || tree.WrittenSourceOf(node) is null
            || VisitedSvgStyles(element, styles) is not null)
        {
            return false;
        }

        DrawingContent content = DrawingContent.None;
        if (!OnlyDraws(element, styles, ref content))
        {
            return false;
        }

        // Its definitions are read from the elements, not the markup, so they are read again now as after any edit of them.
        _svgDefsStale |= (content & DrawingContent.Definitions) != 0 || tree.DrawsDefinitions(node);

        SvgOffsetShapes.Refresh(element, tree.OffsetShapes, _svgText);
        tree.KeepSvgWrites(node);
        tree.LeaveUnwritten(node, this, content);
        tree.NoteReplaced(node);
        return true;
    }

    // Whether the drawing holds nothing that has boxes or pictures of its own, is drawn from elsewhere, or runs an animation.
    private bool OnlyDraws(LayoutNode element, StyleSource styles, ref DrawingContent content)
    {
        if (element.Namespace == ElementNamespace.Svg
            && element.LocalName is "foreignObject" or "use" or "image" or "feImage"
                or "animate" or "animateMotion" or "animateTransform" or "set")
        {
            return false;
        }

        content |= element.LocalName switch
        {
            "text" => DrawingContent.Text,
            "filter" or "clipPath" or "mask" => DrawingContent.Definitions,
            _ => DrawingContent.None,
        };
        ComputedStyle cascaded = styles.GetStyle(element);
        if (cascaded.IsDeclared(SvgAnimationNameId) || cascaded.IsDeclared(SvgTransitionDurationId) || cascaded.IsDeclared(SvgTransitionDelayId)
            || _svgScripted?.Contains(element.Index) == true)
        {
            return false;
        }

        for (LayoutNode child = element.FirstChild; !child.IsNull; child = child.NextSibling)
        {
            if (child.IsElement && !OnlyDraws(child, styles, ref content))
            {
                return false;
            }
        }

        return true;
    }

    // Writes a drawing left unwritten, from the styles the page shows: nothing in it has changed since, or it would be waiting anew.
    internal void WriteDrawing(StyledTree tree, int node)
    {
        int source = tree.SourceIndexOf(node);
        StyleSource styles = _current;
        if (source < 0 || styles.IsNull)
        {
            return;
        }

        LayoutNode element = styles.Document.GetNode(source);
        StyleId style = tree.StyleOf(node);
        SvgSerializer.ReadSize(element, out double w, out double h, out _);
        double vw = double.IsNaN(w) ? 300 : w, vh = double.IsNaN(h) ? 150 : h;
        tree.SetWrittenDrawing(node, SvgMarkup(tree, node, element, styles, style, (n, cs) => OffsetTransformOf(n, cs, style, vw, vh), sync: false));
    }
}

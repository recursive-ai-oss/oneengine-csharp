using OneRender.Style;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Css;
using LayoutNode = RecursiveAI.OneHtml.Node;

namespace OneRender.Tree;

public sealed partial class HtmlFrontEnd
{
    /// <summary>
    /// Leaves the markup of a restyled drawing to be written when it is read. Only where writing it does nothing else: no elements or
    /// other drawings are styled, moved or loaded by it.
    /// </summary>
    private bool TryDeferDrawing(StyledTree tree, int node, LayoutNode element, StyleSource styles)
    {
        if (tree.FirstChildOf(node) >= 0 || tree.HasSvgMotion || tree.WrittenSourceOf(node) is not { } written || HasSvgDefs(written)
            || VisitedSvgStyles(element, styles) is not null)
        {
            return false;
        }

        bool text = false;
        if (!OnlyDraws(element, styles, ref text))
        {
            return false;
        }

        SvgOffsetShapes.Refresh(element, tree.OffsetShapes, _svgText);
        tree.KeepSvgWrites(node);
        tree.LeaveUnwritten(node, this, text);
        tree.NoteReplaced(node);
        return true;
    }

    // Whether the drawing holds nothing that other drawings refer to, that has boxes or pictures of its own, or that runs an animation.
    private bool OnlyDraws(LayoutNode element, StyleSource styles, ref bool text)
    {
        if (element.Namespace == ElementNamespace.Svg
            && element.LocalName is "defs" or "filter" or "clipPath" or "mask" or "foreignObject" or "use" or "image" or "feImage"
                or "animate" or "animateMotion" or "animateTransform" or "set")
        {
            return false;
        }

        text |= element.LocalName == "text";
        ComputedStyle cascaded = styles.GetStyle(element);
        if (cascaded.IsDeclared(SvgAnimationNameId) || cascaded.IsDeclared(SvgTransitionDurationId) || cascaded.IsDeclared(SvgTransitionDelayId)
            || _svgScripted?.Contains(element.Index) == true)
        {
            return false;
        }

        for (LayoutNode child = element.FirstChild; !child.IsNull; child = child.NextSibling)
        {
            if (child.IsElement && !OnlyDraws(child, styles, ref text))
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

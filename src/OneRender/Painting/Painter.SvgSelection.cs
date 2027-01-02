using System.Text;
using OneRender.Style;
using OneRender.Tree;
using RecursiveAI.OneHtml;

namespace OneRender.Painting;

// `::selection` on the text of inline SVG (CSS Pseudo-Elements 4 section 3). The drawing is one picture made from markup, so the selected characters
// are wrapped in a tspan that carries the rule's paints. A changed selection changes the markup, and with it the picture.
public sealed partial class Painter
{
    // Text nodes looked at in one drawing, and how many of them may be missing from its markup before the rest is left alone.
    private const int MaxSvgSelectionTexts = 4096;
    private const int MaxSvgSelectionMisses = 16;

    private string? SelectedSvg(StyledNode node, string? markup)
    {
        if (!_selRange || markup is null || _hostEdit?.SvgSelection is not { } styleOf || _boxes.Styled.SourceDocument is not { } document)
        {
            return markup;
        }

        Node svg = document.GetNode(node.SourceIndex);
        if (PlaceOf(svg.Index) > _selEndSource || LastPlaceIn(svg) < _selStartSource)
        {
            return markup;
        }

        StringBuilder? built = null;
        int copied = 0, cursor = 0, seen = 0, missed = 0;
        var escaped = new StringBuilder();
        for (Node n = svg.FirstChild; !n.IsNull && seen < MaxSvgSelectionTexts && missed < MaxSvgSelectionMisses; n = NextIn(svg, n))
        {
            if (n.Kind != NodeKind.Text || n.Parent.LocalName is not ("text" or "tspan" or "textPath" or "a"))
            {
                continue;
            }

            seen++;
            string data = n.Data.ToString();
            escaped.Clear();
            SvgSerializer.Escape(escaped, data, false);
            int at = IndexOfText(markup, escaped.ToString(), cursor);
            if (at < 0)
            {
                missed++;
                continue;
            }

            cursor = at + escaped.Length;
            int place = PlaceOf(n.Index);
            if (place < _selStartSource || place > _selEndSource)
            {
                continue;
            }

            int from = place == _selStartSource ? Math.Clamp(_selStartOffset, 0, data.Length) : 0;
            int to = place == _selEndSource ? Math.Clamp(_selEndOffset, 0, data.Length) : data.Length;
            from -= from > 0 && from < data.Length && char.IsLowSurrogate(data[from]) ? 1 : 0;
            to += to > 0 && to < data.Length && char.IsLowSurrogate(data[to]) ? 1 : 0;
            if (to <= from || styleOf(n.Parent.Index) is not { } css)
            {
                continue;
            }

            built ??= new StringBuilder(markup.Length + 128);
            built.Append(markup, copied, at - copied);
            SvgSerializer.Escape(built, data.AsSpan(0, from), false);
            built.Append("<tspan style=\"");
            SvgSerializer.Escape(built, css, true);
            built.Append("\">");
            SvgSerializer.Escape(built, data.AsSpan(from, to - from), false);
            built.Append("</tspan>");
            SvgSerializer.Escape(built, data.AsSpan(to), false);
            copied = cursor;
        }

        return built?.Append(markup, copied, markup.Length - copied).ToString() ?? markup;
    }

    // Where a whole run of character data stands in the markup, outside the copies of text that draw its shadows.
    private static int IndexOfText(string markup, string text, int from)
    {
        for (int at = markup.IndexOf(text, from, StringComparison.Ordinal); at >= 0 && text.Length > 0; at = markup.IndexOf(text, at + 1, StringComparison.Ordinal))
        {
            if (at == 0 || markup[at - 1] != '>' || at + text.Length >= markup.Length || markup[at + text.Length] != '<')
            {
                continue;
            }

            int copy = markup.LastIndexOf("<g " + HtmlFrontEnd.SvgCopyMarker, at, StringComparison.Ordinal);
            if (copy < 0 || markup.AsSpan(copy, at - copy).Contains("</g>", StringComparison.Ordinal))
            {
                return at;
            }
        }

        return -1;
    }

    // The next node of a subtree in document order.
    private static Node NextIn(Node root, Node n)
    {
        if (!n.FirstChild.IsNull)
        {
            return n.FirstChild;
        }

        while (n.Index != root.Index)
        {
            if (!n.NextSibling.IsNull)
            {
                return n.NextSibling;
            }

            n = n.Parent;
        }

        return default;
    }

    private int LastPlaceIn(Node n)
    {
        while (!n.LastChild.IsNull)
        {
            n = n.LastChild;
        }

        return PlaceOf(n.Index);
    }
}

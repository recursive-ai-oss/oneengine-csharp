using System.Collections.Generic;
using System.Text;
using OneRender.Style;
using OneRender.Tree;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;

namespace OneRender.Interaction;

// The text/html side of copy and paste. Copy serializes the selected part of the document with the text styles it was shown with;
// paste takes such markup, from any origin, and rebuilds it from what cannot run.
public sealed partial class InteractivePage
{
    // Markup above these sizes is not written, and on paste the plain text is taken instead.
    private const int MaxClipboardHtml = 4 * 1024 * 1024;
    private const int MaxClipboardDepth = 256;

    // Puts the selection on the clipboard: as text, and for a clipboard that holds more than text also as markup.
    // A selection with no text is copied only when `empty` says so or it holds a picture.
    private void CopySelection(string text, bool ofPage, bool empty)
    {
        var clip = Clipboard as IDataClipboard;
        string? html = clip is null ? null : SelectionHtml(ofPage);
        if (text.Length == 0 && !empty && html?.Contains("<img", System.StringComparison.Ordinal) != true)
        {
            return;
        }

        if (clip is null || html is null)
        {
            Clipboard?.SetText(text);
            return;
        }

        var store = new DragDataStore { Mode = DragDataMode.ReadWrite, AllowedEffects = "none" };
        store.Put("text/plain", text);
        store.Put("text/html", html);
        var data = new DataTransfer(store, "none");
        store.Mode = DragDataMode.ReadOnly;
        try
        {
            clip.Write(data);
        }
        finally
        {
            data.Detach();
            store.Mode = DragDataMode.Protected;
        }
    }

    private struct CopyFrame
    {
        public Node Node;       // the element whose children are being written
        public Node Next;       // the next child
        public int Index;       // its index
        public string? End;     // the end tag, when the element was written
    }

    // The markup of the selected part of the document, or null when there is none to give (nothing selected, a range across shadow
    // trees, or more than the limits).
    private string? SelectionHtml(bool ofPage)
    {
        Node sn, en;
        int so, eo;
        if (Active() is not null)
        {
            if (!ofPage)
            {
                return null;
            }

            bool backward = ComparePoints(_selFocus, _selFocusOffset, _selAnchor, _selAnchorOffset) < 0;
            (sn, so, en, eo) = backward ? (_selFocus, _selFocusOffset, _selAnchor, _selAnchorOffset) : (_selAnchor, _selAnchorOffset, _selFocus, _selFocusOffset);
        }
        else if (!TryGetSelectionRange(out sn, out so, out en, out eo))
        {
            return null;
        }

        if ((sn.Equals(en) && so == eo) || !SameTree(sn, en))
        {
            return null;
        }

        var ancestors = new HashSet<Node>();
        for (Node a = sn; !a.IsNull; a = a.Parent)
        {
            ancestors.Add(a);
        }

        Node common = en;
        while (!common.IsNull && !ancestors.Contains(common))
        {
            common = common.Parent;
        }

        if (common.Kind == NodeKind.Text)
        {
            common = common.Parent;
        }

        if (common.IsNull)
        {
            return null;
        }

        // Ancestors without which the copy would lose what it is: its formatting, its link, its list or table, its namespace.
        var wrappers = new List<Node>();
        for (Node e = common; e.IsElement && IsCopyWrapper(e); e = e.Parent)
        {
            if (wrappers.Count == MaxClipboardDepth)
            {
                return null;
            }

            wrappers.Add(e);
        }

        Node bodyNode = common;
        while (bodyNode.IsElement && bodyNode.LocalName is not ("body" or "html") && bodyNode.Parent.IsElement)
        {
            bodyNode = bodyNode.Parent;
        }

        ComputedStyle? page = bodyNode.IsElement ? StyleForText(bodyNode) : null;
        var sb = new StringBuilder();
        var ends = new Stack<string>();
        for (int i = wrappers.Count - 1; i >= 0; i--)
        {
            Node w = wrappers[i];
            // The copy's own element is not the page's: it does not take its id along.
            WriteStartTag(sb, w, i == wrappers.Count - 1 ? page : StyleForText(w.Parent), wrapper: true);
            ends.Push("</" + w.LocalName + ">");
        }

        var open = new Stack<CopyFrame>();
        open.Push(new CopyFrame { Node = common, Next = common.FirstChild });
        while (open.Count > 0)
        {
            if (sb.Length > MaxClipboardHtml)
            {
                return null;
            }

            CopyFrame f = open.Pop();
            Node n = f.Next;
            // A child is in the range when the range starts before its end and ends after its start.
            if (n.IsNull || ComparePoints(f.Node, f.Index, en, eo) >= 0)
            {
                sb.Append(f.End);
                continue;
            }

            int index = f.Index++;
            f.Next = n.NextSibling;
            open.Push(f);
            if (ComparePoints(f.Node, index + 1, sn, so) <= 0)
            {
                continue;
            }

            if (n.Kind == NodeKind.Text)
            {
                if (!IsInSelectionText(n))
                {
                    continue;
                }

                int from = n.Equals(sn) ? so : 0, to = n.Equals(en) ? eo : n.Data.Length;
                if (to <= from)
                {
                    continue;
                }

                // Text directly in the range's container has no element of the copy to carry its style.
                bool bare = f.Node.Equals(common) && wrappers.Count == 0;
                string style = bare && f.Node.IsElement && !IsBlankText(n.Data[from..to]) ? CopyStyle(f.Node, page, forText: true) : string.Empty;
                if (style.Length > 0)
                {
                    sb.Append("<span style=\"");
                    AppendEscaped(sb, style, attribute: true);
                    sb.Append("\">");
                }

                AppendCopiedText(sb, n, from, to, edge: f.Node.Equals(common));
                if (style.Length > 0)
                {
                    sb.Append("</span>");
                }
            }
            else if (n.IsElement)
            {
                ComputedStyle s = StyleForText(n);
                if (IsUnsafeElement(n.Namespace, n.LocalName) || (n.Namespace == ElementNamespace.Html && !s.Display.IsRendered)
                    || s.GetPropertyValue("user-select") == "none")
                {
                    continue;
                }

                if (open.Count >= MaxClipboardDepth)
                {
                    return null;
                }

                WriteStartTag(sb, n, f.Node.Equals(common) && wrappers.Count == 0 ? page : f.Node.IsElement ? StyleForText(f.Node) : page);
                if (n.Namespace == ElementNamespace.Html && IsVoidElement(n.LocalName))
                {
                    continue;
                }

                open.Push(new CopyFrame { Node = n, Next = n.FirstChild, End = "</" + n.LocalName + ">" });
            }
        }

        while (ends.Count > 0)
        {
            sb.Append(ends.Pop());
        }

        return sb.Length == 0 || sb.Length > MaxClipboardHtml ? null : sb.ToString();
    }

    private static bool IsBlankText(System.ReadOnlySpan<char> text) => text.Trim(" \t\r\n\f").IsEmpty;

    private static bool IsVoidElement(string name) => name is "area" or "br" or "col" or "hr" or "img" or "input" or "source" or "track" or "wbr";

    private static bool IsCopyWrapper(Node e) => !e.HasAttribute("contenteditable") && (e.Namespace != ElementNamespace.Html || e.LocalName is
        "a" or "b" or "strong" or "i" or "em" or "u" or "s" or "strike" or "sub" or "sup" or "font" or "span" or "code" or "kbd" or "small" or "big" or "mark"
        or "pre" or "h1" or "h2" or "h3" or "h4" or "h5" or "h6" or "ul" or "ol" or "table" or "tbody" or "thead" or "tfoot" or "tr");

    private void AppendCopiedText(StringBuilder sb, Node n, int from, int to, bool edge)
    {
        System.ReadOnlySpan<char> data = n.Data[from..to];
        bool collapses = !n.Parent.IsElement || StyleForText(n.Parent).GetPropertyValue("white-space-collapse") == "collapse";
        if (!collapses)
        {
            AppendEscaped(sb, data, attribute: false);
            return;
        }

        // The indentation at the two ends of the copy is no part of it.
        if (edge && IsBlankText(data) && (sb.Length == 0 || n.NextSibling.IsNull))
        {
            return;
        }

        bool space = false;
        foreach (char c in data)
        {
            if (IsCollapsibleSpace(c))
            {
                space = true;
                continue;
            }

            if (space)
            {
                sb.Append(' ');
                space = false;
            }

            AppendEscaped(sb, new System.ReadOnlySpan<char>(in c), attribute: false);
        }

        if (space)
        {
            sb.Append(' ');
        }
    }

    private static void AppendEscaped(StringBuilder sb, System.ReadOnlySpan<char> text, bool attribute)
    {
        foreach (char c in text)
        {
            switch (c)
            {
                case '&': sb.Append("&amp;"); break;
                case '<': sb.Append("&lt;"); break;
                case '>': sb.Append("&gt;"); break;
                case '"' when attribute: sb.Append("&quot;"); break;
                case '\u00A0': sb.Append("&nbsp;"); break;
                default: sb.Append(c); break;
            }
        }
    }

    private void WriteStartTag(StringBuilder sb, Node e, ComputedStyle? parent, bool wrapper = false)
    {
        sb.Append('<').Append(e.LocalName);
        foreach (RecursiveAI.OneHtml.Attr a in e.Attributes)
        {
            string name = a.QualifiedName;
            string value = a.Value.ToString();
            if (name == "style" || (wrapper && name == "id") || !IsSafeAttribute(a.LocalName, value))
            {
                continue;
            }

            if (IsAddressAttribute(a.LocalName) && e.Namespace == ElementNamespace.Html && value.Length > 0 && value[0] != '#')
            {
                value = ResourceAddress.Resolve(_page.Styled.DocumentBaseUrl, value.Trim());
            }

            sb.Append(' ').Append(name).Append("=\"");
            AppendEscaped(sb, value, attribute: true);
            sb.Append('"');
        }

        string style = CopyStyle(e, parent, forText: false);
        if (style.Length > 0)
        {
            sb.Append(" style=\"");
            AppendEscaped(sb, style, attribute: true);
            sb.Append('"');
        }

        sb.Append('>');
    }

    private static readonly string[] s_copiedInherited =
        ["color", "font-family", "font-size", "font-style", "font-weight", "letter-spacing", "word-spacing", "text-transform", "text-align"];

    // The element's style as it travels: the text properties that differ from the parent's, then its own style attribute's other
    // declarations. Properties an element's name already implies are left to the name.
    private string CopyStyle(Node e, ComputedStyle? parent, bool forText)
    {
        ComputedStyle s = StyleForText(e);
        var sb = new StringBuilder();
        string name = e.Namespace == ElementNamespace.Html ? e.LocalName : string.Empty;
        if (parent is { } from)
        {
            foreach (string property in s_copiedInherited)
            {
                if (ImpliedByName(name, property))
                {
                    continue;
                }

                string value = s.GetPropertyValue(property);
                if (value.Length > 0 && value != from.GetPropertyValue(property))
                {
                    // Computed font weights are numbers.
                    Declare(sb, property, property != "font-weight" ? value : value == "bold" ? "700" : value == "normal" ? "400" : value);
                }
            }
        }

        if (forText)
        {
            return sb.ToString();
        }

        if (!ImpliedByName(name, "background-color") && s.GetPropertyValue("background-color") is { Length: > 0 } background
            && background is not ("transparent" or "rgba(0, 0, 0, 0)"))
        {
            Declare(sb, "background-color", background);
        }

        if (name is "td" or "th")
        {
            string top = s.GetPropertyValue("padding-top"), right = s.GetPropertyValue("padding-right"),
                bottom = s.GetPropertyValue("padding-bottom"), left = s.GetPropertyValue("padding-left");
            if (top != right || top != bottom || top != left)
            {
                Declare(sb, "padding", $"{top} {right} {bottom} {left}");
            }
            else if (top.Length > 0 && top != "1px")
            {
                Declare(sb, "padding", top);
            }
        }

        string? own = e.GetAttribute("style");
        if (own is not null && !own.Contains("url(", System.StringComparison.OrdinalIgnoreCase) && !own.Contains("var(", System.StringComparison.OrdinalIgnoreCase))
        {
            foreach (string declaration in own.Split(';', System.StringSplitOptions.RemoveEmptyEntries | System.StringSplitOptions.TrimEntries))
            {
                int colon = declaration.IndexOf(':', System.StringComparison.Ordinal);
                string property = colon < 0 ? string.Empty : declaration[..colon].Trim().ToLowerInvariant();
                if (property.Length > 0 && System.Array.IndexOf(s_copiedInherited, property) < 0 && property != "background-color"
                    && !property.StartsWith("padding", System.StringComparison.Ordinal))
                {
                    Declare(sb, property, declaration[(colon + 1)..].Trim());
                }
            }
        }

        return sb.ToString();
    }

    private static void Declare(StringBuilder sb, string property, string value) =>
        sb.Append(sb.Length > 0 ? " " : string.Empty).Append(property).Append(": ").Append(value).Append(';');

    private static bool ImpliedByName(string name, string property) => name switch
    {
        "a" => property == "color",
        "b" or "strong" => property == "font-weight",
        "i" or "em" => property == "font-style",
        "h1" or "h2" or "h3" or "h4" or "h5" or "h6" => property is "font-size" or "font-weight",
        "th" => property is "font-weight" or "text-align",
        "code" or "kbd" or "pre" => property is "font-family" or "font-size",
        "sub" or "sup" or "small" or "big" => property == "font-size",
        "mark" => property is "color" or "background-color",
        _ => false,
    };

    // ------------------------------------------------------------------ what may be pasted

    // Elements that run, load a document or move the page, and those that only mean something in a head. Their content goes with them.
    private static bool IsUnsafeElement(ElementNamespace ns, string name) =>
        name is "script" or "style" or "animate" or "animateMotion" or "animateTransform" or "set"
        || (ns == ElementNamespace.Html && name is "title" or "template" or "noscript" or "iframe" or "frame" or "frameset" or "object" or "embed"
            or "applet" or "portal" or "base" or "meta" or "link");

    private static bool IsAddressAttribute(string name) => name is "href" or "src" or "poster" or "cite" or "background" or "data";

    private static bool IsSafeAttribute(string name, string value)
    {
        if (name.StartsWith("on", System.StringComparison.OrdinalIgnoreCase)
            || name.ToLowerInvariant() is "srcdoc" or "action" or "formaction" or "ping" or "nonce" or "autofocus" or "is"
                or "form" or "popovertarget" or "commandfor")
        {
            return false;
        }

        if (!IsAddressAttribute(name) && name is not "srcset")
        {
            return true;
        }

        // As the URL parser reads it: controls and spaces at the ends go, and tabs and line breaks anywhere.
        var scheme = new StringBuilder(16);
        foreach (char c in value)
        {
            if (c is '\t' or '\n' or '\r' || (scheme.Length == 0 && c <= ' '))
            {
                continue;
            }

            scheme.Append(char.ToLowerInvariant(c));
            if (c == ':' || scheme.Length == 16)
            {
                break;
            }
        }

        string start = scheme.ToString();
        return start is not ("javascript:" or "vbscript:") && (start != "data:" || value.TrimStart().StartsWith("data:image/", System.StringComparison.OrdinalIgnoreCase));
    }

    // The nodes of pasted markup, made in the page's document from what is allowed of it. The markup is parsed in a document of its
    // own, where nothing loads or runs, and nothing is serialized and parsed again on the way.
    private List<MutableNode> SafeNodes(string html)
    {
        var nodes = new List<MutableNode>();
        if (html.Length > MaxClipboardHtml)
        {
            return nodes;
        }

        MutableDocument inert = MutableDocument.Parse(html);
        MutableNode body = inert.Root.FirstChild;
        while (!body.IsNull && body.Kind != NodeKind.Element)
        {
            body = body.NextSibling;
        }

        for (body = body.IsNull ? default : body.FirstChild; !body.IsNull && !(body.Kind == NodeKind.Element && body.LocalName == "body"); body = body.NextSibling)
        {
        }

        if (body.IsNull)
        {
            return nodes;
        }

        var open = new Stack<(MutableNode Source, MutableNode Parent, int Depth)>();
        PushChildren(body, default, 0);
        while (open.Count > 0)
        {
            (MutableNode source, MutableNode parent, int depth) = open.Pop();
            MutableNode made;
            if (source.Kind == NodeKind.Text)
            {
                made = _mutable!.CreateTextNode(source.Data.ToString());
            }
            else if (source.Kind != NodeKind.Element || IsUnsafeElement(source.Namespace, source.LocalName))
            {
                continue;
            }
            else if (depth >= MaxClipboardDepth || (source.Namespace == ElementNamespace.Html && (source.LocalName == "form" || source.LocalName.Contains('-', System.StringComparison.Ordinal))))
            {
                // A form would submit, a custom element would run the page's code: their content stays.
                PushChildren(source, parent, depth);
                continue;
            }
            else
            {
                made = _mutable!.CreateElement(source.LocalName, source.Namespace);
                foreach (MutableAttr a in source.Attributes)
                {
                    if (!IsSafeAttribute(a.LocalName, a.Value))
                    {
                        continue;
                    }

                    if (a.NamespaceUri is null)
                    {
                        made.SetAttribute(a.LocalName, a.Value);
                    }
                    else if (a.Namespace == AttributeNamespace.XLink || a.Namespace == AttributeNamespace.Xml)
                    {
                        made.SetAttribute(a.Namespace, a.LocalName, a.Value);
                    }
                }

                PushChildren(source, made, depth + 1);
            }

            if (parent.IsNull)
            {
                nodes.Add(made);
            }
            else
            {
                parent.AppendChild(made);
            }
        }

        return nodes;

        void PushChildren(MutableNode of, MutableNode parent, int depth)
        {
            for (MutableNode c = of.LastChild; !c.IsNull; c = c.PreviousSibling)
            {
                open.Push((c, parent, depth));
            }
        }
    }
}

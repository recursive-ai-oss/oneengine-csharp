using System.Globalization;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Mutation;

namespace OneRender.Interaction;

/// <summary>A DOM boundary point of a mutable document: a node and an offset (UTF-16 units in character data, a child index otherwise).</summary>
internal readonly record struct DomPoint(MutableNode Node, int Offset);

/// <summary>
/// The DOM edits behind an editing host (HTML §6.8; Input Events Level 2 §5): inserting text, splitting a block, deleting a range with the
/// merge of the blocks it joins, and the caret steps that deleting and the arrow keys share. Everything is done on the mutable document, so
/// the page commits it like any script edit. The host decides what a block is and what holds its whitespace.
/// </summary>
internal sealed partial class HostDom
{
    private const int MaxSteps = 1_000_000;

    private readonly MutableDocument _doc;
    private readonly Func<MutableNode, bool> _isBlock;
    private readonly Func<MutableNode, string> _whiteSpace;

    public HostDom(MutableDocument doc, MutableNode host, bool plain, Func<MutableNode, bool> isBlock, Func<MutableNode, string> whiteSpace)
    {
        _doc = doc;
        Host = host;
        Plain = plain;
        _isBlock = isBlock;
        _whiteSpace = whiteSpace;
    }

    public MutableNode Host { get; }

    /// <summary><c>contenteditable="plaintext-only"</c>: text only, line breaks are characters.</summary>
    public bool Plain { get; }

    /// <summary>Whether a node lies in an item of a flex or grid container in the host, which stays when it is emptied.</summary>
    public bool InsideItem(MutableNode node)
    {
        for (MutableNode e = node.Parent; !e.IsNull && !e.Equals(Host); e = e.Parent)
        {
            if (IsItem(e))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Whether an element is an item of a flex or grid container.</summary>
    public Func<MutableNode, bool> IsItem { get; init; } = static _ => false;

    /// <summary>Whether an element is not shown (<c>display: none</c>).</summary>
    public Func<MutableNode, bool> IsHidden { get; init; } = static _ => false;

    /// <summary>Set for a deletion from a caret, not of a selection.</summary>
    public bool FromCaret { get; set; }

    /// <summary>Set for a deletion that joins two blocks.</summary>
    public bool JoinsBlocks { get; set; }

    /// <summary>Whether a new paragraph can be made directly in the host; an inline host or one that holds only phrasing gets a line break.</summary>
    public bool TakesParagraphs { get; init; } = true;

    /// <summary>The element a new paragraph directly in the host is (<c>defaultParagraphSeparator</c>).</summary>
    public string ParagraphTag { get; init; } = "div";

    /// <summary>Whether the page's own styles, rather than the browser defaults, say how white space is handled around the two elements.</summary>
    public Func<MutableNode, MutableNode, bool> AuthorWhiteSpace { get; init; } = static (_, _) => true;

    /// <summary>Whether no style sheet makes an element's text look other than the text around it.</summary>
    public Func<MutableNode, bool> LooksAsAround { get; init; } = static _ => true;

    private bool PreservesSpaces(MutableNode n) => _whiteSpace(n) is "pre" or "pre-wrap" or "break-spaces";

    public bool PreservesBreaks(MutableNode n) => _whiteSpace(n) is "pre" or "pre-wrap" or "pre-line" or "break-spaces";

    // ------------------------------------------------------------------ tree helpers

    public static int IndexOf(MutableNode n)
    {
        int i = 0;
        for (MutableNode s = n.PreviousSibling; !s.IsNull; s = s.PreviousSibling)
        {
            i++;
        }

        return i;
    }

    public static MutableNode ChildAt(MutableNode parent, int index)
    {
        MutableNode c = parent.FirstChild;
        while (index-- > 0 && !c.IsNull)
        {
            c = c.NextSibling;
        }

        return c;
    }

    public static int ChildCount(MutableNode parent)
    {
        int n = 0;
        for (MutableNode c = parent.FirstChild; !c.IsNull; c = c.NextSibling)
        {
            n++;
        }

        return n;
    }

    public static int Length(MutableNode n) => n.Kind == NodeKind.Text ? n.Data.Length : ChildCount(n);

    public static bool IsText(MutableNode n) => n.Kind == NodeKind.Text;

    private static bool IsElement(MutableNode n) => n.Kind == NodeKind.Element;

    private static bool IsRawText(MutableNode n) => IsElement(n) && n.LocalName is "script" or "style" or "title";

    private static bool IsBr(MutableNode n) => IsElement(n) && n.LocalName == "br";

    private static bool IsAtomic(MutableNode n)
    {
        if (!IsElement(n))
        {
            return false;
        }

        switch (n.LocalName)
        {
            case "object" when n.FirstChild.IsNull || n.GetAttribute("data") is not null:
            case "progress":
            case "meter":
            case "img":
            case "input":
            case "textarea":
            case "select":
            case "button":
            case "hr":
            case "svg":
            case "canvas":
            case "video":
            case "audio":
            case "iframe":
            case "embed":
                return true;
        }

        return string.Equals(n.GetAttribute("contenteditable"), "false", StringComparison.OrdinalIgnoreCase);
    }

    public static bool IsInclusiveAncestor(MutableNode ancestor, MutableNode node)
    {
        for (MutableNode n = node; !n.IsNull; n = n.Parent)
        {
            if (n.Equals(ancestor))
            {
                return true;
            }
        }

        return false;
    }

    // The nearest inclusive ancestor that is a block, or the host.
    public MutableNode BlockOf(MutableNode n)
    {
        for (MutableNode e = n; !e.IsNull && !e.Equals(Host); e = e.Parent)
        {
            if (IsElement(e) && _isBlock(e))
            {
                return e;
            }
        }

        return Host;
    }

    private bool IsBlock(MutableNode n) => IsElement(n) && (n.Equals(Host) || _isBlock(n));

    // A br that ends its block adds no line of its own (CSS 2 §9.4.2: a trailing line break leaves no empty line).
    private bool IsTrailingBr(MutableNode br)
    {
        MutableNode n = br;
        while (n.NextSibling.IsNull)
        {
            MutableNode p = n.Parent;
            if (p.IsNull || p.Equals(Host) || IsBlock(p))
            {
                return true;
            }

            n = p;
        }

        // Only empty text follows.
        for (MutableNode s = n.NextSibling; !s.IsNull; s = s.NextSibling)
        {
            if (!(IsText(s) && s.Data.Length == 0))
            {
                return false;
            }
        }

        return true;
    }

    private static MutableNode CommonAncestor(MutableNode a, MutableNode b)
    {
        for (MutableNode x = a; !x.IsNull; x = x.Parent)
        {
            if (IsInclusiveAncestor(x, b))
            {
                return x;
            }
        }

        return default;
    }

    // The child of `ancestor` that holds `n`, or the null node when n is the ancestor.
    private static MutableNode TopChild(MutableNode ancestor, MutableNode n)
    {
        MutableNode c = n;
        if (c.Equals(ancestor))
        {
            return default;
        }

        while (!c.Parent.Equals(ancestor))
        {
            c = c.Parent;
        }

        return c;
    }

    // ------------------------------------------------------------------ positions

    /// <summary>Moves an element position next to the text it sits beside, so a caret there is drawn on that text.</summary>
    public static DomPoint Canonical(DomPoint p)
    {
        if (IsText(p.Node))
        {
            return p;
        }

        MutableNode next = ChildAt(p.Node, p.Offset);
        if (FirstTextLeaf(next, forward: true) is { IsNull: false } t)
        {
            return new DomPoint(t, 0);
        }

        MutableNode prev = p.Offset > 0 ? ChildAt(p.Node, p.Offset - 1) : default;
        // Before a break, the source's own indentation is no place for the caret.
        if (FirstTextLeaf(prev, forward: false) is { IsNull: false } u
            && !(!next.IsNull && IsElement(next) && IsBr(next) && u.Data.Contains('\n', StringComparison.Ordinal) && u.Data.AsSpan().Trim(" \t\r\n").IsEmpty))
        {
            return new DomPoint(u, u.Data.Length);
        }

        return p;
    }

    /// <summary>
    /// The break a caret at this point is drawn at: the one that ends the content, when the point is after it or after a preserved line
    /// feed just before it. The null node otherwise.
    /// </summary>
    public MutableNode BreakHoldingCaret(DomPoint p)
    {
        MutableNode br = default;
        if (IsText(p.Node))
        {
            if (p.Offset == p.Node.Data.Length && p.Node.Data.EndsWith('\n') && PreservesBreaks(p.Node.Parent))
            {
                br = p.Node.NextSibling;
            }
        }
        else if (p.Offset > 0 && ChildAt(p.Node, p.Offset).IsNull)
        {
            br = ChildAt(p.Node, p.Offset - 1);
        }

        return !br.IsNull && IsBr(br) && br.NextSibling.IsNull ? br : default;
    }

    // The first (or last) text in the subtree of `n` when it is the first thing there; the null node when something else comes first.
    private static MutableNode FirstTextLeaf(MutableNode n, bool forward)
    {
        for (int guard = 0; !n.IsNull && guard < MaxSteps; guard++)
        {
            if (IsText(n))
            {
                return n.Data.Length > 0 ? n : default;
            }

            if (!IsElement(n) || IsAtomic(n) || IsBr(n))
            {
                return default;
            }

            n = forward ? n.FirstChild : n.LastChild;
        }

        return default;
    }

    /// <summary>The start of the host's content.</summary>
    /// <summary>Whether the host holds nothing but objects on one line: no text, break or block to hit at its ends.</summary>
    public bool HoldsOnlyObjects()
    {
        bool any = false;
        for (MutableNode c = Host.FirstChild; !c.IsNull; c = c.NextSibling)
        {
            if (IsElement(c) && !IsBr(c) && !IsBlock(c) && (IsAtomic(c) || c.LocalName == "wbr"))
            {
                any = true;
            }
            else if (!IsText(c) || c.Data.Length > 0)
            {
                return false;
            }
        }

        return any;
    }

    public DomPoint Start() => Canonical(new DomPoint(Host, 0));

    /// <summary>The end of the host's content.</summary>
    public DomPoint End()
    {
        // The last thing that is not a trailing line break or empty text.
        MutableNode n = Host;
        while (true)
        {
            MutableNode last = n.LastChild;
            while (!last.IsNull && ((IsText(last) && last.Data.Length == 0) || (IsBr(last) && IsTrailingBr(last))))
            {
                last = last.PreviousSibling;
            }

            if (last.IsNull)
            {
                return new DomPoint(n, ChildCount(n));
            }

            if (IsText(last))
            {
                return new DomPoint(last, last.Data.Length);
            }

            if (!IsElement(last) || IsAtomic(last) || IsBr(last))
            {
                return new DomPoint(n, IndexOf(last) + 1);
            }

            n = last;
        }
    }

    // ------------------------------------------------------------------ steps

    /// <summary>
    /// One caret step, forward or backward: one grapheme cluster inside text, over a line break or an atomic element, or into the neighbouring
    /// block. Returns the point unchanged at the edge of the host.
    /// </summary>
    public DomPoint Step(DomPoint p, bool forward)
    {
        MutableNode cur, container;
        // A host holding only the white space of its markup shows nothing to step over (CSS Text 3 section 4.1: it collapses away).
        if (IsText(p.Node) && p.Node.Parent.Equals(Host) && p.Node.PreviousSibling.IsNull && p.Node.NextSibling.IsNull
            && p.Node.Data.AsSpan().Trim(" \t\r\n\f").IsEmpty && IsBlock(Host) && !PreservesSpaces(Host))
        {
            return p;
        }

        if (IsText(p.Node))
        {
            string d = p.Node.Data;
            if (forward && p.Offset < d.Length)
            {
                return new DomPoint(p.Node, p.Offset + GraphemeLength(d, p.Offset));
            }

            if (!forward && p.Offset > 0)
            {
                return new DomPoint(p.Node, PreviousBoundary(d, p.Offset));
            }

            container = p.Node.Parent;
            cur = forward ? p.Node.NextSibling : p.Node.PreviousSibling;
        }
        else
        {
            container = p.Node;
            cur = forward ? ChildAt(p.Node, p.Offset) : (p.Offset > 0 ? ChildAt(p.Node, p.Offset - 1) : default);
        }

        bool crossed = false;
        for (int guard = 0; guard < MaxSteps; guard++)
        {
            if (cur.IsNull)
            {
                if (container.IsNull || container.Equals(Host))
                {
                    return p;
                }

                crossed |= IsBlock(container);
                cur = forward ? container.NextSibling : container.PreviousSibling;
                container = container.Parent;
                continue;
            }

            if (IsText(cur))
            {
                string d = cur.Data;
                if (d.Length == 0 || IsCollapsedAway(cur))
                {
                    cur = forward ? cur.NextSibling : cur.PreviousSibling;
                    continue;
                }

                if (forward)
                {
                    return new DomPoint(cur, crossed ? 0 : GraphemeLength(d, 0));
                }

                // A preserved line feed that ends a block shows no line, so coming from the next block the caret stands before it.
                if (crossed && d[^1] == '\n' && PreservesBreaks(cur.Parent))
                {
                    return new DomPoint(cur, d.Length - 1);
                }

                return new DomPoint(cur, crossed ? d.Length : PreviousBoundary(d, d.Length));
            }

            if (!IsElement(cur) || IsHidden(cur))
            {
                // What is not shown is stepped over, and stays.
                cur = forward ? cur.NextSibling : cur.PreviousSibling;
                continue;
            }

            if (IsBr(cur))
            {
                if (IsTrailingBr(cur))
                {
                    if (crossed && BreakBefore(cur.Parent, cur))
                    {
                        // An empty line: its only content is the break that holds it open.
                        return new DomPoint(container, IndexOf(cur));
                    }

                    cur = forward ? cur.NextSibling : cur.PreviousSibling;
                    continue;
                }

                int bi = IndexOf(cur);
                return new DomPoint(container, forward ? (crossed ? bi : bi + 1) : bi);
            }

            if (IsAtomic(cur))
            {
                int ai = IndexOf(cur);
                return new DomPoint(container, forward ? (crossed ? ai : ai + 1) : (crossed ? ai + 1 : ai));
            }

            MutableNode child = forward ? cur.FirstChild : cur.LastChild;
            if (child.IsNull)
            {
                // A block that holds nothing takes no line, so a step past a block's edge goes on; list items and cells show without content.
                if (IsBlock(cur) && !(crossed && cur.LocalName is "div" or "p" && cur.GetAttribute("style") is null && cur.GetAttribute("class") is null && cur.GetAttribute("id") is null))
                {
                    return new DomPoint(cur, 0);
                }

                cur = forward ? cur.NextSibling : cur.PreviousSibling;
                continue;
            }

            crossed |= IsBlock(cur);
            container = cur;
            cur = child;
        }

        return p;
    }

    // White space between blocks, or alone in one, that collapses to nothing: the caret never stops in it.
    private bool IsCollapsedAway(MutableNode text)
    {
        foreach (char c in text.Data)
        {
            if (c is not (' ' or '\t' or '\n' or '\r' or '\f'))
            {
                return false;
            }
        }

        MutableNode p = text.PreviousSibling, n = text.NextSibling;
        return IsBlock(text.Parent) && (p.IsNull || IsBlock(p) || IsBr(p)) && (n.IsNull || IsBlock(n) || IsBr(n)) && !(p.IsNull && n.IsNull) && !PreservesBreaks(text.Parent);
    }

    /// <summary>A word step (Ctrl+arrow) inside one text node (<see cref="Forms.WordStops"/>); at a node's edge a plain step.</summary>
    public DomPoint StepWord(DomPoint p, bool forward)
    {
        if (!IsText(p.Node))
        {
            return Step(p, forward);
        }

        // A word runs on through inline elements, so the stop is sought in the text of the whole run on that side of the caret.
        var run = new List<MutableNode> { p.Node };
        for (MutableNode next = p.Node; run.Count < MaxWordNodes && !(next = TextBeside(next, forward)).IsNull;)
        {
            run.Add(next);
        }

        if (!forward)
        {
            run.Reverse();
        }

        var text = new System.Text.StringBuilder();
        foreach (MutableNode n in run)
        {
            text.Append(n.Data);
        }

        int at = forward ? p.Offset : text.Length - p.Node.Data.Length + p.Offset;
        if (forward ? at >= text.Length : at <= 0)
        {
            return Step(p, forward);
        }

        int stop = forward ? Forms.WordStops.Next(text.ToString(), at) : Forms.WordStops.Previous(text.ToString(), at);
        foreach (MutableNode n in run)
        {
            // At a seam a forward stop stays at the end of the node before it, a backward one goes to the start of the node after it.
            int length = n.Data.Length;
            if (stop < length || (stop == length && (forward || n.Equals(run[^1]))))
            {
                return new DomPoint(n, stop);
            }

            stop -= length;
        }

        return Step(p, forward);
    }

    private const int MaxWordNodes = 64;

    // The text node that follows on the same line within inline elements, or none where a block, a break or replaced content comes first.
    private MutableNode TextBeside(MutableNode from, bool forward)
    {
        MutableNode cur = forward ? from.NextSibling : from.PreviousSibling, container = from.Parent;
        for (int guard = 0; guard < MaxSteps; guard++)
        {
            if (cur.IsNull)
            {
                if (container.IsNull || container.Equals(Host) || IsBlock(container))
                {
                    break;
                }

                cur = forward ? container.NextSibling : container.PreviousSibling;
                container = container.Parent;
            }
            else if (IsText(cur))
            {
                if (cur.Data.Length > 0 && !IsCollapsedAway(cur))
                {
                    return cur;
                }

                cur = forward ? cur.NextSibling : cur.PreviousSibling;
            }
            else if (!IsElement(cur))
            {
                cur = forward ? cur.NextSibling : cur.PreviousSibling;
            }
            else if (IsBr(cur) || IsAtomic(cur) || IsBlock(cur))
            {
                break;
            }
            else
            {
                container = cur;
                cur = forward ? cur.FirstChild : cur.LastChild;
            }
        }

        return default;
    }

    private static bool IsWordChar(char c) => char.IsLetterOrDigit(c) || c == '_';

    /// <summary>The start and end of the word (or of the run of spaces or symbols) around an offset in a text node.</summary>
    public static void WordAt(string d, int offset, out int start, out int end)
    {
        offset = Math.Clamp(offset, 0, d.Length);
        if (d.Length == 0)
        {
            start = end = 0;
            return;
        }

        int at = offset < d.Length ? offset : offset - 1;
        char c = d[at];
        int kind = char.IsWhiteSpace(c) ? 0 : IsWordChar(c) ? 1 : 2;
        static int Kind(char x) => char.IsWhiteSpace(x) ? 0 : IsWordChar(x) ? 1 : 2;
        start = at;
        while (start > 0 && Kind(d[start - 1]) == kind)
        {
            start--;
        }

        end = at + 1;
        while (end < d.Length && Kind(d[end]) == kind)
        {
            end++;
        }
    }

    private static int GraphemeLength(string s, int at) => Math.Max(1, StringInfo.GetNextTextElementLength(s.AsSpan(at)));

    private static int PreviousBoundary(string s, int offset)
    {
        int i = 0, last = 0;
        while (i < offset)
        {
            last = i;
            i += GraphemeLength(s, i);
        }

        return i == offset ? last : Math.Max(0, i - GraphemeLength(s, last));
    }

    // ------------------------------------------------------------------ inserting

    /// <summary>
    /// Inserts text at a point (replacing nothing) and returns the point after it. Where HTML would collapse a typed space (after another space,
    /// at the start or at the end of a block) a no-break space goes in, and a no-break space left before a letter becomes a plain one again.
    /// </summary>
    public DomPoint InsertText(DomPoint p, string text, bool raw = false)
    {
        if (text.Length == 0)
        {
            return p;
        }

        MutableNode node = p.Node;
        int offset = p.Offset;
        if (IsElement(node) && node.LocalName is "br" or "img" or "embed" or "input" or "hr" or "wbr" && !node.Parent.IsNull)
        {
            // A caret inside an element that takes no content stands before it, after the text that ends there.
            offset = IndexOf(node);
            node = node.Parent;
            for (MutableNode s = offset > 0 ? ChildAt(node, offset - 1) : default; !s.IsNull; s = s.PreviousSibling)
            {
                MutableNode found = IsText(s) ? s : IsElement(s) && !IsBr(s) && !IsAtomic(s) && !IsBlock(s) ? LastTextIn(s) : default;
                if (!found.IsNull && (found.Data.AsSpan().ContainsAnyExcept(" \t\r\n") || s.PreviousSibling.IsNull))
                {
                    node = found;
                    offset = found.Data.Length;
                    break;
                }

                if (IsBr(s) || IsAtomic(s) || (IsElement(s) && IsBlock(s)))
                {
                    break;
                }
            }
        }

        if (!IsText(node))
        {
            MutableNode prev = offset > 0 ? ChildAt(node, offset - 1) : default;
            MutableNode next = ChildAt(node, offset);
            if (!prev.IsNull && IsText(prev))
            {
                node = prev;
                offset = prev.Data.Length;
            }
            else if (!next.IsNull && IsText(next))
            {
                node = next;
                offset = 0;
            }
            else
            {
                // A line that holds only its placeholder break gives the break up to the text.
                if (ChildCount(node) == 1 && IsBr(node.FirstChild) && offset <= 1)
                {
                    node.RemoveChild(node.FirstChild);
                    next = default;
                }

                MutableNode made = _doc.CreateTextNode(string.Empty);
                node.InsertBefore(made, next);
                node = made;
                offset = 0;
            }
        }

        if (!raw)
        {
            text = Spaced(node, offset, text);
        }

        node.InsertData(offset, text);
        int end = offset + text.Length;
        if (!raw && text.AsSpan().ContainsAny(' ', '\u00A0'))
        {
            for (int i = Math.Max(0, offset - 1); i < Math.Min(end + 1, node.Data.Length); i++)
            {
                if (IsSpace(node.Data[i]))
                {
                    NormalizeRun(node, i);
                    while (i + 1 < node.Data.Length && IsSpace(node.Data[i + 1]))
                    {
                        i++;
                    }
                }
            }
        }

        if (!raw && !text.AsSpan().ContainsAny(' ', '\u00A0') && offset > 0 && !PreservesSpaces(node.Parent.IsNull ? node : node.Parent))
        {
            Rebalance(node, offset - 1);
        }

        return new DomPoint(node, end);
    }

    private string Spaced(MutableNode node, int offset, string text)
    {
        if (PreservesSpaces(node.Parent.IsNull ? node : node.Parent) || text.IndexOf(' ') < 0)
        {
            return text;
        }

        string d = node.Data;
        char[] chars = text.ToCharArray();
        for (int i = 0; i < chars.Length; i++)
        {
            if (chars[i] != ' ')
            {
                continue;
            }

            char before = i > 0 ? chars[i - 1] : (offset > 0 ? d[offset - 1] : '\n');
            bool atEnd = i == chars.Length - 1 && offset >= d.Length;
            if (before is ' ' or '\n' || atEnd)
            {
                chars[i] = '\u00A0';
            }
        }

        return new string(chars);
    }

    // A no-break space between two non-space characters reads the same as a plain space and is what pasting or exporting wants.
    private static void Rebalance(MutableNode node, int index)
    {
        string d = node.Data;
        if (index < 0 || index >= d.Length - 1 || d[index] != '\u00A0')
        {
            return;
        }

        if ((index == 0 || d[index - 1] is not (' ' or '\u00A0')) && d[index + 1] is not (' ' or '\u00A0') && index > 0)
        {
            node.ReplaceData(index, 1, " ");
        }
    }

    // ------------------------------------------------------------------ white space after an edit

    /// <summary>
    /// Keeps the runs of spaces an edit left next to its point visible: a space that would collapse (at the start or end of a block, or next
    /// to another space) becomes a no-break space, so that a run alternates no-break space and space, ending in a no-break space at the end
    /// of a block; a lone space between words stays a space. Hosts that keep their spaces are left alone.
    /// </summary>
    public void NormalizeSpacesAround(DomPoint p)
    {
        if (p.Node.IsNull || p.Node.Parent.IsNull)
        {
            return;
        }

        if (ImageBefore(p) is { IsNull: false } image)
        {
            // An image put into a run of spaces keeps what follows it as it was; only the run it now ends is written afresh.
            SpacesEndingAt(image.PreviousSibling);
            return;
        }

        MutableNode here = IsText(p.Node) ? p.Node : default;
        if (here.IsNull)
        {
            MutableNode before = p.Offset > 0 ? ChildAt(p.Node, p.Offset - 1) : default;
            MutableNode after = ChildAt(p.Node, p.Offset);
            if (!before.IsNull && IsText(before))
            {
                NormalizeRun(before, before.Data.Length);
            }

            if (!after.IsNull && IsText(after))
            {
                NormalizeRun(after, 0);
            }
        }
        else
        {
            NormalizeRun(here, p.Offset, ownEdges: TypesText);
            if (p.Offset > 0)
            {
                // The point follows the text just typed, and the run of spaces before it is no longer at the end of its line.
                NormalizeRun(here, p.Offset - 1, ownEdges: TypesText);
            }
        }

        NormalizeSeam(p);
        // Typing brings no other space to the edge of a line: one that did not show there stays as it was written.
        MutableNode block = BlockOf(p.Node);
        if (block.IsNull || TypesText)
        {
            return;
        }

        NormalizeEdges(block);
        for (MutableNode sib = block.PreviousSibling; !sib.IsNull; sib = sib.PreviousSibling)
        {
            if (IsElement(sib) && IsBlock(sib))
            {
                NormalizeEdges(sib);
                break;
            }

            if (IsText(sib) && sib.Data.Length > 0 && sib.Data.Trim().Length > 0)
            {
                NormalizeRun(sib, sib.Data.Length);
                break;
            }

            if (!IsElement(sib) && !(IsText(sib) && sib.Data.Trim().Length == 0))
            {
                break;
            }

            if (IsElement(sib) && !IsBlock(sib))
            {
                if (LastTextIn(sib) is { IsNull: false } lt)
                {
                    NormalizeRun(lt, lt.Data.Length);
                }

                break;
            }
        }

        for (MutableNode sib = block.NextSibling; !sib.IsNull; sib = sib.NextSibling)
        {
            if (IsElement(sib) && IsBlock(sib))
            {
                NormalizeEdges(sib);
                break;
            }

            if (IsText(sib) && sib.Data.Length > 0 && sib.Data.Trim().Length > 0)
            {
                NormalizeRun(sib, 0);
                break;
            }

            if (!IsElement(sib) && !(IsText(sib) && sib.Data.Trim().Length == 0))
            {
                break;
            }

            if (IsElement(sib) && !IsBlock(sib))
            {
                if (FirstTextIn(sib) is { IsNull: false } ft)
                {
                    NormalizeRun(ft, 0);
                }

                break;
            }
        }
    }

    private void NormalizeEdges(MutableNode block)
    {
        MutableNode first = FirstTextIn(block), last = LastTextIn(block);
        if (!first.IsNull)
        {
            NormalizeRun(first, 0);
        }

        if (!last.IsNull)
        {
            NormalizeRun(last, last.Data.Length);
        }
    }

    private MutableNode FirstTextIn(MutableNode n)
    {
        // A loop, not recursion: inline elements can nest as deep as the document.
        MutableNode up = n, c = n.FirstChild;
        while (true)
        {
            if (c.IsNull)
            {
                if (up.Equals(n))
                {
                    return default;
                }

                c = up.NextSibling;
                up = up.Parent;
                continue;
            }

            if (IsText(c) && c.Data.Length > 0)
            {
                return c;
            }

            if (IsBr(c) || IsBlock(c))
            {
                // Ends the search of this element only; the search goes on after it.
                if (up.Equals(n))
                {
                    return default;
                }

                c = up.NextSibling;
                up = up.Parent;
                continue;
            }

            if (IsElement(c))
            {
                up = c;
                c = c.FirstChild;
                continue;
            }

            c = c.NextSibling;
        }
    }

    private MutableNode LastTextIn(MutableNode n)
    {
        // A loop, not recursion: inline elements can nest as deep as the document.
        MutableNode up = n, c = n.LastChild;
        while (true)
        {
            if (c.IsNull)
            {
                if (up.Equals(n))
                {
                    return default;
                }

                c = up.PreviousSibling;
                up = up.Parent;
                continue;
            }

            if (IsText(c) && c.Data.Length > 0)
            {
                return c;
            }

            if (IsBr(c) || IsBlock(c))
            {
                // Ends the search of this element only; the search goes on after it.
                if (up.Equals(n))
                {
                    return default;
                }

                c = up.PreviousSibling;
                up = up.Parent;
                continue;
            }

            if (IsElement(c))
            {
                up = c;
                c = c.LastChild;
                continue;
            }

            c = c.PreviousSibling;
        }
    }

    // Spaces that open a line never showed; a deletion that leaves only them before the caret takes them too, rather than
    // turning them into spaces that do.
    public DomPoint DropCollapsedLead(DomPoint caret)
    {
        MutableNode text = caret.Node;
        if (!IsText(text) || caret.Offset == 0 || caret.Offset != text.Data.Length || text.Data.AsSpan().ContainsAnyExcept(' ') || PreservesSpaces(text.Parent)
            || !TouchesBlockEdge(text, atEnd: false) || !TouchesBlockEdge(text, atEnd: true))
        {
            return caret;
        }

        text.DeleteData(0, caret.Offset);
        return Settle(new DomPoint(text, 0), default);
    }

    private static MutableNode ImageBefore(DomPoint p)
    {
        MutableNode before = !IsText(p.Node) ? (p.Offset > 0 ? ChildAt(p.Node, p.Offset - 1) : default) : p.Offset == 0 ? p.Node.PreviousSibling : default;
        return !before.IsNull && IsElement(before) && before.LocalName == "img" ? before : default;
    }

    // Alternates no-break space and space in the run that ends a text, ending in a no-break space.
    private void SpacesEndingAt(MutableNode text)
    {
        if (text.IsNull || !IsText(text) || PreservesSpaces(text.Parent))
        {
            return;
        }

        string d = text.Data;
        int s = d.Length;
        while (s > 0 && IsSpace(d[s - 1]))
        {
            s--;
        }

        int n = d.Length - s;
        if (n == 0 || d.AsSpan(s).IndexOf('\u00A0') < 0)
        {
            return;
        }

        var run = new char[n];
        for (int k = 0; k < n; k++)
        {
            run[k] = k % 2 == 0 || k == n - 1 ? '\u00A0' : ' ';
        }

        if (!d.AsSpan(s).SequenceEqual(run))
        {
            text.ReplaceData(s, n, new string(run));
        }
    }

    // A run of spaces can be split between two text nodes at the point, each with one space that looks like a word gap on its own.
    private void NormalizeSeam(DomPoint p)
    {
        MutableNode before = p.Node, after = default;
        if (!IsText(before))
        {
            before = p.Offset > 0 ? ChildAt(p.Node, p.Offset - 1) : default;
        }
        else if (p.Offset == 0)
        {
            (before, after) = (TextBeside(p.Node, forward: false), p.Node);
        }
        else if (p.Offset < before.Data.Length)
        {
            return;
        }

        if (before.IsNull || !IsText(before))
        {
            return;
        }

        after = after.IsNull ? TextBeside(before, forward: true) : after;
        if (JoinsBlocks && !after.IsNull && after.Equals(before.NextSibling) && before.Data.Length > 0 && after.Data.Length > 0
            && IsSpace(before.Data[^1]) && IsSpace(after.Data[0]) && (before.Data[^1] == '\u00A0' || after.Data[0] == '\u00A0') && !PreservesSpaces(before.Parent))
        {
            NormalizeSplitRun(before, after);
            return;
        }

        if (!after.IsNull && after.Equals(before.NextSibling) && after.Data.StartsWith("\u00A0\u00A0", StringComparison.Ordinal) && !before.Data.EndsWith(' ') && !before.Data.EndsWith('\u00A0'))
        {
            NormalizeRun(after, 0);
        }

        if (!after.IsNull && before.Data.EndsWith(' ') && after.Data.StartsWith(' ') && !PreservesSpaces(before.Parent) && !PreservesSpaces(after.Parent))
        {
            after.ReplaceData(0, 1, "\u00A0");
        }
    }

    private static bool IsSpace(char c) => c is ' ' or '\u00A0';

    // A run of spaces that a join left in two text nodes is written as the one run it shows as, without moving an offset in either.
    private void NormalizeSplitRun(MutableNode before, MutableNode after)
    {
        string a = before.Data, b = after.Data;
        int i = a.Length, e = 0;
        while (i > 0 && IsSpace(a[i - 1]))
        {
            i--;
        }

        while (e < b.Length && IsSpace(b[e]))
        {
            e++;
        }

        int head = a.Length - i, n = head + e;
        bool atStart = i == 0 && TouchesBlockEdge(before, atEnd: false);
        bool atEnd = e == b.Length && TouchesBlockEdge(after, atEnd: true);
        var run = new char[n];
        for (int k = 0; k < n; k++)
        {
            run[k] = k % 2 == 0 || (atEnd && k == n - 1) || (atStart && k == 0) ? '\u00A0' : ' ';
        }

        if (!a.AsSpan(i).SequenceEqual(run.AsSpan(0, head)))
        {
            before.ReplaceData(i, head, new string(run, 0, head));
        }

        if (!b.AsSpan(0, e).SequenceEqual(run.AsSpan(head)))
        {
            after.ReplaceData(0, e, new string(run, head, e));
        }
    }

    // With <paramref name="ownEdges"/>, the text the caret is in counts its own ends as edges: a space there is written so that it shows
    // whatever comes beside it (observed in Chrome).
    private void NormalizeRun(MutableNode text, int offset, bool ownEdges = false)
    {
        if (!IsText(text) || PreservesSpaces(text.Parent.IsNull ? text : text.Parent))
        {
            return;
        }

        string d = text.Data;
        int s = Math.Min(offset, d.Length), e = s;
        while (s > 0 && IsSpace(d[s - 1]))
        {
            s--;
        }

        while (e < d.Length && IsSpace(d[e]))
        {
            e++;
        }

        int n = e - s;
        if (n == 0 || (d.AsSpan(s, n).IndexOf('\u00A0') < 0 && ((s > 0 && d[s - 1] is '\n' or '\t' or '\r') || (e < d.Length && d[e] is '\n' or '\t' or '\r'))))
        {
            return;
        }

        bool atStart = s == 0 && (ownEdges || TouchesBlockEdge(text, atEnd: false));
        bool atEnd = e == d.Length && (ownEdges || TouchesBlockEdge(text, atEnd: true));
        var run = new char[n];
        for (int k = 0; k < n; k++)
        {
            // A lone space between words stays a space. Longer runs alternate no-break space and space from the start, and a run that
            // ends a block ends in a no-break space, because a plain space there would collapse.
            bool nbsp = KeepsNoBreakSpaces
                ? d[s + k] == '\u00A0' || (k > 0 && run[k - 1] == ' ') || (k == 0 && atStart) || (k == n - 1 && atEnd)
                : !(n == 1 && !atStart && !atEnd) && (k % 2 == 0 || (atEnd && k == n - 1));
            run[k] = nbsp ? '\u00A0' : ' ';
        }

        if (!d.AsSpan(s, n).SequenceEqual(run))
        {
            text.ReplaceData(s, n, new string(run));
        }
    }

    // Whether nothing visible lies between the text and the edge of its block on that side: a block boundary or a line break ends the search.
    private bool TouchesBlockEdge(MutableNode text, bool atEnd)
    {
        MutableNode n = text;
        while (!n.IsNull)
        {
            MutableNode sib = atEnd ? n.NextSibling : n.PreviousSibling;
            while (!sib.IsNull)
            {
                if (IsText(sib))
                {
                    if (sib.Data.Length > 0)
                    {
                        return false;
                    }
                }
                else if (IsElement(sib))
                {
                    if (IsBr(sib) || IsBlock(sib) || (atEnd && string.Equals(sib.GetAttribute("contenteditable"), "false", StringComparison.OrdinalIgnoreCase)))
                    {
                        return true;
                    }

                    if ((atEnd ? FirstTextIn(sib) : LastTextIn(sib)) is { IsNull: false })
                    {
                        return false;
                    }
                }

                sib = atEnd ? sib.NextSibling : sib.PreviousSibling;
            }

            MutableNode parent = n.Parent;
            if (parent.IsNull || IsBlock(parent))
            {
                return true;
            }

            n = parent;
        }

        return true;
    }

    /// <summary>
    /// Writes the points of a one-step deletion the way browsers report them: a line break that is deleted is the element range around it;
    /// a point beside an element that is not text moves into the neighbouring text; a join of two blocks reaches over the white space and
    /// the last break that do not show on either side; and an element that goes as a whole is the range around it.
    /// </summary>
    public void ShapeDeleteRange(ref DomPoint from, ref DomPoint to)
    {
        if (!IsText(from.Node) && !from.Node.Equals(to.Node) && ChildAt(from.Node, from.Offset) is { IsNull: false } crossed && IsBr(crossed))
        {
            to = new DomPoint(from.Node, from.Offset + 1);
            // A break that is all an inline element holds takes the element with it.
            while (!from.Node.Equals(Host) && !IsBlock(from.Node) && from.Offset == 0 && ChildCount(from.Node) == 1)
            {
                from = new DomPoint(from.Node.Parent, IndexOf(from.Node));
                to = new DomPoint(from.Node, from.Offset + 1);
            }

            return;
        }

        if (!IsText(from.Node) && from.Offset > 0 && ChildAt(from.Node, from.Offset - 1) is { IsNull: false } before && IsText(before))
        {
            from = new DomPoint(before, before.Data.Length);
        }

        if (!BlockOf(from.Node).Equals(BlockOf(to.Node)))
        {
            ShapeJoin(ref from, ref to);
        }
        else if (!ShapeAcrossObject(ref from, ref to))
        {
            ShapeEmptiedElements(ref from, ref to);
        }
    }

    private void ShapeJoin(ref DomPoint from, ref DomPoint to)
    {
        bool rightCollapses = IsText(to.Node) && !PreservesSpaces(to.Node.Parent);
        if (rightCollapses)
        {
            string data = to.Node.Data;
            int i = to.Offset;
            while (i < data.Length && data[i] is ' ' or '\t' or '\n' or '\r')
            {
                i++;
            }

            to = new DomPoint(to.Node, i);
        }

        // The break that holds an empty block open is taken with it.
        if (!IsText(to.Node) && to.Offset == 0 && ChildAt(to.Node, 0) is { IsNull: false } only && IsBr(only) && only.NextSibling.IsNull)
        {
            to = new DomPoint(to.Node, 1);
        }

        if (!IsText(from.Node))
        {
            return;
        }

        if (rightCollapses && !PreservesSpaces(from.Node.Parent))
        {
            string data = from.Node.Data;
            int i = from.Offset;
            while (i > 0 && data[i - 1] is ' ' or '\t' or '\n' or '\r')
            {
                i--;
            }

            from = new DomPoint(from.Node, i);
        }

        // A break that ends the first block shows nothing and goes with the join.
        if (from.Offset == from.Node.Data.Length && from.Node.NextSibling is { IsNull: false } last && IsBr(last) && last.NextSibling.IsNull)
        {
            from = new DomPoint(last.Parent, IndexOf(last));
        }
    }

    // Images and rules between two texts of one parent: the range is the one around them.
    private bool ShapeAcrossObject(ref DomPoint from, ref DomPoint to)
    {
        MutableNode left = from.Node, right = to.Node;
        if (!IsText(left) || !IsText(right) || left.Equals(right) || !left.Parent.Equals(right.Parent) || from.Offset != left.Data.Length || to.Offset != 0)
        {
            return false;
        }

        bool rule = false, found = false;
        for (MutableNode n = left.NextSibling; !n.Equals(right); n = n.NextSibling)
        {
            if (n.IsNull || !IsElement(n) || n.LocalName is not ("img" or "hr" or "br"))
            {
                return false;
            }

            rule |= n.LocalName == "hr";
            found |= n.LocalName != "br";
        }

        if (!found)
        {
            return false;
        }

        // The spaces before a rule end a line and show nothing.
        int end = left.Data.Length;
        while (rule && !PreservesSpaces(left.Parent) && end > 0 && left.Data[end - 1] == ' ')
        {
            end--;
        }

        from = end < left.Data.Length ? new DomPoint(left, end) : new DomPoint(left.Parent, IndexOf(left) + 1);
        to = new DomPoint(right.Parent, IndexOf(right));
        return true;
    }

    // Deleting all an inline element holds takes the element, so the range is around it.
    private void ShapeEmptiedElements(ref DomPoint from, ref DomPoint to)
    {
        if (!IsText(from.Node) || from.Offset != 0)
        {
            return;
        }

        bool within = to.Node.Equals(from.Node);
        if (within && to.Offset != from.Node.Data.Length)
        {
            return;
        }

        MutableNode n = from.Node;
        while (!n.Parent.IsNull && !n.Parent.Equals(Host) && !IsBlock(n.Parent) && n.Parent.FirstChild.Equals(n) && n.Parent.LastChild.Equals(n))
        {
            n = n.Parent;
        }

        if (n.Equals(from.Node))
        {
            return;
        }

        from = new DomPoint(n.Parent, IndexOf(n));
        if (within)
        {
            to = new DomPoint(n.Parent, from.Offset + 1);
        }
    }

    /// <summary>Inserts a line break element (or, in plain text, a line feed) and returns the point after it.</summary>
    public DomPoint InsertLineBreak(DomPoint p)
    {
        if (Plain && PlainTakesLineFeeds(p))
        {
            // Browsers keep the line feed as a text node of its own, so the caret lands at the start of the text that follows it.
            DomPoint split = SplitText(p);
            MutableNode feed = _doc.CreateTextNode("\n");
            split.Node.InsertBefore(feed, ChildAt(split.Node, split.Offset));
            return !feed.NextSibling.IsNull && IsText(feed.NextSibling) ? new DomPoint(feed.NextSibling, 0) : new DomPoint(split.Node, IndexOf(feed) + 1);
        }

        if (PreservesBreaks(IsText(p.Node) ? p.Node.Parent : p.Node))
        {
            return InsertLineFeed(p);
        }

        DomPoint at = SplitText(p);
        MutableNode br = _doc.CreateElement("br");
        MutableNode parent = at.Node;
        parent.InsertBefore(br, ChildAt(parent, at.Offset));
        if (IsTrailingBr(br))
        {
            // The last break of a block shows no new line, so a second one holds the line the caret moves to.
            parent.InsertBefore(_doc.CreateElement("br"), br.NextSibling);
        }

        return Canonical(new DomPoint(parent, IndexOf(br) + 1));
    }

    // A plaintext-only host takes a line feed, which shows as a break unless the author's styles collapse it.
    public bool PlainTakesLineFeeds(DomPoint p)
    {
        MutableNode n = IsText(p.Node) ? p.Node.Parent : p.Node;
        return PreservesBreaks(n) || AuthorWhiteSpace?.Invoke(n, n) != true;
    }

    // Where line feeds are preserved, a line break is one, in the text it stands in.
    private DomPoint InsertLineFeed(DomPoint p)
    {
        MutableNode text = p.Node;
        int offset = p.Offset;
        if (!IsText(text))
        {
            MutableNode prev = offset > 0 ? ChildAt(p.Node, offset - 1) : default, next = ChildAt(p.Node, offset);
            if (!prev.IsNull && IsText(prev))
            {
                (text, offset) = (prev, prev.Data.Length);
            }
            else if (!next.IsNull && IsText(next))
            {
                (text, offset) = (next, 0);
            }
            else
            {
                text = _doc.CreateTextNode(string.Empty);
                p.Node.InsertBefore(text, next);
                offset = 0;
            }
        }

        text.InsertData(offset, "\n");
        if (offset + 1 == text.Data.Length && EndsItsBlock(text))
        {
            // The line feed that ends a block shows no new line, so a second one holds the line the caret moves to.
            text.InsertData(offset + 1, "\n");
        }

        return new DomPoint(text, offset + 1);
    }

    // Nothing of this block, up to the host's end, shows after the node.
    private bool EndsItsBlock(MutableNode n)
    {
        for (int guard = 0; guard++ < MaxSteps;)
        {
            for (MutableNode s = n.NextSibling; !s.IsNull; s = s.NextSibling)
            {
                if (IsText(s) ? s.Data.Length > 0 : IsElement(s))
                {
                    return IsElement(s) && !IsBr(s) && IsBlock(s);
                }
            }

            MutableNode parent = n.Parent;
            if (parent.IsNull || parent.Equals(Host) || IsBlock(parent))
            {
                return true;
            }

            n = parent;
        }

        return true;
    }

    /// <summary>
    /// Inserts parsed content at a point (<c>insertHTML</c>, <c>insertImage</c>) and returns the point after it. Markup goes outside the
    /// formatting elements around the point; text alone stays inside them.
    /// </summary>
    public DomPoint InsertNodes(DomPoint p, List<MutableNode> nodes, bool splitParagraph = false)
    {
        if (nodes.Count == 0)
        {
            return p;
        }

        bool markup = nodes.Exists(IsElement);
        DomPoint pos = SplitText(p);
        MutableNode parent = pos.Node;
        int index = pos.Offset;
        if (ChildCount(parent) == 1 && IsBr(parent.FirstChild) && IsBlock(parent))
        {
            // A placeholder break gives way to the content.
            parent.RemoveChild(parent.FirstChild);
            index = 0;
        }

        if (markup)
        {
            MutableNode top = parent;
            // Pasted blocks do not nest in a paragraph or a heading either: it is split around them.
            while (!top.IsNull && !top.Equals(Host) && (IsFormatting(top) || (splitParagraph && IsElement(top) && top.LocalName is "p" or "h1" or "h2" or "h3" or "h4" or "h5" or "h6")))
            {
                top = top.Parent;
            }

            if (!top.IsNull && !top.Equals(parent))
            {
                index = SplitUp(new DomPoint(parent, index), top);
                parent = top;
            }
        }

        MutableNode before = ChildAt(parent, index);
        if (splitParagraph)
        {
            // A half the split left with nothing goes.
            if (!before.IsNull && IsElement(before) && before.LocalName == "p" && before.FirstChild.IsNull)
            {
                MutableNode next = before.NextSibling;
                parent.RemoveChild(before);
                before = next;
            }

            MutableNode last0 = before.IsNull ? parent.LastChild : before.PreviousSibling;
            if (!last0.IsNull && IsElement(last0) && last0.LocalName == "p" && last0.FirstChild.IsNull)
            {
                parent.RemoveChild(last0);
            }
        }

        foreach (MutableNode node in nodes)
        {
            parent.InsertBefore(node, before);
        }

        // The caret goes to the end of the inserted text.
        MutableNode last = nodes[^1];
        return LastTextIn(last) is { IsNull: false } text ? new DomPoint(text, text.Data.Length)
            : IsText(last) ? new DomPoint(last, last.Data.Length) : Canonical(new DomPoint(parent, IndexOf(last) + 1));
    }

    private bool IsFormatting(MutableNode n) =>
        IsElement(n) && !IsBlock(n) && n.LocalName is "b" or "strong" or "i" or "em" or "u" or "s" or "strike" or "sub" or "sup" or "font" or "span";

    // Splits the text node at a point so that the point is between children.
    private static DomPoint SplitText(DomPoint p)
    {
        if (!IsText(p.Node))
        {
            return p;
        }

        MutableNode t = p.Node;
        int len = t.Data.Length;
        MutableNode parent = t.Parent;
        if (p.Offset <= 0)
        {
            return new DomPoint(parent, IndexOf(t));
        }

        if (p.Offset >= len)
        {
            return new DomPoint(parent, IndexOf(t) + 1);
        }

        MutableNode tail = t.SplitText(p.Offset);
        return new DomPoint(parent, IndexOf(tail));
    }

    /// <summary>
    /// Splits the block at a point in two (Enter): the content after the point moves to a new block after the first. Content directly in the host
    /// moves to a new <c>div</c>. Returns the start of the new block.
    /// </summary>
    // Where typing at a caret goes: before or after a link whose start or end the caret is at, not into it, as browsers do.
    public DomPoint OutOfLink(DomPoint p)
    {
        // The same caret may be given between elements, which the text beside it settles.
        DomPoint given = p;
        p = Canonical(p);
        if (!IsText(p.Node))
        {
            return given;
        }

        MutableNode link = LinkAround(p.Node);
        if (link.IsNull)
        {
            // The start of the text after a link is the same place as the link's end, which typing leaves.
            for (MutableNode n = p.Node; p.Offset == 0 && !n.Equals(Host) && !IsBlock(n); n = n.Parent)
            {
                MutableNode before = n.PreviousSibling;
                if (!before.IsNull)
                {
                    return IsElement(before) && !LinkAround(before).IsNull ? new DomPoint(n.Parent, IndexOf(n)) : given;
                }
            }

            return given;
        }

        bool start = p.Offset == 0, end = p.Offset >= p.Node.Data.Length;
        for (MutableNode n = p.Node; !n.Equals(link) && (start || end); n = n.Parent)
        {
            for (MutableNode s = n.PreviousSibling; start && !s.IsNull; s = s.PreviousSibling)
            {
                start = IsText(s) && s.Data.Length == 0;
            }

            for (MutableNode s = n.NextSibling; end && !s.IsNull; s = s.NextSibling)
            {
                end = (IsText(s) && s.Data.Length == 0) || (IsElement(s) && IsBr(s) && s.NextSibling.IsNull);
            }
        }

        return start ? new DomPoint(link.Parent, IndexOf(link)) : end ? new DomPoint(link.Parent, IndexOf(link) + 1) : given;
    }

    // Types over characters of one text node inside a link: the new text goes in before the old comes out, so the link is never
    // empty and the text stays in it. False elsewhere.
    public bool TryTypeOverInLink(DomPoint s, DomPoint e, string text, out DomPoint after)
    {
        after = e;
        if (!s.Node.Equals(e.Node) || !IsText(s.Node) || e.Offset <= s.Offset || LinkAround(s.Node).IsNull)
        {
            return false;
        }

        DomPoint end = InsertText(e, text);
        s.Node.DeleteData(s.Offset, e.Offset - s.Offset);
        after = new DomPoint(end.Node, end.Offset - (e.Offset - s.Offset));
        return true;
    }

    public MutableNode LinkAround(MutableNode n)
    {
        for (; !n.IsNull && !n.Equals(Host); n = n.Parent)
        {
            if (IsElement(n) && n.LocalName == "a" && n.GetAttribute("href") is not null)
            {
                return n;
            }
        }

        return default;
    }

    public DomPoint InsertParagraph(DomPoint p)
    {
        // A caret inside an element that takes no content stands before it, and ends no list from there.
        bool inVoid = IsElement(p.Node) && p.Node.LocalName is "br" or "wbr" or "img" or "embed" or "input" or "hr" && !p.Node.Equals(Host);
        if (inVoid)
        {
            p = new DomPoint(p.Node.Parent, IndexOf(p.Node));
        }

        // A plaintext-only host takes no new element of its own, but a block already in it splits as any block does.
        MutableNode block = BlockOf(p.Node);
        if (block.Equals(Host) && (Plain || !TakesParagraphs))
        {
            return InsertLineBreak(p);
        }

        // A flex or grid item splits on its own.
        for (MutableNode e = p.Node; !e.IsNull && !e.Equals(block) && !e.Equals(Host); e = e.Parent)
        {
            if (IsElement(e) && IsItem(e))
            {
                block = e;
                break;
            }
        }

        // Preformatted text takes a break, not a second element.
        if (!block.Equals(Host) && block.LocalName is "pre" or "listing")
        {
            return BreakPreformatted(p);
        }

        if (!inVoid && !block.Equals(Host) && block.LocalName == "li" && !HasText(block) && IsList(block.Parent) && !block.Parent.Equals(Host))
        {
            return LeaveList(block);
        }

        DomPoint pos = SplitText(p);
        // Split the inline elements between the point and the block. Formatting is split even at its edge, so that the empty line keeps
        // it, but not that of a link's text: the empty line is no part of the link.
        bool linked = false;
        for (MutableNode e = pos.Node; !e.IsNull && !e.Equals(block); e = e.Parent)
        {
            linked |= IsElement(e) && e.LocalName == "a";
        }

        int guard = 0;
        while (!pos.Node.Equals(block) && guard++ < MaxSteps)
        {
            MutableNode el = pos.Node;
            MutableNode parent = el.Parent;
            if (parent.IsNull)
            {
                return p;
            }

            int count = ChildCount(el);
            bool carries = !linked && IsFormatting(el);
            if (pos.Offset <= 0 && !carries)
            {
                pos = new DomPoint(parent, IndexOf(el));
            }
            else if (pos.Offset >= count && !carries)
            {
                pos = new DomPoint(parent, IndexOf(el) + 1);
            }
            else
            {
                MutableNode clone = el.CloneNode(false);
                clone.RemoveAttribute("id");
                MutableNode move = ChildAt(el, pos.Offset);
                parent.InsertBefore(clone, el.NextSibling);
                while (!move.IsNull)
                {
                    MutableNode next = move.NextSibling;
                    clone.AppendChild(move);
                    move = next;
                }

                pos = new DomPoint(parent, IndexOf(clone));
            }
        }

        MutableNode made;
        if (block.Equals(Host) && pos.Offset == 0 && ChildCount(Host) > 0)
        {
            // Enter before the first line of content puts an empty line above it and leaves the caret with the content, as browsers do.
            MutableNode blank = _doc.CreateElement(ParagraphTag);
            blank.AppendChild(_doc.CreateElement("br"));
            Host.InsertBefore(blank, Host.FirstChild);
            return Canonical(new DomPoint(Host, 1));
        }

        MutableNode m = ChildAt(block, pos.Offset);
        bool ends = true;
        for (MutableNode x = m; ends && !x.IsNull; x = x.NextSibling)
        {
            ends = !HasText(x);
        }

        if (block.Equals(Host))
        {
            made = _doc.CreateElement(ParagraphTag);
            block.AppendChild(made);
        }
        else
        {
            // After a heading comes a paragraph, and a term and its description follow each other.
            string name = block.LocalName;
            string next = !ends ? name : name is "h1" or "h2" or "h3" or "h4" or "h5" or "h6" ? ParagraphTag : name == "dt" ? "dd" : name == "dd" ? "dt" : name;
            made = next == name ? block.CloneNode(false) : _doc.CreateElement(next);
            made.RemoveAttribute("id");
            block.Parent.InsertBefore(made, block.NextSibling);
        }

        while (!m.IsNull && !m.Equals(made))
        {
            MutableNode next = m.NextSibling;
            made.AppendChild(m);
            m = next;
        }

        if (!PreservesBreaks(block))
        {
            // Spaces the split leaves at the edge of a line with nothing else beside them never showed, and go.
            bool nothingAfter = !HasVisibleText(made), nothingBefore = !block.Equals(Host) && !HasVisibleText(block);
            if (nothingAfter && !block.Equals(Host))
            {
                TrimEdge(block, atStart: false);
            }

            if (nothingAfter || nothingBefore)
            {
                TrimEdge(made, atStart: true);
            }
        }

        // A line that starts right after a break inside loose text of the host has its empty predecessor as a break of its own.
        if (block.Equals(Host) && made.PreviousSibling is { IsNull: false } broke && IsBr(broke) && HasText(made))
        {
            Host.InsertBefore(_doc.CreateElement("br"), made);
        }

        if (!block.Equals(Host))
        {
            CloseSplitHalf(block, atStart: false);
        }

        MutableNode caret = CloseSplitHalf(made, atStart: true);

        // A paragraph that is a list item's own splits the item with it.
        if (!block.Equals(Host) && block.LocalName is "p" or "div" && block.Parent is var item && !item.Equals(Host) && IsElement(item) && item.LocalName is "li" or "dt" or "dd")
        {
            MutableNode second = item.CloneNode(false);
            second.RemoveAttribute("id");
            item.Parent.InsertBefore(second, item.NextSibling);
            for (MutableNode x = made; !x.IsNull;)
            {
                MutableNode next = x.NextSibling;
                second.AppendChild(x);
                x = next;
            }
        }

        return Canonical(new DomPoint(caret, 0));
    }

    // Ends one half of a split block. A half with nothing to show keeps a break, inside the formatting it was split with; in the other, the
    // empty halves of split elements go. Returns where a caret at the start of the half is.
    private MutableNode CloseSplitHalf(MutableNode half, bool atStart)
    {
        if (!HasText(half))
        {
            // A break that stayed outside the formatting the half was split with goes inside it.
            MutableNode only = half.LastChild;
            while (!only.IsNull && IsElement(only) && !IsBr(only) && !only.LastChild.IsNull)
            {
                only = only.LastChild;
            }

            if (!only.IsNull && IsBr(only) && only.PreviousSibling is { IsNull: false } empty && !HasContent(empty) && IsFormatting(empty))
            {
                only.Remove();
            }

            if (HasContent(half))
            {
                return half;
            }

            MutableNode inner = half;
            while (true)
            {
                MutableNode edge = atStart ? inner.FirstChild : inner.LastChild;
                if (edge.IsNull || !IsElement(edge) || !IsFormatting(edge))
                {
                    break;
                }

                inner = edge;
            }

            inner.AppendChild(_doc.CreateElement("br"));
            return inner;
        }

        for (MutableNode x = atStart ? half.FirstChild : half.LastChild; !x.IsNull && IsElement(x) && !IsAtomic(x) && !IsBr(x) && x.LocalName != "wbr";)
        {
            if (HasContent(x))
            {
                x = atStart ? x.FirstChild : x.LastChild;
                continue;
            }

            MutableNode parent = x.Parent;
            parent.RemoveChild(x);
            x = atStart ? parent.FirstChild : parent.LastChild;
        }

        return half;
    }

    // Whether there is anything but breaks to show under or at a node.
    private static bool HasText(MutableNode n)
    {
        if (IsText(n))
        {
            return n.Data.Length > 0;
        }

        if (!IsElement(n) || IsBr(n))
        {
            return false;
        }

        if (IsAtomic(n))
        {
            return true;
        }

        for (MutableNode c = n.FirstChild; !c.IsNull; c = c.NextSibling)
        {
            if (HasText(c))
            {
                return true;
            }
        }

        return false;
    }

    private static bool HasVisibleText(MutableNode n)
    {
        if (IsText(n))
        {
            return n.Data.AsSpan().IndexOfAnyExcept(" \t\r\n") >= 0;
        }

        if (IsAtomic(n))
        {
            return true;
        }

        for (MutableNode c = n.FirstChild; !c.IsNull; c = c.NextSibling)
        {
            if (HasVisibleText(c))
            {
                return true;
            }
        }

        return false;
    }

    private static void TrimEdge(MutableNode block, bool atStart)
    {
        MutableNode t = atStart ? FirstTextLeaf(block, forward: true) : FirstTextLeaf(block, forward: false);
        if (t.IsNull)
        {
            return;
        }

        string data = t.Data, trimmed = atStart ? data.TrimStart(' ', '\t', '\r', '\n') : data.TrimEnd(' ', '\t', '\r', '\n');
        if (trimmed.Length != data.Length)
        {
            t.ReplaceData(0, data.Length, trimmed);
        }
    }

    // Enter in preformatted text is a break element; at the end of the text a second one makes the new line show.
    private DomPoint BreakPreformatted(DomPoint p)
    {
        DomPoint pos = SplitText(p);
        MutableNode br = _doc.CreateElement("br"), next = ChildAt(pos.Node, pos.Offset);
        pos.Node.InsertBefore(br, next);
        if (next.IsNull && br.Parent.Equals(BlockOf(br.Parent)) || (!next.IsNull && IsText(next) && next.Data.Length == 0))
        {
            pos.Node.InsertBefore(_doc.CreateElement("br"), next);
        }

        return Canonical(new DomPoint(pos.Node, pos.Offset + 1));
    }

    private static bool IsList(MutableNode n) => !n.IsNull && IsElement(n) && n.LocalName is "ul" or "ol";

    // Enter in an empty list item ends the list there: the item becomes a paragraph, or an item of the list around.
    private DomPoint LeaveList(MutableNode item)
    {
        MutableNode list = item.Parent, outer = list.Parent;
        if (!item.NextSibling.IsNull && HasText(list) && HasElementAfter(item))
        {
            MutableNode rest = list.CloneNode(false);
            rest.RemoveAttribute("id");
            outer.InsertBefore(rest, list.NextSibling);
            while (!item.NextSibling.IsNull)
            {
                rest.AppendChild(item.NextSibling);
            }
        }

        MutableNode made = item;
        bool nested = IsList(outer) || (IsElement(outer) && outer.LocalName == "li" && !outer.Equals(Host));
        if (!nested)
        {
            made = _doc.CreateElement(ParagraphTag);
            while (!item.FirstChild.IsNull)
            {
                made.AppendChild(item.FirstChild);
            }

            item.Remove();
        }

        if (IsList(outer))
        {
            outer.InsertBefore(made, list.NextSibling);
        }
        else if (nested)
        {
            outer.Parent.InsertBefore(made, outer.NextSibling);
        }
        else
        {
            outer.InsertBefore(made, list.NextSibling);
        }

        if (!HasElementChild(list))
        {
            list.Remove();
        }

        EnsurePlaceholder(made);
        return Canonical(new DomPoint(made, 0));
    }

    private static bool HasElementAfter(MutableNode n)
    {
        for (MutableNode s = n.NextSibling; !s.IsNull; s = s.NextSibling)
        {
            if (IsElement(s))
            {
                return true;
            }
        }

        return false;
    }

    private static bool HasElementChild(MutableNode n) => !n.FirstChild.IsNull && (IsElement(n.FirstChild) || HasElementAfter(n.FirstChild));

    /// <summary>Whether the block at the point holds no more than the break that keeps it open.</summary>
    public bool IsEmptyLine(DomPoint p)
    {
        MutableNode block = p.Node.IsNull ? default : BlockOf(p.Node);
        return !block.IsNull && !block.FirstChild.IsNull && block.FirstChild.Equals(block.LastChild) && IsBr(block.FirstChild);
    }

    // A block with nothing in it shows no line; a break keeps one open.
    private void EnsurePlaceholder(MutableNode block)
    {
        // An inline host is part of a line of its parent, which a break inside it would end.
        if (block.IsNull || !IsElement(block) || HasContent(block) || (block.Equals(Host) && !_isBlock(block)))
        {
            return;
        }

        block.AppendChild(_doc.CreateElement("br"));
    }

    private static bool HasContent(MutableNode n)
    {
        MutableNode up = n, c = n.FirstChild;
        while (true)
        {
            if (c.IsNull)
            {
                if (up.Equals(n))
                {
                    return false;
                }

                c = up.NextSibling;
                up = up.Parent;
                continue;
            }

            if (IsText(c))
            {
                if (c.Data.Length > 0)
                {
                    return true;
                }
            }
            else if (IsElement(c))
            {
                if (IsBr(c) || IsAtomic(c))
                {
                    return true;
                }

                up = c;
                c = c.FirstChild;
                continue;
            }

            c = c.NextSibling;
        }
    }

    // ------------------------------------------------------------------ deleting

    /// <summary>
    /// Deletes the range from <paramref name="a"/> to <paramref name="b"/> (document order). When it joins two blocks, the rest of the second
    /// moves into the first. Returns the point where the caret goes.
    /// </summary>
    public DomPoint DeleteRange(DomPoint a, DomPoint b)
    {
        // The formatting and links around the two ends go when the deletion leaves them nothing to hold.
        List<MutableNode> around = [];
        foreach (MutableNode end in (MutableNode[])[a.Node, b.Node])
        {
            for (MutableNode e = IsText(end) ? end.Parent : end; !e.IsNull && !e.Equals(Host); e = e.Parent)
            {
                if (PrunesEmptied && (IsFormatting(e) || (IsElement(e) && e.LocalName == "a" && !IsBlock(e))) && !IsItem(e) && !InsideItem(e) && HasContent(e))
                {
                    around.Add(e);
                }
            }
        }

        DomPoint caret = DeleteBetween(a, b);
        foreach (MutableNode e in around)
        {
            if (e.Parent.IsNull || HasContent(e) || e.Equals(KeptLink) || (KeepsTypingPlace && e.LocalName != "a" && (IsInclusiveAncestor(e, caret.Node) || IsInclusiveAncestor(e, a.Node))))
            {
                continue;
            }

            MutableNode parent = e.Parent;
            if (IsInclusiveAncestor(e, caret.Node))
            {
                caret = new DomPoint(parent, IndexOf(e));
            }
            else if (parent.Equals(caret.Node) && IndexOf(e) < caret.Offset)
            {
                caret = new DomPoint(caret.Node, caret.Offset - 1);
            }

            e.Remove();
            EnsurePlaceholder(BlockOf(parent));
        }

        return caret;
    }

    /// <summary>A link that typing over its text leaves in place while it is empty.</summary>
    public MutableNode KeptLink { get; set; }

    /// <summary>Whether a selection ending at a point takes nothing that lies after an element.</summary>
    public static bool EndsIn(MutableNode element, DomPoint end)
    {
        if (IsInclusiveAncestor(element, end.Node))
        {
            return true;
        }

        MutableNode before;
        if (!IsText(end.Node) && end.Offset > 0)
        {
            before = ChildAt(end.Node, end.Offset - 1);
        }
        else if (end.Offset == 0)
        {
            MutableNode n = end.Node;
            while (n.PreviousSibling.IsNull && !n.Parent.IsNull && !n.Parent.Equals(element.Parent))
            {
                n = n.Parent;
            }

            before = n.PreviousSibling;
        }
        else
        {
            return false;
        }

        return before.Equals(element);
    }

    /// <summary>Set for typing over a selection and for deleting: formatting and links left empty go.</summary>
    public bool PrunesEmptied { get; set; }

    /// <summary>Set while text is typed over a selection: it goes where the selection started, inside what formatted it.</summary>
    public bool KeepsTypingPlace { get; set; }

    /// <summary>
    /// Where the first of the selected text is, for a selection that starts just before it (at the end of the text before, or beside its
    /// formatting elements); else <paramref name="s"/>.
    /// </summary>
    public DomPoint TypingStart(DomPoint s, DomPoint e)
    {
        MutableNode next;
        if (IsText(s.Node))
        {
            if (s.Offset < s.Node.Data.Length || s.Node.Equals(e.Node))
            {
                return s;
            }

            next = s.Node.NextSibling;
        }
        else
        {
            next = ChildAt(s.Node, s.Offset);
        }

        while (!next.IsNull && IsElement(next) && !IsAtomic(next) && (IsFormatting(next) || next.LocalName == "a"))
        {
            next = next.FirstChild;
        }

        // The text has to be part of the selection: the end lies in it or after it.
        if (next.IsNull || !IsText(next) || next.Data.Length == 0 || (next.Equals(e.Node) && e.Offset == 0)
            || (!IsText(e.Node) && !e.Node.Equals(next) && IsInclusiveAncestor(e.Node, next) && IndexOf(TopChild(e.Node, next)) >= e.Offset))
        {
            return s;
        }

        return new DomPoint(next, 0);
    }

    private DomPoint DeleteBetween(DomPoint a, DomPoint b)
    {
        WithinBody(ref a, ref b);
        if (a.Node.Equals(b.Node))
        {
            if (IsText(a.Node))
            {
                if (b.Offset > a.Offset)
                {
                    a.Node.DeleteData(a.Offset, b.Offset - a.Offset);
                }
            }
            else
            {
                MutableNode c = ChildAt(a.Node, a.Offset);
                for (int i = a.Offset; i < b.Offset && !c.IsNull; i++)
                {
                    MutableNode next = c.NextSibling;
                    a.Node.RemoveChild(c);
                    c = next;
                }
            }

            return Settle(a, default);
        }

        MutableNode common = CommonAncestor(a.Node, b.Node);
        if (common.IsNull)
        {
            return a;
        }

        MutableNode blockA = BlockOf(a.Node), blockB = BlockOf(b.Node);

        // A script, style or title that is shown as a block is not joined with what is beside it.
        if (!blockA.Equals(blockB) && (IsRawText(blockA) || IsRawText(blockB)) && IsText(a.Node) && a.Offset == a.Node.Data.Length && IsText(b.Node) && b.Offset == 0)
        {
            return a;
        }

        bool hadText = !FirstTextIn(blockA).IsNull;
        MutableNode ta = TopChild(common, a.Node), tb = TopChild(common, b.Node);
        MutableNode first = !ta.IsNull ? ta.NextSibling : ChildAt(common, a.Offset);
        MutableNode stop = !tb.IsNull ? tb : ChildAt(common, b.Offset);

        if (!ta.IsNull)
        {
            TrimAfter(a);
            for (MutableNode x = a.Node; !x.Equals(ta); x = x.Parent)
            {
                RemoveSiblings(x, following: true);
            }
        }

        if (!tb.IsNull)
        {
            TrimBefore(b);
            for (MutableNode x = b.Node; !x.Equals(tb); x = x.Parent)
            {
                RemoveSiblings(x, following: false);
            }
        }

        // Where all that lies between the two ends is what a document carries without showing it, the deletion is a join, and it stays.
        bool onlyMetadata = true;
        for (MutableNode n = first; onlyMetadata && !n.IsNull && !n.Equals(stop); n = n.NextSibling)
        {
            onlyMetadata = IsElement(n) && !IsBlock(n) && (IsRawText(n) || n.LocalName is "meta" or "link" or "base" or "template");
        }

        for (MutableNode n = first; !onlyMetadata && !n.IsNull && !n.Equals(stop);)
        {
            MutableNode next = n.NextSibling;
            common.RemoveChild(n);
            n = next;
        }

        // A deletion that starts at the start of a line and ends in a block inside the same block removes the lines and leaves
        // that block as it is.
        bool keepsBlock = !blockA.Equals(blockB) && IsInclusiveAncestor(blockA, blockB) && HasContent(blockB) && AtLineStart(a);
        bool merge = !keepsBlock && !blockA.Equals(blockB) && IsInclusiveAncestor(Host, blockB) && !blockB.Parent.IsNull && !IsTablePart(blockA)
            && !IsTablePart(blockB);
        // A block deleted from its start, with the range going on past every later block, goes with its content.
        bool emptiesBlock = !blockA.Equals(Host) && blockB.Equals(Host) && a.Offset == 0 && AtLineStart(a) && hadText;
        MutableNode lineStart = blockB.Equals(common) ? (!tb.IsNull ? tb : stop) : blockB.FirstChild;

        // An empty text node left where the range ended goes away.
        if (IsText(b.Node) && b.Node.Data.Length == 0 && !b.Node.Parent.IsNull && !b.Node.Equals(a.Node) && !b.Node.Equals(lineStart))
        {
            b.Node.Parent.RemoveChild(b.Node);
        }

        if (merge)
        {
            // A deletion from the start of the line after a break leaves that break: what joins starts that line.
            JoinFirstLine(blockA, blockB, lineStart, keepBreak: FromCaret && !IsText(a.Node) && a.Offset > 0 && ChildAt(a.Node, a.Offset - 1) is { IsNull: false } broken && IsBr(broken));
        }

        if (emptiesBlock && !HasContent(blockA) && !IsTablePart(blockA) && !blockA.Parent.IsNull)
        {
            MutableNode parent = blockA.Parent;
            int index = IndexOf(blockA);
            parent.RemoveChild(blockA);
            EnsurePlaceholder(BlockOf(parent));
            return Canonical(new DomPoint(parent, index));
        }

        if (!blockA.IsNull)
        {
            // Text about to be typed over the selection fills the line.
            if (!KeepsTypingPlace || !IsText(a.Node))
            {
                EnsurePlaceholder(blockA);
            }
        }

        DomPoint caret = Settle(a, blockA);

        // The lines before the block are gone and the block stays: what is typed next goes to its start.
        return keepsBlock && !blockB.Parent.IsNull ? Canonical(new DomPoint(blockB, 0)) : caret;
    }

    // Where the whole document is the host, a selection of it takes what the body holds: the head and the body stay.
    private void WithinBody(ref DomPoint a, ref DomPoint b)
    {
        if (!IsElement(Host) || Host.LocalName != "html")
        {
            return;
        }

        MutableNode body = Host.LastChild;
        for (int guard = 0; !body.IsNull && !(IsElement(body) && body.LocalName == "body") && guard++ < MaxSteps;)
        {
            body = body.PreviousSibling;
        }

        if (body.IsNull)
        {
            return;
        }

        int at = IndexOf(body);
        bool fromBefore = a.Node.Equals(Host) ? a.Offset <= at : !IsInclusiveAncestor(body, a.Node) && IndexOf(TopChild(Host, a.Node)) < at;
        bool reaches = b.Node.Equals(Host) ? b.Offset > at : IsInclusiveAncestor(body, b.Node) || IndexOf(TopChild(Host, b.Node)) > at;
        if (fromBefore && reaches)
        {
            a = new DomPoint(body, 0);
        }

        if (b.Node.Equals(Host) && b.Offset > at && (IsInclusiveAncestor(body, a.Node)))
        {
            b = new DomPoint(body, ChildCount(body));
        }
    }

    private static bool IsTablePart(MutableNode n) => IsElement(n) && n.LocalName is "td" or "th" or "caption" or "tr" or "tbody" or "thead" or "tfoot" or "table";

    private bool AtLineStart(DomPoint a)
    {
        if (IsText(a.Node))
        {
            return a.Offset > 0 ? a.Node.Data[a.Offset - 1] == '\n' && PreservesBreaks(a.Node.Parent) : BreakBefore(a.Node.Parent, a.Node);
        }

        return BreakBefore(a.Node, ChildAt(a.Node, a.Offset));
    }

    // Whether a line starts before `child` of `container` (the container's end for the null node): nothing but empty inline content lies
    // between it and a line break or a block edge.
    private bool BreakBefore(MutableNode container, MutableNode child)
    {
        MutableNode s = child.IsNull ? container.LastChild : child.PreviousSibling;
        for (int guard = 0; guard < MaxSteps; guard++)
        {
            if (s.IsNull)
            {
                if (container.IsNull || IsBlock(container))
                {
                    return true;
                }

                s = container.PreviousSibling;
                container = container.Parent;
                continue;
            }

            if (IsText(s))
            {
                if (s.Data.Length > 0)
                {
                    return s.Data[^1] == '\n' && PreservesBreaks(container);
                }
            }
            else if (IsElement(s))
            {
                if (IsBr(s) || IsBlock(s))
                {
                    return true;
                }

                if (IsAtomic(s))
                {
                    return false;
                }

                if (!s.LastChild.IsNull)
                {
                    container = s;
                    s = s.LastChild;
                    continue;
                }
            }

            s = s.PreviousSibling;
        }

        return false;
    }

    // Moves the first line of `from`, starting at its child `first`, to the end of the line in `to`: up to a line break (which is
    // removed), a preserved line feed (removed too) or a block. Where the two blocks treat white space differently, the moved
    // content keeps its own treatment on a span.
    private void JoinFirstLine(MutableNode to, MutableNode from, MutableNode first, bool keepBreak = false)
    {
        if (first.IsNull || !first.Parent.Equals(from))
        {
            return;
        }

        string source = _whiteSpace(from), target = _whiteSpace(to);
        bool authored = !Plain && AuthorWhiteSpace(from, to);
        bool keep = authored && source != target;

        // Where the line ends.
        var stopAt = new DomPoint(from, ChildCount(from));
        MutableNode n = first;
        for (int guard = 0; !n.IsNull && guard++ < MaxSteps;)
        {
            if (IsElement(n))
            {
                if (!n.Equals(first) && IsAtomic(n) && n.GetAttribute("style") is { } hidden && hidden.Replace(" ", string.Empty, StringComparison.Ordinal).Contains("visibility:hidden", StringComparison.OrdinalIgnoreCase))
                {
                    stopAt = new DomPoint(n.Parent, IndexOf(n));
                    break;
                }

                if (IsBr(n))
                {
                    stopAt = new DomPoint(n.Parent, IndexOf(n));
                    if (n.Equals(first))
                    {
                        first = n.NextSibling;
                        stopAt = new DomPoint(from, 0);
                    }

                    n.Parent.RemoveChild(n);
                    break;
                }

                if (IsBlock(n))
                {
                    stopAt = new DomPoint(n.Parent, IndexOf(n));
                    break;
                }
            }
            else if (IsText(n) && n.Data.IndexOf('\n', StringComparison.Ordinal) is int feed and >= 0 && PreservesBreaks(n.Parent))
            {
                n.DeleteData(feed, 1);
                MutableNode parent = n.Parent;
                if (feed == 0)
                {
                    stopAt = new DomPoint(parent, IndexOf(n));
                    if (n.Data.Length == 0)
                    {
                        if (n.Equals(first))
                        {
                            first = n.NextSibling;
                        }

                        parent.RemoveChild(n);
                    }
                }
                else
                {
                    stopAt = feed >= n.Data.Length ? new DomPoint(parent, IndexOf(n) + 1) : new DomPoint(parent, IndexOf(n.SplitText(feed)));
                }

                break;
            }

            n = IsElement(n) && !IsAtomic(n) && !n.FirstChild.IsNull ? n.FirstChild : NextAfterSubtree(n, from);
        }

        // Where the line ends inside a span that declares no style, what is before the end leaves the span, which stays where it was
        // with its attributes (observed in Chrome).
        if (!Plain && IsElement(stopAt.Node) && stopAt.Offset > 0 && stopAt.Node.Parent.Equals(from) && IsBareWrapper(stopAt.Node)
            && NextShowing(first) is var wrapper && wrapper.Equals(stopAt.Node))
        {
            MutableNode held = wrapper.FirstChild;
            for (int i = 0; i < stopAt.Offset && !wrapper.FirstChild.IsNull; i++)
            {
                from.InsertBefore(wrapper.FirstChild, wrapper);
            }

            first = first.Equals(wrapper) ? held : first;
            stopAt = new DomPoint(from, IndexOf(wrapper));
        }

        int end = SplitUp(stopAt, from);
        MutableNode before = !to.Equals(from) && IsInclusiveAncestor(to, from) ? TopChild(to, from) : default;
        int count = first.IsNull || !first.Parent.Equals(from) ? 0 : end - IndexOf(first);
        if (count > 0 && before.IsNull && !keepBreak && !to.LastChild.IsNull && IsBr(to.LastChild))
        {
            // The break that ended the line, or held an empty one, gives way to what joins it.
            to.RemoveChild(to.LastChild);
        }

        if (!Plain)
        {
            count = UnwrapLoneSpan(from, ref first, count);
        }

        List<(string Name, string Value)> carried = Plain ? [] : CarriedStyle(from, to);
        MutableNode tail = before.IsNull ? to.LastChild : before.PreviousSibling;
        var run = new List<MutableNode>();
        for (MutableNode move = first; count-- > 0 && !move.IsNull;)
        {
            MutableNode next = move.NextSibling;
            bool speaksForItself = IsElement(move) && (IsBlock(move) || IsAtomic(move) || IsBr(move) || DeclaresWhiteSpace(move));
            // A class or the element itself may say otherwise than the block, where its style may not reach: that stays with it,
            // whether or not the two blocks differ.
            string? own = authored && IsElement(move) && !speaksForItself && _whiteSpace(move) is var other && other != source ? other : null;
            if (own is not null)
            {
                MoveKeeping(run, source, to, before);
                run.Add(move);
                MoveKeeping(run, own, to, before);
            }
            else if (!keep || speaksForItself)
            {
                MoveKeeping(run, source, to, before);
                Restyle(move);
                to.InsertBefore(move, before);
            }
            else
            {
                run.Add(move);
            }

            move = next;
        }

        MoveKeeping(run, source, to, before);
        WriteCarried(carried, tail.IsNull ? to.FirstChild : tail.NextSibling, before);

        for (MutableNode up = from; !up.IsNull && !up.Equals(Host) && !IsInclusiveAncestor(up, to) && IsLeftOver(up) && !up.Parent.IsNull;)
        {
            MutableNode parent = up.Parent;
            parent.RemoveChild(up);
            up = parent;
        }
    }

    // A span or font that is all of what joins and declares no style gives way to what it holds, whatever its id or class (observed
    // in Chrome). `first` and `count` are the run of siblings that moves; the new count is returned.
    private int UnwrapLoneSpan(MutableNode from, ref MutableNode first, int count)
    {
        while (true)
        {
            MutableNode lone = default, n = first;
            for (int i = 0; i < count && !n.IsNull; i++, n = n.NextSibling)
            {
                if (!IsWhiteSpaceText(n))
                {
                    if (!lone.IsNull)
                    {
                        return count;
                    }

                    lone = n;
                }
            }

            if (lone.IsNull || !IsElement(lone) || !IsBareWrapper(lone))
            {
                return count;
            }

            MutableNode held = lone.FirstChild;
            while (!lone.FirstChild.IsNull)
            {
                from.InsertBefore(lone.FirstChild, lone);
                count++;
            }

            if (lone.Equals(first))
            {
                first = held.IsNull ? lone.NextSibling : held;
            }

            from.RemoveChild(lone);
            count--;
        }
    }

    private static bool IsWhiteSpaceText(MutableNode n) => IsText(n) && !n.Data.AsSpan().ContainsAnyExcept(" \t\r\n\f");

    private static MutableNode NextShowing(MutableNode n)
    {
        while (!n.IsNull && IsWhiteSpaceText(n))
        {
            n = n.NextSibling;
        }

        return n;
    }

    private bool IsBareWrapper(MutableNode n) => n.LocalName switch
    {
        "span" => string.IsNullOrWhiteSpace(n.GetAttribute("style")) && !IsAtomic(n) && LooksAsAround(n),
        "font" => !IsAtomic(n) && n.GetAttribute("style") is null && n.GetAttribute("color") is null && n.GetAttribute("face") is null && n.GetAttribute("size") is null && LooksAsAround(n),
        _ => false,
    };

    // A styled span that a join moves comes out with its declarations written as CSSOM does and without its id (observed in Chrome).
    private static void Restyle(MutableNode node)
    {
        if (IsElement(node) && node.LocalName == "span" && node.GetAttribute("style") is not null && node.AttributeCount == (node.GetAttribute("id") is null ? 1 : 2))
        {
            node.RemoveAttribute("id");
            EditingCommands.Rewrite(node);
        }
    }

    // Moves a run that keeps its white-space: a lone element says so itself, anything else goes into a span. A span that only
    // carried the white-space of a lone element inside it is dropped for that element.
    private void MoveKeeping(List<MutableNode> run, string whiteSpace, MutableNode to, MutableNode before)
    {
        if (run.Count == 0)
        {
            return;
        }

        string declaration = "white-space: " + whiteSpace + ";";
        if (run.Count == 1 && IsElement(run[0]) && !IsAtomic(run[0]) && !IsBr(run[0]))
        {
            MutableNode element = run[0];
            if (IsWhiteSpaceSpan(element) && element.FirstChild.Equals(element.LastChild) && IsElement(element.FirstChild) && !IsAtomic(element.FirstChild))
            {
                MutableNode span = element;
                element = element.FirstChild;
                span.RemoveChild(element);
                span.Parent.RemoveChild(span);
            }

            string style = element.GetAttribute("style")?.Trim() ?? string.Empty;
            element.SetAttribute("style", style.Length == 0 ? declaration : style.TrimEnd(';') + "; " + declaration);
            to.InsertBefore(element, before);
        }
        else
        {
            MutableNode span = _doc.CreateElement("span");
            span.SetAttribute("style", declaration);
            to.InsertBefore(span, before);
            foreach (MutableNode node in run)
            {
                span.AppendChild(node);
            }
        }

        run.Clear();
    }

    private static bool IsWhiteSpaceSpan(MutableNode element) =>
        element.LocalName == "span" && element.AttributeCount == 1 && (element.GetAttribute("class") is not null || DeclaresOnlyWhiteSpace(element));

    private static bool DeclaresOnlyWhiteSpace(MutableNode element) =>
        element.GetAttribute("style") is { } style && style.Trim().TrimEnd(';') is var one && !one.Contains(';', StringComparison.Ordinal)
        && one.StartsWith("white-space", StringComparison.OrdinalIgnoreCase);

    private static bool DeclaresWhiteSpace(MutableNode element) =>
        element.GetAttribute("style")?.Contains("white-space", StringComparison.OrdinalIgnoreCase) ?? false;

    // A block the join emptied: nothing but empty text, or white space that collapses away.
    private bool IsLeftOver(MutableNode block)
    {
        for (MutableNode c = block.FirstChild; !c.IsNull; c = c.NextSibling)
        {
            if (!IsText(c) || (c.Data.Length > 0 && (PreservesBreaks(block) || !string.IsNullOrWhiteSpace(c.Data))))
            {
                return false;
            }
        }

        return true;
    }

    private static MutableNode NextAfterSubtree(MutableNode n, MutableNode root)
    {
        for (; !n.IsNull && !n.Equals(root); n = n.Parent)
        {
            if (!n.NextSibling.IsNull)
            {
                return n.NextSibling;
            }
        }

        return default;
    }

    // Splits the inline elements around a point up to `block`, and returns the child index in the block where the point falls.
    private static int SplitUp(DomPoint pos, MutableNode block)
    {
        for (int guard = 0; !pos.Node.Equals(block) && !pos.Node.Parent.IsNull && guard++ < MaxSteps;)
        {
            MutableNode el = pos.Node;
            MutableNode parent = el.Parent;
            if (pos.Offset <= 0)
            {
                pos = new DomPoint(parent, IndexOf(el));
            }
            else if (pos.Offset >= ChildCount(el))
            {
                pos = new DomPoint(parent, IndexOf(el) + 1);
            }
            else
            {
                MutableNode clone = el.CloneNode(false);
                clone.RemoveAttribute("id");
                MutableNode first = ChildAt(el, pos.Offset);
                parent.InsertBefore(clone, el.NextSibling);
                for (MutableNode move = first; !move.IsNull;)
                {
                    MutableNode next = move.NextSibling;
                    clone.AppendChild(move);
                    move = next;
                }

                pos = new DomPoint(parent, IndexOf(clone));
            }
        }

        return pos.Offset;
    }

    private static void TrimAfter(DomPoint a)
    {
        if (IsText(a.Node))
        {
            int len = a.Node.Data.Length;
            if (a.Offset < len)
            {
                a.Node.DeleteData(a.Offset, len - a.Offset);
            }

            return;
        }

        MutableNode c = ChildAt(a.Node, a.Offset);
        while (!c.IsNull)
        {
            MutableNode next = c.NextSibling;
            a.Node.RemoveChild(c);
            c = next;
        }
    }

    private static void TrimBefore(DomPoint b)
    {
        if (IsText(b.Node))
        {
            if (b.Offset > 0)
            {
                b.Node.DeleteData(0, b.Offset);
            }

            return;
        }

        MutableNode c = b.Node.FirstChild;
        for (int i = 0; i < b.Offset && !c.IsNull; i++)
        {
            MutableNode next = c.NextSibling;
            b.Node.RemoveChild(c);
            c = next;
        }
    }

    private static void RemoveSiblings(MutableNode n, bool following)
    {
        MutableNode parent = n.Parent;
        MutableNode s = following ? n.NextSibling : n.PreviousSibling;
        while (!s.IsNull)
        {
            MutableNode next = following ? s.NextSibling : s.PreviousSibling;
            parent.RemoveChild(s);
            s = next;
        }
    }

    /// <summary>Set for typing: the ends of the text typed into count as edges of its line.</summary>
    public bool TypesText { get; set; }

    /// <summary>Set for a deletion by the user or a command: a line it empties between blocks is held open with a break.</summary>
    public bool HoldsEmptiedLines { get; set; }

    /// <summary>Set for an edit that only takes content out or splits it: no-break spaces stay, and only spaces that would collapse are rewritten.</summary>
    public bool KeepsNoBreakSpaces { get; set; }

    // Whether nothing lies on the line at an element position, with a block beside it.
    private bool EmptiedLine(DomPoint p)
    {
        if (IsText(p.Node) || !IsBlock(p.Node))
        {
            return false;
        }

        MutableNode before = p.Offset > 0 ? ChildAt(p.Node, p.Offset - 1) : default, after = ChildAt(p.Node, p.Offset);
        while (!before.IsNull && IsCollapsibleText(before))
        {
            before = before.PreviousSibling;
        }

        while (!after.IsNull && IsCollapsibleText(after))
        {
            after = after.NextSibling;
        }

        bool blockBefore = !before.IsNull && IsElement(before) && IsBlock(before), blockAfter = !after.IsNull && IsElement(after) && IsBlock(after);
        return (blockBefore || blockAfter) && (before.IsNull || blockBefore) && (after.IsNull || blockAfter)
            && !IsTablePart(p.Node.FirstChild.IsNull ? p.Node : p.Node.FirstChild);
    }

    private bool IsCollapsibleText(MutableNode n) => IsText(n) && n.Data.AsSpan().Trim(" \t\r\n\f").IsEmpty && !PreservesBreaks(n.Parent);

    // After a deletion: an emptied text node is dropped and the caret sits beside the text next to it.
    private DomPoint Settle(DomPoint a, MutableNode block)
    {
        DomPoint p = a;
        if (KeepsTypingPlace && IsText(p.Node) && p.Node.Data.Length == 0)
        {
            return p;
        }

        if (IsText(p.Node) && p.Node.Data.Length == 0 && !p.Node.Parent.IsNull)
        {
            MutableNode parent = p.Node.Parent;
            int idx = IndexOf(p.Node);
            parent.RemoveChild(p.Node);
            p = new DomPoint(parent, idx);
            // An inline element that lost its last character goes too, and the caret stays at the end of the text before it.
            bool removed = false;
            while (!parent.IsNull && !parent.Equals(Host) && IsElement(parent) && !IsBlock(parent) && parent.FirstChild.IsNull && !parent.Parent.IsNull)
            {
                MutableNode up = parent.Parent;
                int at = IndexOf(parent);
                up.RemoveChild(parent);
                p = new DomPoint(up, at);
                parent = up;
                removed = true;
            }

            if (removed && p.Offset > 0 && ChildAt(p.Node, p.Offset - 1) is { IsNull: false } before && IsText(before))
            {
                return new DomPoint(before, before.Data.Length);
            }

            EnsurePlaceholder(BlockOf(parent));
        }

        EnsurePlaceholder(BlockOf(p.Node));
        if (HoldsEmptiedLines && EmptiedLine(p))
        {
            p.Node.InsertBefore(_doc.CreateElement("br"), ChildAt(p.Node, p.Offset));
            return p;
        }

        // A preserved line feed that now ends the block shows no line after it: a br holds that line open.
        if (HoldsEmptiedLines && IsText(p.Node) && p.Offset == p.Node.Data.Length && p.Offset > 0 && p.Node.Data[^1] == '\n'
            && PreservesBreaks(p.Node.Parent) && LastOnLine(p.Node))
        {
            p.Node.Parent.InsertBefore(_doc.CreateElement("br"), p.Node.NextSibling);
            return p;
        }

        return Canonical(p);
    }

    // Whether no content of its block follows a node.
    private bool LastOnLine(MutableNode n)
    {
        for (; !n.IsNull && !n.Equals(Host) && !IsBlock(n); n = n.Parent)
        {
            for (MutableNode next = n.NextSibling; !next.IsNull; next = next.NextSibling)
            {
                if (IsElement(next) || (IsText(next) && next.Data.Length > 0))
                {
                    return false;
                }
            }
        }

        return true;
    }
}

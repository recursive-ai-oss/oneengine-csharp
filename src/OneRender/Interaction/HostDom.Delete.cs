using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Mutation;

namespace OneRender.Interaction;

// What a deletion takes: the step from a caret or the selection, together with the white space that does not show around it
// (CSS Text 3 §4.1: of a run of collapsible white space one space shows, and none at the start or end of a line).
internal sealed partial class HostDom
{
    private const char LineEdge = '\0';

    /// <summary>The range a deletion from a caret removes: one character or word, or the break to the next line.</summary>
    public (DomPoint From, DomPoint To) DeleteStep(DomPoint p, bool forward, bool word)
    {
        if (word)
        {
            DomPoint w = StepWord(p, forward);
            return forward ? (p, w) : (w, p);
        }

        // White space that does not show is passed over: the step is to the next thing that does.
        DomPoint at = p, next;
        while (true)
        {
            next = Step(at, forward);
            if (next.Equals(at))
            {
                return (p, p);
            }

            int passed = forward ? next.Offset - 1 : next.Offset;
            if (Plain || !IsText(next.Node) || passed < 0 || passed >= next.Node.Data.Length || !Collapsed(next.Node, passed))
            {
                break;
            }

            at = next;
        }

        if (!forward && IsText(next.Node) && next.Offset < next.Node.Data.Length)
        {
            string d = next.Node.Data;
            int end = next.Offset + GraphemeLength(d, next.Offset);
            // Backspace takes a combining mark off its letter, not both.
            if (at.Node.Equals(next.Node) && at.Offset == end)
            {
                next = new DomPoint(next.Node, next.Offset + Forms.TextEditor.BackspaceStart(d.AsSpan(next.Offset, end - next.Offset)));
            }
        }

        if (Plain)
        {
            return forward ? (p, next) : (next, p);
        }

        if (forward)
        {
            // Deleting the break of an empty line before a block takes the caret into the block.
            if (AtLineStart(p) && BlockAfterBreak(p, next) is { IsNull: false } child)
            {
                return (p, Canonical(new DomPoint(child, 0)));
            }

            bool space = IsText(next.Node) && (next.Offset == 0 || (next.Offset <= next.Node.Data.Length && IsBlank(next.Node.Data[next.Offset - 1])));
            return (SkipBack(p), space ? SkipForward(next) : next);
        }

        bool blank = !IsText(next.Node) || next.Offset >= next.Node.Data.Length || IsBlank(next.Node.Data[next.Offset]);
        return (SkipBack(next), blank ? SkipForward(p) : p);
    }

    /// <summary>
    /// Widens a selection that is deleted over the white space around it that does not show, and moves ends that lie around whole
    /// elements to the start and end of what those hold, as browsers report and delete it.
    /// </summary>
    public void DeletedSpan(ref DomPoint from, ref DomPoint to)
    {
        if (!IsText(from.Node) && from.Node.Equals(to.Node)
            && ChildAt(from.Node, from.Offset) is { IsNull: false } first && to.Offset > 0 && ChildAt(to.Node, to.Offset - 1) is { IsNull: false } last
            && !HoldsTable(first) && !HoldsTable(last) && !HasTextBeside(first, last))
        {
            from = EdgeOf(first, atEnd: false);
            to = EdgeOf(last, atEnd: true);
        }

        // A selection that ends right after the block it starts in ends at that block's end.
        if (!IsText(to.Node) && to.Offset > 0 && ChildAt(to.Node, to.Offset - 1) is { IsNull: false } block && IsElement(block) && IsBlock(block)
            && !block.Equals(from.Node) && IsInclusiveAncestor(block, from.Node) && !HoldsTable(block))
        {
            to = EdgeOf(block, atEnd: true);
        }

        from = SkipBack(from);
        to = SkipForward(to);
    }

    /// <summary>Whether a selection is whole blocks with another block after them: the blocks go and nothing is left in their place.</summary>
    public bool IsWholeLines(DomPoint from, DomPoint to)
    {
        if (!from.Node.Equals(to.Node) || IsText(from.Node))
        {
            return false;
        }

        int count = 0;
        MutableNode n = ChildAt(from.Node, from.Offset);
        for (int i = from.Offset; i < to.Offset && !n.IsNull; i++, n = n.NextSibling)
        {
            if (IsElement(n) && IsBlock(n))
            {
                count++;
            }
            else if (!IsText(n) || n.Data.AsSpan().ContainsAnyExcept(" \t\r\n\f"))
            {
                return false;
            }
        }

        while (!n.IsNull && !IsElement(n) && !(IsText(n) && n.Data.AsSpan().ContainsAnyExcept(" \t\r\n\f")))
        {
            n = n.NextSibling;
        }

        return count > 0 && !n.IsNull && IsElement(n) && IsBlock(n);
    }

    // Whether inline content touches the run of siblings on either side: taking the run joins that content, so its ends stay.
    private bool HasTextBeside(MutableNode first, MutableNode last) => IsInline(first.PreviousSibling, forward: false) || IsInline(last.NextSibling, forward: true);

    private bool IsInline(MutableNode n, bool forward)
    {
        while (!n.IsNull && IsText(n) && !n.Data.AsSpan().ContainsAnyExcept(" \t\r\n\f"))
        {
            n = forward ? n.NextSibling : n.PreviousSibling;
        }

        return !n.IsNull && (IsText(n) || (IsElement(n) && !IsBlock(n) && !IsBr(n)));
    }

    private static bool HoldsTable(MutableNode n) => IsElement(n) && n.LocalName is "table" or "tbody" or "thead" or "tfoot" or "tr" or "td" or "th";

    // The first or last position inside what a node holds; beside it where it holds nothing a caret goes into.
    private static DomPoint EdgeOf(MutableNode node, bool atEnd)
    {
        MutableNode n = node;
        while (IsElement(n) && !IsAtomic(n) && !IsBr(n) && !HoldsTable(n) && (atEnd ? n.LastChild : n.FirstChild) is { IsNull: false } child)
        {
            n = child;
        }

        if (IsText(n))
        {
            return new DomPoint(n, atEnd ? n.Data.Length : 0);
        }

        // Nothing to go into: the range stays beside it, before a break that ends a line.
        return new DomPoint(n.Parent, IndexOf(n) + (atEnd && !(IsBr(n) && !n.Equals(node)) ? 1 : 0));
    }

    private static bool IsBlank(char c) => c is ' ' or '\t' or '\r' or '\n' or '\f';

    private bool IsCollapsible(MutableNode text, int i)
    {
        char c = text.Data[i];
        MutableNode element = text.Parent;
        return IsBlank(c) && !element.IsNull && !PreservesSpaces(element) && !(c == '\n' && PreservesBreaks(element));
    }

    // Whether the white space character at an index shows nothing: it follows other collapsible space, or it is at an end of its line.
    private bool Collapsed(MutableNode text, int i)
    {
        if (!IsCollapsible(text, i))
        {
            return false;
        }

        MutableNode node = text;
        int k = i;
        if (CharBeside(ref node, ref k, forward: false) == LineEdge || (IsText(node) && IsCollapsible(node, k)))
        {
            return true;
        }

        (node, k) = (text, i);
        for (int guard = 0; guard < MaxSteps; guard++)
        {
            if (CharBeside(ref node, ref k, forward: true) == LineEdge)
            {
                return true;
            }

            if (!IsText(node) || !IsCollapsible(node, k))
            {
                return false;
            }
        }

        return false;
    }

    // The character before or after the one at (node, index) on the same line, moving (node, index) onto it; an object counts as a
    // character (U+FFFC), and a block, a break or a preserved line feed is the line's edge.
    private char CharBeside(ref MutableNode node, ref int index, bool forward)
    {
        if (forward ? index + 1 < node.Data.Length : index > 0)
        {
            index += forward ? 1 : -1;
            return node.Data[index] == '\n' && PreservesBreaks(node.Parent) ? LineEdge : node.Data[index];
        }

        MutableNode cur = forward ? node.NextSibling : node.PreviousSibling, container = node.Parent;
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
                if (cur.Data.Length > 0)
                {
                    node = cur;
                    index = forward ? 0 : cur.Data.Length - 1;
                    return cur.Data[index] == '\n' && PreservesBreaks(cur.Parent) ? LineEdge : cur.Data[index];
                }

                cur = forward ? cur.NextSibling : cur.PreviousSibling;
            }
            else if (!IsElement(cur) || IsHidden(cur))
            {
                cur = forward ? cur.NextSibling : cur.PreviousSibling;
            }
            else if (IsBr(cur) || IsBlock(cur))
            {
                break;
            }
            else if (IsAtomic(cur))
            {
                node = cur;
                return '\uFFFC';
            }
            else
            {
                container = cur;
                cur = forward ? cur.FirstChild : cur.LastChild;
            }
        }

        return LineEdge;
    }

    private DomPoint SkipBack(DomPoint p)
    {
        while (IsText(p.Node) && p.Offset > 0 && p.Offset <= p.Node.Data.Length && Collapsed(p.Node, p.Offset - 1))
        {
            p = new DomPoint(p.Node, p.Offset - 1);
        }

        return p;
    }

    private DomPoint SkipForward(DomPoint p)
    {
        while (IsText(p.Node) && p.Offset < p.Node.Data.Length && Collapsed(p.Node, p.Offset))
        {
            p = new DomPoint(p.Node, p.Offset + 1);
        }

        return p;
    }

    /// <summary>Takes out the white space beside a caret that does not show, so that text typed there leaves only what did show.</summary>
    public DomPoint DropCollapsedAt(DomPoint p)
    {
        if (Plain || !IsText(p.Node))
        {
            return p;
        }

        DomPoint from = SkipBack(p), to = SkipForward(p);
        if (to.Offset > from.Offset)
        {
            p.Node.DeleteData(from.Offset, to.Offset - from.Offset);
        }

        return from;
    }

    // The block that follows the line break a forward step from `p` to `next` would take, if nothing lies between them.
    private MutableNode BlockAfterBreak(DomPoint p, DomPoint next)
    {
        MutableNode broken;
        if (IsText(next.Node))
        {
            if (next.Offset != next.Node.Data.Length || next.Offset == 0 || next.Node.Data[^1] != '\n' || !PreservesBreaks(next.Node.Parent))
            {
                return default;
            }

            broken = next.Node;
        }
        else
        {
            broken = next.Offset > 0 ? ChildAt(next.Node, next.Offset - 1) : default;
            if (broken.IsNull || !IsElement(broken) || !IsBr(broken))
            {
                return default;
            }
        }

        while (broken.NextSibling.IsNull && !broken.Parent.IsNull && !broken.Parent.Equals(Host) && !IsBlock(broken.Parent))
        {
            broken = broken.Parent;
        }

        MutableNode after = broken.NextSibling;
        while (!after.IsNull && IsCollapsibleText(after))
        {
            after = after.NextSibling;
        }

        return !after.IsNull && IsElement(after) && IsBlock(after) && !HoldsTable(after) && !IsAtomic(after) && HasContent(after) ? after : default;
    }

    /// <summary>
    /// The reported range of a deletion that ends at the start of a block inside the one it starts in, and takes whole lines: it ends
    /// before that block.
    /// </summary>
    public void EndBeforeBlock(ref DomPoint from, ref DomPoint to)
    {
        MutableNode block = BlockOf(to.Node), outer = BlockOf(from.Node);
        if (block.Equals(outer) || block.Equals(Host) || !IsInclusiveAncestor(outer, block) || !AtLineStart(from))
        {
            return;
        }

        for (MutableNode n = to.Node; !n.Equals(block); n = n.Parent)
        {
            if (!n.PreviousSibling.IsNull)
            {
                return;
            }
        }

        if (to.Offset != 0)
        {
            return;
        }

        to = new DomPoint(block.Parent, IndexOf(block));
        while (!IsText(from.Node) && from.Offset == 0 && !from.Node.Equals(Host) && !IsBlock(from.Node))
        {
            from = new DomPoint(from.Node.Parent, IndexOf(from.Node));
        }
    }

    /// <summary>The rule that a deletion from a caret reaches first: nothing that shows lies between them.</summary>
    public MutableNode RuleBeside(DomPoint caret, bool forward)
    {
        MutableNode container, next;
        if (IsText(caret.Node))
        {
            MutableNode text = caret.Node;
            if (forward ? text.Data.AsSpan(caret.Offset).ContainsAnyExcept(" \t\r\n\f") : text.Data.AsSpan(0, caret.Offset).ContainsAnyExcept(" \t\r\n\f"))
            {
                return default;
            }

            container = text.Parent;
            next = forward ? text.NextSibling : text.PreviousSibling;
        }
        else
        {
            container = caret.Node;
            next = forward ? ChildAt(container, caret.Offset) : caret.Offset > 0 ? ChildAt(container, caret.Offset - 1) : default;
        }

        while (!Plain && !container.IsNull)
        {
            if (!next.IsNull)
            {
                if (IsElement(next) && next.LocalName == "hr")
                {
                    return next;
                }

                if (!IsCollapsibleText(next))
                {
                    break;
                }

                next = forward ? next.NextSibling : next.PreviousSibling;
            }
            else if (container.Equals(Host) || IsTablePart(container))
            {
                break;
            }
            else
            {
                next = forward ? container.NextSibling : container.PreviousSibling;
                container = container.Parent;
            }
        }

        return default;
    }

    // ------------------------------------------------------------------ nested list items

    /// <summary>The empty item of a nested list that holds the caret, alone in that list.</summary>
    public MutableNode EmptyNestedItem(DomPoint caret)
    {
        MutableNode item = BlockOf(caret.Node);
        if (Plain || item.IsNull || item.Equals(Host) || item.LocalName != "li" || (HasContent(item) && !(item.FirstChild.Equals(item.LastChild) && IsBr(item.FirstChild))))
        {
            return default;
        }

        MutableNode list = item.Parent;
        if (!IsList(list) || list.Equals(Host) || !IsOnlyElement(item))
        {
            return default;
        }

        MutableNode outer = list.Parent;
        return IsList(outer) || (!outer.IsNull && !outer.Equals(Host) && outer.LocalName == "li" && IsOnlyElement(list) && IsList(outer.Parent)) ? item : default;
    }

    /// <summary>Moves an item found by <see cref="EmptyNestedItem"/> up to the list around its own.</summary>
    public DomPoint Outdent(MutableNode item)
    {
        MutableNode list = item.Parent, replaced = IsList(list.Parent) ? list : list.Parent;
        replaced.Parent.InsertBefore(item, replaced);
        replaced.Remove();
        if (item.FirstChild.IsNull)
        {
            item.AppendChild(_doc.CreateElement("br"));
        }

        return new DomPoint(item, 0);
    }

    private static bool IsOnlyElement(MutableNode child)
    {
        for (MutableNode n = child.Parent.FirstChild; !n.IsNull; n = n.NextSibling)
        {
            if (!n.Equals(child) && (IsElement(n) || (IsText(n) && n.Data.AsSpan().ContainsAnyExcept(" \t\r\n\f"))))
            {
                return false;
            }
        }

        return true;
    }
}

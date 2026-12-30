using OneFont;
using OneRender.Style;
using OneRender.Tree;
using OneRender.Layout;
using RecursiveAI.OneHtml;

namespace OneRender.Interaction;

public sealed partial class InteractivePage
{
    private bool _pointerSelectsText;
    private bool _pageDrag;
    private int _pageDragUnit;
    private Node _pageDragAnchor;
    private int _pageDragAnchorOffset;
    private int _pageDragUnitStart;
    private int _pageDragUnitEnd;

    /// <summary>
    /// Whether the page selects its text under the pointer the way a browser does. False by default: the host sets the selection through the Selection API
    /// (<see cref="SetBaseAndExtent(Node, int, Node, int)"/> and the others) and nothing here touches it.
    /// </summary>
    /// <remarks>
    /// With it true, a press of the primary button on non-editable text (inside an editing host or outside one) places a collapsed selection at the press
    /// without focusing a host; a drag extends it; a double press selects the word (UAX #29 word boundaries) and a triple press the paragraph; Shift extends the
    /// existing selection. A press on empty page area or on text that <c>user-select: none</c> keeps out of a selection removes the page's selection; a press on a
    /// form control leaves the selection to the control. Presses in an editing host are handled by the host as before.
    /// Not thread-safe: set it on the thread that owns the page. UI Events §3.5, Selection API, CSS UI 4 §6.1.
    /// </remarks>
    public bool PointerSelectsText
    {
        get => _pointerSelectsText;
        set
        {
            _pointerSelectsText = value;
            if (!value)
            {
                _pageDrag = false;
            }
        }
    }

    private InputOutcome PagePointerDown(Node target, in PointerInput p, bool ask = true)
    {
        if (!_pointerSelectsText || p.Button != 0 || target.IsNull || !HostOf(target).IsNull || InFormControl(target))
        {
            return InputOutcome.None;
        }

        // A drag over a canvas is the page's to read: it selects nothing.
        if (target.IsElement && target.Namespace == ElementNamespace.Html && target.LocalName == "canvas")
        {
            return RemoveSelection() ? InputOutcome.EditChanged : InputOutcome.None;
        }

        bool atText = SelectionPointAt(p.X, p.Y, out Node tn, out int off) && HostOf(tn).IsNull && !InFormControl(tn);
        bool excluded = atText && _queries.GetUsedUserSelect(tn.IsElement ? tn : tn.Parent) == UserSelectKind.None;
        // Off the content, a press puts the caret at the nearest position, as browsers do.
        if (!atText || excluded)
        {
            // A press on empty area would place a caret there in a browser, so it is asked about too; one on text that cannot be selected is not.
            if (ask && BeforeSelectionStart is not null && !excluded && _queries.GetUsedUserSelect(target.IsElement ? target : target.Parent) != UserSelectKind.None
                && !MaySelectionStart(atText ? tn : target, atText ? off : 0))
            {
                return InputOutcome.None;
            }

            return RemoveSelection() ? InputOutcome.EditChanged : InputOutcome.None;
        }

        if (ask && BeforeSelectionStart is not null)
        {
            if (!MaySelectionStart(tn, off) || (tn = Renode(tn)).IsNull)
            {
                return InputOutcome.None;
            }

            off = Math.Min(off, PointLength(tn));
        }

        int unit = PointIsOnContent(target) ? Math.Min(_clickCount, 3) : 1;
        _pageDragUnit = unit;
        bool shift = (p.Modifiers & KeyModifiers.Shift) != 0;
        if (shift && !_selAnchor.IsNull)
        {
            ExtendSelection(tn, off);
            _pageDragAnchor = _selAnchor;
            _pageDragAnchorOffset = _selAnchorOffset;
            _pageDragUnit = 1;
        }
        else if (unit == 2 && tn.Kind == NodeKind.Text)
        {
            WordAround(tn.Data.ToString(), off, out int ws, out int we);
            SetBaseAndExtent(tn, ws, tn, we);
            _pageDragUnitStart = ws;
            _pageDragUnitEnd = we;
            _pageDragAnchor = tn;
            _pageDragAnchorOffset = ws;
        }
        else if (unit >= 3)
        {
            Node block = BlockOfNode(tn);
            SelectAllChildren(block);
            _pageDragAnchor = block;
            _pageDragAnchorOffset = 0;
            _pageDragUnitStart = 0;
            _pageDragUnitEnd = PointLength(block);
        }
        else
        {
            CollapseSelection(tn, off);
            _pageDragAnchor = tn;
            _pageDragAnchorOffset = off;
        }

        _pageDrag = true;
        return InputOutcome.EditChanged;
    }

    private InputOutcome PagePointerDrag(in PointerInput p)
    {
        if (p.Action != PointerAction.Move)
        {
            _pageDrag = false;
            return InputOutcome.None;
        }

        if (_pageDragAnchor.IsNull || !IsInDocument(_pageDragAnchor) || IsOverUnselectable(p.X, p.Y)
            || !SelectionPointAt(p.X, p.Y, out Node tn, out int off) || !HostOf(tn).IsNull)
        {
            return InputOutcome.None;
        }

        int ao = _pageDragAnchorOffset;
        if (_pageDragUnit == 2 && tn.Kind == NodeKind.Text)
        {
            WordAround(tn.Data.ToString(), off, out int ws, out int we);
            bool before = ComparePoints(tn, off, _pageDragAnchor, _pageDragUnitStart) < 0;
            off = before ? ws : we;
            ao = before ? _pageDragUnitEnd : _pageDragUnitStart;
        }
        else if (_pageDragUnit >= 3)
        {
            Node block = BlockOfNode(tn);
            bool before = ComparePoints(block, 0, _pageDragAnchor, 0) < 0;
            tn = block;
            off = before ? 0 : PointLength(block);
            ao = before ? _pageDragUnitEnd : 0;
        }

        return SetBaseAndExtent(_pageDragAnchor, ao, tn, off) ? InputOutcome.EditChanged : InputOutcome.None;
    }

    // A position in text, or beside an image or video: these are selected as one character, the half the point is on saying which side of it.
    private bool SelectionPointAt(double x, double y, out Node node, out int offset)
    {
        bool found = CaretPositionFromPoint(x, y, out node, out offset);
        Node image = default;
        if (_hits.HitTest(x, y, out HitResult hit) && !hit.Node.IsNull && IsImageOrVideo(hit.Node))
        {
            image = hit.Node;
        }
        else if (found && node.Kind == NodeKind.Text && offset >= 0 && node.Data[Math.Min(offset, node.Data.Length)..].IsWhiteSpace())
        {
            // Past the end of the text before an image on the point's line.
            Node next = node.NextSibling;
            if (!next.IsNull && next.IsElement && IsImageOrVideo(next))
            {
                Rect box = _queries.GetBoundingClientRect(next);
                if (box.Width > 0 && y >= box.Y && y <= box.Bottom)
                {
                    image = next;
                }
            }
        }

        if (image.IsNull || image.Parent.IsNull)
        {
            return found;
        }

        Rect r = _queries.GetBoundingClientRect(image);
        int index = 0;
        for (Node s = image.PreviousSibling; !s.IsNull; s = s.PreviousSibling)
        {
            index++;
        }

        node = image.Parent;
        offset = x > r.X + (r.Width / 2) ? index + 1 : index;
        return true;
    }

    private static bool IsImageOrVideo(Node n) => n.IsElement && (FocusRules.IsHtml(n, "img") || FocusRules.IsHtml(n, "video"));

    // A drag over what user-select: none covers leaves the selection where it was (CSS UI 4 section 6.1).
    private bool IsOverUnselectable(double x, double y) => _hits.HitTest(x, y, out HitResult hit) && !hit.Node.IsNull
        && _queries.GetUsedUserSelect(hit.Node.IsElement ? hit.Node : hit.Node.Parent) == UserSelectKind.None;

    // The word of UAX #29 that holds the character at the offset, or before it at the end of the text.
    private static void WordAround(string text, int offset, out int start, out int end)
    {
        if (text.Length == 0)
        {
            start = end = 0;
            return;
        }

        int at = Math.Min(Math.Max(offset, 0), text.Length - 1);
        int[] bounds = TextSegmentation.GetWordBoundaries(text);
        start = 0;
        end = text.Length;
        for (int i = 0; i + 1 < bounds.Length; i++)
        {
            if (at >= bounds[i] && at < bounds[i + 1])
            {
                start = bounds[i];
                end = bounds[i + 1];
                return;
            }
        }
    }

    // The nearest ancestor that is a block (not inline-level), where the paragraph a triple press selects ends.
    private Node BlockOfNode(Node n)
    {
        for (Node e = n.Kind == NodeKind.Element ? n : n.Parent; !e.IsNull; e = e.Parent)
        {
            if (e.Kind != NodeKind.Element)
            {
                continue;
            }

            StyledNode s = _page.Styled.FindBySource(e.Index);
            if (s.IsNull ? e.Parent.IsNull : !s.Values.Display.IsInlineLevel && !s.Values.Display.IsNone && !s.Values.Display.IsContents)
            {
                return e;
            }
        }

        return n.Parent.IsNull ? n : n.Parent;
    }

    // A press that lands on the root element is in the empty space below or beside the content, and selects nothing.
    private static bool PointIsOnContent(Node target) => !FocusRules.IsHtml(target, "html");

    private static bool InFormControl(Node n)
    {
        for (Node e = n.IsElement ? n : n.Parent; !e.IsNull; e = e.Parent)
        {
            if (e.IsElement && (FocusRules.IsHtml(e, "input") || FocusRules.IsHtml(e, "textarea") || FocusRules.IsHtml(e, "select")
                || FocusRules.IsHtml(e, "button") || FocusRules.IsHtml(e, "option")))
            {
                return true;
            }
        }

        return false;
    }
}

using System.Globalization;
using OneRender.Forms;
using OneRender.Style;
using OneRender.Tree;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using RecursiveAI.OneHtml.Selectors;

namespace OneRender.Interaction;

// The keyboard and focus of a select with base appearance (HTML, the select element): the focus is on an option while the picker is open,
// keys move it without changing the value, and it goes back to the select when the picker closes. Which keys do what is left to the user
// agent by HTML; these are the reference browser's.
public sealed partial class InteractivePage
{
    private Node _pickerFocus;
    private Node _pickerFocusReturn;
    private bool _pickerOpenedByKey;
    private bool _openingByPress;

    // The release going on was on an option, so the click that follows it has nothing left to do.
    private bool _releasedOnOption;

    // The select whose picker the press that is down opened, and where that press was.
    private Node _pressedSelect;
    private double _pressedSelectX;
    private double _pressedSelectY;
    private const double DragPickDistance = 4;

    private bool IsBaseDropDown(Node select) =>
        (!IsMultipleOrList(select) || IsOneRowMultiple(select)) && _page.Styled.FindBySource(select.Index) is { IsNull: false } s && s.Values.Appearance is AppearanceKind.BaseSelect or AppearanceKind.Base;

    // HTML rendering of the select element: a multiple select whose size is 1 is a drop-down when it has its base appearance.
    private static bool IsOneRowMultiple(Node select) =>
        FocusRules.HasAttribute(select, "multiple") && int.TryParse(DocumentSnapshots.Attr(select, "size"), out int size) && size == 1;

    // The mode a picker had as it opened, noted before a flush that may already have changed it.
    private (MutableNode Select, int Mode)? _modeAtOpen;

    // showPicker() only sets the document's state, and the script can change what the picker is before the page next looks: the flush that
    // shows the picker then shows the change too. The cascade of the version the select was opened in still says what it opened as.
    private void NoteModeAtOpen()
    {
        (MutableNode element, long version) = _mutable!.LastOpened;
        _modeAtOpen = null;
        if (element.IsNull || version < 0)
        {
            return;
        }

        DocumentStyles styles;
        Node select;
        if (PendingStep() is { } step && step.To.Version == version)
        {
            styles = step.Styles;
            select = step.To.ToNode(element);
        }
        else if (_snap!.Version == version)
        {
            styles = CurrentView();
            select = _snap.ToNode(element);
        }
        else
        {
            return;
        }

        if (select.IsNull || !FocusRules.IsHtml(select, "select") || _page.Form.OpenIndex == select.Index)
        {
            return;
        }

        _modeAtOpen = (element, PickerMode(new StyleSource(styles), styles.Document.GetNode(select.Index)));
    }

    // What the open picker of a select is made of: whether it is a list box, and whether the select and its picker have their base appearance.
    private int PickerMode(Node select) => PickerMode(_live is not null ? new StyleSource(_live) : new StyleSource(_view), select);

    private static int PickerMode(StyleSource styles, Node select)
    {
        static bool Base(ComputedStyle? style) => style?.GetPropertyValue("appearance") is "base-select" or "base";
        return (IsMultipleOrList(select) ? 4 : 0) | (Base(styles.GetStyle(select)) ? 1 : 0) | (Base(styles.GetPseudoStyle(select, PseudoElementKind.Picker)) ? 2 : 0);
    }

    // HTML, the select element: the picker closes when the select stops or starts being drawn with its base appearance, or becomes a list
    // box. The page follows the document's state at its next flush.
    private void CloseStaleSelectPicker()
    {
        int open = _page.Form.OpenIndex;
        if (open < 0)
        {
            return;
        }

        Node select = _page.Document.GetNode(open);
        if (!FocusRules.IsHtml(select, "select"))
        {
            return;
        }

        int mode = PickerMode(select);
        if (_page.Form.OpenMode < 0)
        {
            _page.Form.OpenMode = mode;
        }
        else if (_page.Form.OpenMode != mode && _bridge.ToMutable(select) is { IsNull: false } m)
        {
            _page.Form.OpenMode = mode;
            _bridge.Doc.SetFormState(m, FormStateKind.Open, null);
        }
    }

    // A select's picker is an auto popover (HTML, the select element): showing another one, or a modal dialog, that is not inside it closes it.
    private InputOutcome CloseSelectPickerFor(Node shown, CancellationToken ct)
    {
        int open = _page.Form.OpenIndex;
        if (open < 0)
        {
            return InputOutcome.None;
        }

        Node select = _page.Document.GetNode(open);
        if (!FocusRules.IsHtml(select, "select") || !IsBaseDropDown(select))
        {
            return InputOutcome.None;
        }

        for (Node n = shown; !n.IsNull; n = n.Parent)
        {
            if (n.Equals(select))
            {
                return InputOutcome.None;
            }
        }

        return CloseDropdown(ct);
    }

    // Whether a point on a select is on its picker: on content in it, or on the picker's own box, which has no element of its own.
    private bool IsInPickerAt(Node select, Node target, double x, double y)
    {
        if (!target.Equals(select))
        {
            return FocusRules.IsInPicker(target, _page.Styled);
        }

        if (!_hits.HitTest(x, y, out HitResult hit))
        {
            return false;
        }

        for (StyledNode s = hit.Element; !s.IsNull; s = s.Parent)
        {
            if (_page.Styled.PseudoOf(s.Index) == PseudoElementKind.Picker)
            {
                return true;
            }
        }

        return false;
    }

    // The select with base appearance whose button a press at this point is on: not one of its options, and nothing in its picker.
    private Node PressedSelectButton(Node target, in PointerInput p)
    {
        Node select = SelectOfTarget(target, out Node option);
        return !select.IsNull && option.IsNull && !IsDisabledControl(select) && IsBaseDropDown(select) && !IsInPickerAt(select, target, p.X, p.Y)
            ? select
            : default;
    }

    // Default action of mousedown on such a select: the picker opens, with the focus on one of its options, or closes. The select itself does
    // not take the focus on the way.
    private InputOutcome PressSelect(Node select, in PointerInput p)
    {
        InputOutcome outcome;
        if (_page.Form.IsOpen(select))
        {
            outcome = CloseDropdown(default);
        }
        else
        {
            _openingByPress = true;
            outcome = OpenDropdown(select, default);
            _openingByPress = false;
        }

        select = Renode(select);
        if (select.IsNull)
        {
            return outcome;
        }

        if (_page.Form.IsOpen(select))
        {
            _pressedSelect = select;
            _pressedSelectX = p.X;
            _pressedSelectY = p.Y;
        }

        if (_focused.IsNull || !SelectOfTarget(_focused, out _).Equals(select))
        {
            outcome |= SetFocus(select, FocusReason.PointingDevice, scroll: false);
        }

        return outcome;
    }

    // A mouse or pen picks when it is released on an option, before the click. So the press that opened a picker can be dragged to an
    // option; a release where that press was does not choose, also when the picker covers its select. A canceled release chooses nothing.
    private InputOutcome ReleaseOnOption(Node target, in PointerInput p, bool canceled)
    {
        Node pressed = _pressedSelect;
        _pressedSelect = default;
        _releasedOnOption = false;
        Node select = SelectOfTarget(target, out Node option);
        if (select.IsNull || option.IsNull || !_page.Form.IsOpen(select) || !IsBaseDropDown(select))
        {
            return InputOutcome.None;
        }

        _releasedOnOption = true;
        bool opening = !pressed.IsNull && Renode(pressed).Equals(select)
            && Math.Abs(p.X - _pressedSelectX) <= DragPickDistance && Math.Abs(p.Y - _pressedSelectY) <= DragPickDistance;
        return canceled || opening || IsDisabledControl(option) ? InputOutcome.None : PickInPicker(select, option, default);
    }

    // An option picked with the pointer or a key: a multiple select toggles it and stays open, any other takes it and closes.
    private InputOutcome PickInPicker(Node select, Node option, CancellationToken ct) =>
        FocusRules.HasAttribute(select, "multiple")
            ? ToggleOption(select, option, ct)
            : ChooseInPicker(select, IndexOfOption(select, option), ct) | CloseDropdown(ct);

    // The elements of an open picker that the keyboard can stop at, in tree order: its options and any interactive content.
    private List<Node> PickerStops(Node select)
    {
        var stops = new List<Node>();
        Node button = default;
        for (Node c = select.FirstChild; !c.IsNull; c = c.NextSibling)
        {
            if (c.IsElement)
            {
                button = FocusRules.IsHtml(c, "button") ? c : default;
                break;
            }
        }

        Node n = select.FirstChild;
        while (!n.IsNull)
        {
            if (n.IsElement && !n.Equals(button) && FocusRules.IsFocusable(n, _page.Styled))
            {
                stops.Add(n);
            }

            Node next = n.IsElement && !n.Equals(button) ? n.FirstChild : default;
            for (Node up = n; next.IsNull && !up.IsNull && !up.Equals(select); up = up.Parent)
            {
                next = up.NextSibling;
            }

            n = next;
        }

        return stops;
    }

    // A picker with interactive content besides its options behaves as a dialog: Tab walks through all of it and does not close it.
    private static bool IsDialogPicker(List<Node> stops) => stops.Exists(n => !FocusRules.IsHtml(n, "option"));

    // Tab inside such a picker. False at either end of it, and in any other picker.
    private bool TryTabInPicker(bool forward, out InputOutcome outcome)
    {
        outcome = InputOutcome.None;
        Node select = _focused.IsNull ? default : SelectOfTarget(_focused, out _);
        if (select.IsNull || _focused.Equals(select) || !_page.Form.IsOpen(select) || !IsBaseDropDown(select))
        {
            return false;
        }

        List<Node> stops = PickerStops(select);
        int at = stops.IndexOf(_focused);
        int next = at + (forward ? 1 : -1);
        if (at < 0 || next < 0 || next >= stops.Count || !IsDialogPicker(stops))
        {
            return false;
        }

        outcome = FocusOption(stops[next], true);
        return true;
    }

    // The index of the focused option, or for other content of a picker that of the option before it (going down) or after it (going up).
    private static int OptionIndexNear(Node select, Node element, int step)
    {
        int before = -1, count = OptionCount(select);
        for (int i = 0; i < count; i++)
        {
            if ((OptionAt(select, i).CompareDocumentPosition(element) & DocumentPosition.Following) != 0)
            {
                before = i;
            }
        }

        return step > 0 ? before : before + 1;
    }

    // After the page was rebuilt for a picker that opened or closed.
    private InputOutcome MovePickerFocus(CancellationToken ct)
    {
        Node opened = _pickerFocus, closed = _pickerFocusReturn;
        _pickerFocus = default;
        _pickerFocusReturn = default;
        InputOutcome outcome = InputOutcome.None;
        if (!closed.IsNull && (closed = Renode(closed)) is { IsNull: false } && !_page.Form.IsOpen(closed))
        {
            outcome |= SetFocus(closed, FocusReason.Script, false);
        }

        if (!opened.IsNull && (opened = Renode(opened)) is { IsNull: false } && _page.Form.IsOpen(opened))
        {
            int sel = GetSelectedIndex(opened);
            Node option = sel >= 0 ? OptionAt(opened, sel) : default;
            if (option.IsNull || IsDisabledControl(option))
            {
                int first = NextEnabledOption(opened, -1, 1);
                option = first >= 0 ? OptionAt(opened, first) : default;
            }

            List<Node> stops = IsBaseDropDown(opened) ? PickerStops(opened) : [];
            if (IsDialogPicker(stops))
            {
                option = stops[0];
            }

            if (!option.IsNull && FocusRules.IsInPicker(option, _page.Styled))
            {
                outcome |= FocusOption(option, _pickerOpenedByKey);
            }
        }

        _pickerOpenedByKey = false;
        return outcome;
    }

    // The ring shows when the keyboard brought the focus. A press shows none; otherwise it follows the rule for focus a script moves. The
    // option is scrolled into view no further than it has to be.
    private InputOutcome FocusOption(Node option, bool byKey)
    {
        bool? was = _focusVisibleOverride;
        _focusVisibleOverride = byKey ? true : _openingByPress ? false : null;
        InputOutcome outcome = SetFocus(option, byKey ? FocusReason.Keyboard : FocusReason.Script, scroll: false);
        _focusVisibleOverride = was;
        if ((option = Renode(option)) is { IsNull: false } && ScrollIntoView(option))
        {
            outcome |= InputOutcome.Scrolled;
        }

        return outcome;
    }

    private int PagedInPicker(Node select, int current, int step)
    {
        int edge = LastInSight(select, current, step, out _);
        if (edge != current)
        {
            return edge;
        }

        LastInSight(select, current, -step, out int page);
        return PagedOption(select, current, step * Math.Max(1, page));
    }

    // The farthest option from one of them that is wholly in sight, going one way, and how many options away it is.
    private int LastInSight(Node select, int from, int step, out int count)
    {
        int last = from;
        count = 0;
        for (int next = NextShownOption(select, from, step); next >= 0 && IsInSight(OptionAt(select, next)); next = NextShownOption(select, next, step))
        {
            last = next;
            count++;
        }

        return last;
    }

    private bool IsInSight(Node option)
    {
        Layout.Rect box = _queries.GetBoundingClientRect(option);
        return HitsInside(option, box.X + 1, box.Y + 1) && HitsInside(option, box.X + 1, box.Y + box.Height - 1);
    }

    private bool HitsInside(Node element, double x, double y)
    {
        for (Node n = ElementFromPoint(x, y); !n.IsNull; n = n.Parent)
        {
            if (n.Equals(element))
            {
                return true;
            }
        }

        return false;
    }

    // Tab from the picker closes it, and goes on from the select.
    private InputOutcome LeaveSelectPicker(CancellationToken ct) =>
        !_focused.IsNull && SelectOfTarget(_focused, out _) is { IsNull: false } select && !_focused.Equals(select) && _page.Form.IsOpen(select) && IsBaseDropDown(select)
            ? CloseDropdown(ct)
            : InputOutcome.None;

    // As NextEnabledOption, passing over options the picker does not show (hidden ones, and those with display: none).
    private int NextShownOption(Node select, int from, int step)
    {
        int next = NextEnabledOption(select, from, step);
        while (next >= 0 && OptionAt(select, next) is { IsNull: false } option && (_page.Styled.FindBySource(option.Index) is not { IsNull: false } s || s.Values.Display.IsNone))
        {
            next = NextEnabledOption(select, next, step);
        }

        return next;
    }

    // Whether a key picks the focused option of a picker on keydown, so that canceling its keypress does not keep it from doing so.
    private bool PicksOnKeyDown() =>
        !_focused.IsNull && SelectOfTarget(_focused, out Node option) is { IsNull: false } select && !option.IsNull
        && (FocusRules.IsBaseListBox(select, _page.Styled) || (_page.Form.IsOpen(select) && IsBaseDropDown(select)));

    private bool TryBaseSelectKey(string key, KeyModifiers mods, CancellationToken ct, out InputOutcome outcome)
    {
        outcome = InputOutcome.None;
        if (_focused.IsNull || (mods & (KeyModifiers.Control | KeyModifiers.Meta)) != 0)
        {
            return false;
        }

        if (FocusRules.IsHtml(_focused, "select"))
        {
            return TrySelectButtonKey(key, ct, out outcome);
        }

        Node select = SelectOfTarget(_focused, out Node focused);
        bool list = !select.IsNull && FocusRules.IsBaseListBox(select, _page.Styled);
        if (select.IsNull || (!list && (!_page.Form.IsOpen(select) || !IsBaseDropDown(select))) || IsDisabledControl(select))
        {
            return false;
        }

        // Interactive content of a picker keeps its keys, but for those that move among the options and close the picker.
        bool onOption = !focused.IsNull && focused.Equals(_focused);
        if (!onOption && (list || (focused.IsNull && !IsInPickerAt(select, _focused, 0, 0))
            || key is not ("ArrowDown" or "ArrowUp" or "ArrowLeft" or "ArrowRight" or "Home" or "End" or "Escape")))
        {
            return false;
        }

        int next;
        // In vertical writing the options of a picker stack across the page, and the arrows along that axis step through them.
        WritingModeKind mode = _page.Styled.FindBySource(focused.Index) is { IsNull: false } box ? box.Values.WritingMode : WritingModeKind.HorizontalTb;
        key = (mode, key) switch
        {
            (WritingModeKind.VerticalRl or WritingModeKind.SidewaysRl, "ArrowLeft") or (WritingModeKind.VerticalLr or WritingModeKind.SidewaysLr, "ArrowRight") => "ArrowDown",
            (WritingModeKind.VerticalRl or WritingModeKind.SidewaysRl, "ArrowRight") or (WritingModeKind.VerticalLr or WritingModeKind.SidewaysLr, "ArrowLeft") => "ArrowUp",
            _ => key,
        };
        int current = focused.IsNull ? OptionIndexNear(select, _focused, key == "ArrowUp" ? -1 : 1) : IndexOfOption(select, focused);
        switch (key)
        {
            case "ArrowDown":
                next = NextShownOption(select, current, 1);
                break;
            case "ArrowUp":
                next = NextShownOption(select, current, -1);
                break;
            case "Home":
                next = NextShownOption(select, -1, 1);
                break;
            case "End":
                next = NextShownOption(select, OptionCount(select), -1);
                break;
            case "PageDown":
            case "PageUp":
                // In a list box a page is what it shows, keeping one row in sight. A picker pages by what is in sight: to the last option
                // shown that way, and from there a page further.
                next = list
                    ? PagedOption(select, current, (key == "PageDown" ? 1 : -1) * Math.Max(1, (int.TryParse(select.GetAttribute("size"), NumberStyles.None, CultureInfo.InvariantCulture, out int rows) && rows > 0 ? rows : 4) - 1))
                    : PagedInPicker(select, current, key == "PageDown" ? 1 : -1);
                break;
            case "ArrowLeft":
            case "ArrowRight":
                return true;
            case "Enter":
            case " " when _typeAheadLength == 0 || _lastTime - _typeAheadTime > 1000:
                outcome = list ? PickInListBox(select, focused, ct) : PickInPicker(select, focused, ct);
                return true;
            case "Escape" when !list:
                outcome = CloseDropdown(ct);
                return true;
            default:
                if ((mods & KeyModifiers.Alt) != 0 || !TryTypeAhead(select, key, current, out next))
                {
                    return false;
                }

                break;
        }

        if (next >= 0)
        {
            outcome = FocusOption(OptionAt(select, next), true);
        }

        return true;
    }

    // A key on the select itself: these keys open a closed picker and leave the value alone. With the focus back on the select of an open
    // picker they move into it or close it.
    private bool TrySelectButtonKey(string key, CancellationToken ct, out InputOutcome outcome)
    {
        outcome = InputOutcome.None;
        Node select = _focused;
        if (IsDisabledControl(select) || !IsBaseDropDown(select) || key is not (" " or "Enter" or "ArrowDown" or "ArrowUp" or "ArrowLeft" or "ArrowRight" or "Escape"))
        {
            return false;
        }

        if (!_page.Form.IsOpen(select))
        {
            if (key == "Escape")
            {
                return false;
            }

            _pickerOpenedByKey = true;
            outcome = OpenDropdown(select, ct);
        }
        else if (key is " " or "Enter" or "Escape")
        {
            outcome = CloseDropdown(ct);
        }
        else
        {
            int at = GetSelectedIndex(select);
            int next = at >= 0 ? at : NextShownOption(select, -1, 1);
            if (next >= 0)
            {
                outcome = FocusOption(OptionAt(select, next), true);
            }
        }

        return true;
    }
}

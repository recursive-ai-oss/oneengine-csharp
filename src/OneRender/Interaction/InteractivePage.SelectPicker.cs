using System.Globalization;
using OneRender.Forms;
using OneRender.Style;
using OneRender.Tree;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Css;

namespace OneRender.Interaction;

// The keyboard and focus of a select with base appearance (HTML, the select element): the focus is on an option while the picker is open,
// keys move it without changing the value, and it goes back to the select when the picker closes. Which keys do what is left to the user
// agent by HTML; these are the reference browser's.
public sealed partial class InteractivePage
{
    private Node _pickerFocus;
    private Node _pickerFocusReturn;
    private bool _pickerOpenedByKey;

    private bool IsBaseDropDown(Node select) =>
        !IsMultipleOrList(select) && _page.Styled.FindBySource(select.Index) is { IsNull: false } s && s.Values.Appearance is AppearanceKind.BaseSelect or AppearanceKind.Base;

    // Whether a click on a select landed on its picker: on content in it, or on the picker's own box, which has no element of its own.
    private bool ClickedInPicker(Node select, Node target, DomEvent click)
    {
        if (!target.Equals(select))
        {
            return FocusRules.IsInPicker(target, _page.Styled);
        }

        if (click is not MouseEvent me || !_hits.HitTest(me.ClientX, me.ClientY, out HitResult hit))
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

            if (!option.IsNull && FocusRules.IsInPicker(option, _page.Styled))
            {
                outcome |= FocusOption(option, _pickerOpenedByKey);
            }
        }

        _pickerOpenedByKey = false;
        return outcome;
    }

    // The ring shows when the keyboard brought the focus. Otherwise it follows the rule for focus a script moves: none after a pointer put
    // the focus where it is, as when the select was clicked.
    private InputOutcome FocusOption(Node option, bool byKey)
    {
        bool? was = _focusVisibleOverride;
        _focusVisibleOverride = byKey ? true : null;
        InputOutcome outcome = SetFocus(option, byKey ? FocusReason.Keyboard : FocusReason.Script, byKey);
        _focusVisibleOverride = was;
        return outcome;
    }

    // Tab from an option closes the picker, and goes on from the select.
    private InputOutcome LeaveSelectPicker(CancellationToken ct) =>
        !_focused.IsNull && SelectOfTarget(_focused, out Node option) is { IsNull: false } select && !option.IsNull && _page.Form.IsOpen(select) && IsBaseDropDown(select)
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
            // A closed one: these keys open it and leave the value alone.
            if (!_page.Form.IsOpen(_focused) && !IsDisabledControl(_focused) && IsBaseDropDown(_focused)
                && key is " " or "Enter" or "ArrowDown" or "ArrowUp" or "ArrowLeft" or "ArrowRight")
            {
                _pickerOpenedByKey = true;
                outcome = OpenDropdown(_focused, ct);
                return true;
            }

            return false;
        }

        Node select = SelectOfTarget(_focused, out Node focused);
        bool list = !select.IsNull && FocusRules.IsBaseListBox(select, _page.Styled);
        if (select.IsNull || focused.IsNull || (!list && (!_page.Form.IsOpen(select) || !IsBaseDropDown(select))) || IsDisabledControl(select))
        {
            return false;
        }

        int current = IndexOfOption(select, focused);
        int next;
        // In vertical writing the options of a picker stack across the page, and the arrows along that axis step through them.
        WritingModeKind mode = _page.Styled.FindBySource(focused.Index) is { IsNull: false } box ? box.Values.WritingMode : WritingModeKind.HorizontalTb;
        key = (mode, key) switch
        {
            (WritingModeKind.VerticalRl or WritingModeKind.SidewaysRl, "ArrowLeft") or (WritingModeKind.VerticalLr or WritingModeKind.SidewaysLr, "ArrowRight") => "ArrowDown",
            (WritingModeKind.VerticalRl or WritingModeKind.SidewaysRl, "ArrowRight") or (WritingModeKind.VerticalLr or WritingModeKind.SidewaysLr, "ArrowLeft") => "ArrowUp",
            _ => key,
        };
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
                // In a list box a page is what it shows, keeping one row in sight.
                int page = list ? Math.Max(1, (int.TryParse(select.GetAttribute("size"), NumberStyles.None, CultureInfo.InvariantCulture, out int rows) && rows > 0 ? rows : 4) - 1) : DropdownPage;
                next = PagedOption(select, current, key == "PageDown" ? page : -page);
                break;
            case "ArrowLeft":
            case "ArrowRight":
                return true;
            case "Enter":
            case " " when _typeAheadLength == 0 || _lastTime - _typeAheadTime > 1000:
                outcome = list ? PickInListBox(select, focused, ct) : ChooseInPicker(select, current, ct) | CloseDropdown(ct);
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
}

using OneRender.Forms;
using OneRender.Interaction;
using OneRender.Style;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Css;

namespace OneRender.Tree;

// A select with its base appearance (CSS Forms 1; HTML rendering of the select element). It is no widget: the select is an ordinary box that
// holds its button (the first child, when it is a button, else the text of the selected option) and the picker icon, and its other children
// go into the box of ::picker(select), a popover anchored to the select, while it is open. Without base appearance on the picker the
// options are listed by the drop-down of an ordinary select.
public sealed partial class HtmlFrontEnd
{
    // The selects built with their base appearance, by styled node: the box their children go into while open, or -1. And the way back.
    private readonly Dictionary<int, int> _baseSelects = [];
    private readonly Dictionary<int, int> _pickerOwners = [];

    private void ForgetSelectPicker(int styledIdx)
    {
        if (_baseSelects.Remove(styledIdx, out int picker))
        {
            _pickerOwners.Remove(picker);
        }

        _pickerOwners.Remove(styledIdx);
    }

    // Marks the picker of a select and the boxes made for its ::before and ::after, whose rules the select's own style says nothing about.
    internal void MarkPickerDirty(StyledTree tree, int select)
    {
        if (!_baseSelects.TryGetValue(select, out int picker) || picker < 0 || tree.PseudoOf(picker) != PseudoElementKind.Picker)
        {
            return;
        }

        tree.MarkStyleDirty(picker);
        for (int c = tree.FirstChildOf(picker); c >= 0; c = tree.NextSiblingOf(c))
        {
            if (tree.SourceIndexOf(c) < 0)
            {
                tree.MarkStyleDirty(c);
            }
        }
    }

    private bool HasBaseAppearance(Node select) =>
        !_current.IsNull && _current.GetStyle(select).GetPropertyValue("appearance") is "base-select" or "base";

    private bool HasBasePicker(Node select) =>
        !_current.IsNull && _current.GetPseudoStyle(select, PseudoElementKind.Picker)?.GetPropertyValue("appearance") is "base-select" or "base";

    // Whether what is inside the select is rendered with base appearance (HTML: "a select's contents are being rendered with base appearance").
    private bool BaseSelectContents(Node select) =>
        !select.IsNull && HasBaseAppearance(select) && (IsListbox(select) || HasBasePicker(select));

    // The select an option, optgroup or legend belongs to: its nearest select ancestor, through any wrappers.
    private static Node SelectAbove(Node element)
    {
        Node p = element.Parent;
        for (int i = 0; i < 64 && !p.IsNull && p.IsElement; i++, p = p.Parent)
        {
            if (IsHtmlTag(p, "select"))
            {
                return p;
            }
        }

        return default;
    }

    private static bool HasOption(Node select)
    {
        for (Node c = select.FlatFirstChild; !c.IsNull; c = c.FlatNextSibling)
        {
            if (c.IsElement && (IsHtmlTag(c, "option") || HasOption(c)))
            {
                return true;
            }
        }

        return false;
    }

    private static Node ButtonOfSelect(Node select)
    {
        for (Node c = select.FlatFirstChild; !c.IsNull; c = c.FlatNextSibling)
        {
            if (c.IsElement)
            {
                return IsHtmlTag(c, "button") ? c : default;
            }
        }

        return default;
    }

    // The select's own box: no widget. Its look is the user agent's rules for a select with base appearance, which the cascade applies.
    private StyleId ApplyBaseSelect(Node element, StyleId style)
    {
        ComputedValues v = _tree.Styles[style];
        v.AppearanceDisabled = true;
        v.Control = ControlKind.None;
        v.NativeFrame = false;
        v.ControlState = (element.Matches(DisabledSelector) ? ControlStates.Disabled : ControlStates.None)
            | (Form is not null && Form.IsOpen(element) ? ControlStates.Open : ControlStates.None);
        if (!_current.IsNull)
        {
            ComputedStyle source = _current.GetStyle(element);
            // The native control clips to its content box; this one clips where any box does.
            if (!AppearanceDisabling.IsAuthorDeclared(source, "overflow-clip-margin"))
            {
                v.OverflowClipMarginBox = ClipMarginBoxKind.PaddingBox;
            }

            if (IsListbox(element))
            {
                SizeBaseListbox(element, source, ref v);
            }
            else if (!AppearanceDisabling.IsAuthorDeclared(source, "overflow-x") && !AppearanceDisabling.IsAuthorDeclared(source, "overflow-y"))
            {
                // The native drop-down clips its value; this one is an ordinary box.
                v.OverflowX = v.OverflowY = OverflowKind.Visible;
            }
        }

        return _tree.Styles.Derive(style, in v);
    }

    // HTML rendering, list box with base appearance: as many rows of 24 px or a line as its size attribute says, four without one. The rows are
    // the content box, which is what web content expects of the declared border-box sizing.
    private void SizeBaseListbox(Node element, ComputedStyle source, ref ComputedValues v)
    {
        bool vertical = v.WritingMode != WritingModeKind.HorizontalTb;
        if (AppearanceDisabling.IsAuthorDeclared(source, vertical ? "width" : "height") || AppearanceDisabling.IsAuthorDeclared(source, "block-size"))
        {
            return;
        }

        // The classic list box centers what does not fill it; this one is an ordinary scroll container.
        if (!AppearanceDisabling.IsAuthorDeclared(source, "align-content"))
        {
            v.AlignContent = AlignKind.Normal;
        }

        if (!AppearanceDisabling.IsAuthorDeclared(source, "align-items"))
        {
            v.AlignItems = AlignKind.Normal;
        }

        if (!AppearanceDisabling.IsAuthorDeclared(source, "vertical-align"))
        {
            v.VerticalAlign = VerticalAlignKind.Baseline;
            v.VerticalAlignOffset = Length.Zero;
        }

        int size = ListSize(element);
        var rows = Length.FromPx((size > 0 ? size : 4) * Math.Max(24 * v.Zoom, FormMetrics.UsedLineHeight(_tree.Styles.Fonts, in v)));
        if (vertical)
        {
            v.Width = rows;
        }
        else
        {
            v.Height = rows;
        }

        if (!AppearanceDisabling.IsAuthorDeclared(source, "box-sizing"))
        {
            v.BoxSizing = BoxSizingKind.ContentBox;
        }
    }

    // The legend of a disabled option group takes half the color around it, like the options under it.
    private StyleId DisabledLegendStyle(Node element, StyleId style, StyleId parentStyle) =>
        !_current.IsNull && element.Parent.HasAttribute("disabled") && !SelectAbove(element).HasAttribute("disabled")
            && !AppearanceDisabling.IsAuthorDeclared(_current.GetStyle(element), "color") ? HalfColor(style, parentStyle) : style;

    private StyleId HalfColor(StyleId style, StyleId parentStyle)
    {
        ComputedValues v = _tree.Styles[style];
        ColorValue around = _tree.Styles[parentStyle].Color;
        v.Color = new ColorValue(around.R, around.G, around.B, around.A * 0.5f);
        return _tree.Styles.Derive(style, in v);
    }

    // Called once for a select with base appearance, before its children are built: where they go.
    private void OpenSelectContents(Node element, int idx)
    {
        int picker = -1;
        bool open = !IsListbox(element) && Form is not null && Form.IsOpen(element);
        // A closed picker keeps its box when an author rule gives it a display, which outweighs the one that hides a closed popover, and when
        // its display has a discrete transition, hidden then, so that closing it can run one.
        bool authorShown = !open && !IsListbox(element) && HasBasePicker(element) && _current.GetPseudoStyle(element, PseudoElementKind.Picker) is { } closed
            && AppearanceDisabling.IsAuthorDeclared(closed, "display");
        if (open || authorShown || (!IsListbox(element) && HasBasePicker(element) && LeavesByTransition(element)))
        {
            if (HasBasePicker(element) && _current.GetPseudoStyle(element, PseudoElementKind.Picker) is { } rules)
            {
                StyleId sid = PickerStyle(rules, _tree.StyleOf(idx), open);
                if (!open || !_tree.Styles[sid].Display.IsNone)
                {
                    picker = _tree.NewNode(StyledNodeKind.Element, idx, sid, -1);
                    if (picker >= 0)
                    {
                        _tree.SetComputedSource(picker, rules);
                        _tree.SetPseudo(picker, PseudoElementKind.Picker);
                        _pickerOwners[picker] = idx;
                        AddPickerPseudo(element, picker, PseudoElementKind.PickerBefore, 0);
                        if (open)
                        {
                            AddBackdrop(_current, element, picker, idx, PseudoElementKind.PickerBackdrop);
                        }
                    }
                }
            }
            else
            {
                picker = AddSelectPopup(element, idx);
                _popupParent = -1;
            }
        }

        _baseSelects[idx] = picker;
    }

    // The picker is in the top layer, above the rest of the page, as a showing popover is (CSS Position 4).
    private bool LeavesByTransition(Node element) =>
        _current.GetPseudoStyle(element, PseudoElementKind.Picker)?.GetPropertyValue("transition-behavior")?.Contains("allow-discrete", StringComparison.Ordinal) == true;

    private StyleId PickerStyle(ComputedStyle rules, StyleId select, bool open)
    {
        StyleId sid = Resolve(rules, select, true, false);
        ComputedValues v = _tree.Styles[sid];
        // Closed, it is in the top layer only while a transition takes it out.
        bool stays = !open && AppearanceDisabling.IsAuthorDeclared(rules, "display");
        if (!stays)
        {
            v.Control = ControlKind.SelectPopup;
            v.TopLayerOrder = TopLayerRank.Popup;
            v.ZIndexAuto = false;
            v.ZIndex = int.MaxValue;
            if (!open)
            {
                v.Display = DisplayType.None;
            }
        }

        return _tree.Styles.Derive(sid, in v);
    }

    private void AddSelectPart(Node owner, int ownerIdx, PseudoElementKind part, int depth)
    {
        if (!_current.IsNull && _current.GetPseudoStyle(owner, part) is { } rules)
        {
            CreatePseudoNode(StyledNodeKind.Element, rules, ownerIdx, owner, depth, _current, part);
        }
    }

    private void AddPickerPseudo(Node select, int picker, PseudoElementKind part, int depth)
    {
        if (!_current.IsNull && _current.GetPseudoStyle(select, part) is { } rules)
        {
            CreatePseudoNode(part == PseudoElementKind.PickerBefore ? StyledNodeKind.Before : StyledNodeKind.After, rules, picker, select, depth, _current, part);
        }
    }

    // A picker shown in the flow while closed comes after the select's ::before and button, not where it was made for its contents to go into.
    private void OrderShownPicker(int picker)
    {
        if (picker < 0 || _tree.PseudoOf(picker) != PseudoElementKind.Picker || _tree.Styles[_tree.StyleOf(picker)].TopLayerOrder != 0)
        {
            return;
        }

        for (int anchor = picker; _tree.NextSiblingOf(picker) >= 0;)
        {
            int last = picker;
            while (_tree.NextSiblingOf(last) >= 0)
            {
                last = _tree.NextSiblingOf(last);
            }

            _tree.MoveBefore(last, anchor);
            anchor = last;
        }
    }

    // Called once the select's children are built: what comes last in its picker.
    private void EndSelectPicker(StyleSource styles, Node select, int picker, int depth)
    {
        if (picker >= 0 && _tree.PseudoOf(picker) == PseudoElementKind.Picker)
        {
            AddPickerPseudo(select, picker, PseudoElementKind.PickerAfter, depth);
            AddFirstLetter(styles, select, picker, PseudoElementKind.PickerFirstLetter, PseudoElementKind.PickerFirstLine);
        }
    }

    // An option group shows its legend child, or else its label (HTML rendering of the optgroup element).
    private void AddOptgroupLabel(Node group, int idx)
    {
        if (group.GetAttribute("label") is not { Length: > 0 } label)
        {
            return;
        }

        for (Node c = group.FlatFirstChild; !c.IsNull; c = c.FlatNextSibling)
        {
            if (c.IsElement)
            {
                if (IsHtmlTag(c, "legend"))
                {
                    return;
                }

                break;
            }
        }

        StyleTable table = _tree.Styles;
        StyleId anon = table.GetAnonymous(_tree.StyleOf(idx), DisplayType.Block);
        ComputedValues v = table[anon];
        v.PaddingLeft = v.PaddingRight = Length.FromPx(v.FontSize / 2);
        v.MinHeight = Length.FromPx(FormMetrics.UsedLineHeight(table.Fonts, in v));
        int box = _tree.NewNode(StyledNodeKind.Element, idx, table.Derive(anon, in v), -1);
        if (box >= 0)
        {
            _tree.AppendText(box, label, -1);
        }
    }
}

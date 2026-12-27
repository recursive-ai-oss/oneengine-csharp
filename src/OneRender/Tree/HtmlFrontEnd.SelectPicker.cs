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

    private bool HasBaseAppearance(Node select) =>
        !_current.IsNull && _current.GetStyle(select).GetPropertyValue("appearance") == "base-select";

    private bool HasBasePicker(Node select) =>
        !_current.IsNull && _current.GetPseudoStyle(select, PseudoElementKind.Picker)?.GetPropertyValue("appearance") == "base-select";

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

    // The select's own box: the rules of the HTML rendering section for a select with base appearance, wherever the author declares nothing.
    private StyleId ApplyBaseSelect(Node element, ComputedStyle source, ComputedValues v, StyleId style, StyleId parentStyle)
    {
        StyleTable table = _tree.Styles;
        ComputedValues parent = parentStyle.IsNone ? v : table[parentStyle];
        bool listbox = IsListbox(element);
        ApplyBaseAppearance(ref v, ControlKind.ButtonInput, source, in parent);
        v.Control = ControlKind.None;
        v.NativeFrame = false;
        v.ControlState = (element.Matches(DisabledSelector) ? ControlStates.Disabled : ControlStates.None)
            | (Form is not null && Form.IsOpen(element) ? ControlStates.Open : ControlStates.None);
        if ((v.ControlState & ControlStates.Disabled) != 0)
        {
            if (!AppearanceDisabling.IsAuthorDeclared(source, "color"))
            {
                v.Color = new ColorValue(parent.Color.R, parent.Color.G, parent.Color.B, parent.Color.A * 0.5f);
            }

            if (!AppearanceDisabling.IsAuthorDeclared(source, "opacity"))
            {
                v.Opacity = 1;
            }
        }

        if (!AppearanceDisabling.IsAuthorDeclared(source, "line-height"))
        {
            v.LineHeight = parent.LineHeight;
        }

        if (!AppearanceDisabling.IsAuthorDeclared(source, "letter-spacing"))
        {
            v.LetterSpacing = parent.LetterSpacing;
        }

        if (!AppearanceDisabling.IsAuthorDeclared(source, "word-spacing"))
        {
            v.WordSpacing = parent.WordSpacing;
        }

        if (listbox)
        {
            return table.Derive(style, in v);
        }

        if (!AppearanceDisabling.IsAuthorDeclared(source, "display"))
        {
            v.Display = new DisplayType(OuterDisplay.Inline, InnerDisplay.Flex);
        }

        if (!AppearanceDisabling.IsAuthorDeclared(source, "padding-top") && !AppearanceDisabling.IsAuthorDeclared(source, "padding-bottom"))
        {
            v.PaddingTop = v.PaddingBottom = Length.FromPx(v.FontSize / 4);
        }

        if (!AppearanceDisabling.IsAuthorDeclared(source, "row-gap"))
        {
            v.RowGap = Length.FromPx(v.FontSize / 2);
        }

        if (!AppearanceDisabling.IsAuthorDeclared(source, "column-gap"))
        {
            v.ColumnGap = Length.FromPx(v.FontSize / 2);
        }

        if (!AppearanceDisabling.IsAuthorDeclared(source, "align-content"))
        {
            v.AlignContent = AlignKind.Center;
        }

        // calc-size(auto, max(size, 24px, 1lh)): never less than a target one can hit (WCAG 2.2 §2.5.8).
        if (!AppearanceDisabling.IsAuthorDeclared(source, "min-height") && !AppearanceDisabling.IsAuthorDeclared(source, "min-block-size"))
        {
            v.MinHeight = Length.FromPx(Math.Max(24 * v.Zoom, FormMetrics.UsedLineHeight(table.Fonts, in v)));
        }

        if (!AppearanceDisabling.IsAuthorDeclared(source, "min-width") && !AppearanceDisabling.IsAuthorDeclared(source, "min-inline-size"))
        {
            v.MinWidth = Length.FromPx(24 * v.Zoom);
        }

        return table.Derive(style, in v);
    }

    // The options, option groups and legends inside such a select.
    private StyleId AdjustBaseSelectPart(Node element, StyleId style)
    {
        if (_current.IsNull)
        {
            return style;
        }

        ComputedStyle source = _current.GetStyle(element);
        StyleTable table = _tree.Styles;
        ComputedValues v = table[style];
        if (v.Display.IsNone || !IsHtmlTag(element, "option") || IsHtmlTag(element.Parent, "selectedcontent"))
        {
            return style;
        }

        if (!AppearanceDisabling.IsAuthorDeclared(source, "display"))
        {
            v.Display = new DisplayType(OuterDisplay.Block, InnerDisplay.Flex);
        }

        if (!AppearanceDisabling.IsAuthorDeclared(source, "min-width") && !AppearanceDisabling.IsAuthorDeclared(source, "min-inline-size"))
        {
            v.MinWidth = Length.FromPx(24 * v.Zoom);
        }

        if (!AppearanceDisabling.IsAuthorDeclared(source, "min-height") && !AppearanceDisabling.IsAuthorDeclared(source, "min-block-size"))
        {
            v.MinHeight = Length.FromPx(Math.Max(24 * v.Zoom, FormMetrics.UsedLineHeight(table.Fonts, in v)));
        }

        if (!AppearanceDisabling.IsAuthorDeclared(source, "padding-left"))
        {
            v.PaddingLeft = Length.FromPx(v.FontSize / 2);
        }

        if (!AppearanceDisabling.IsAuthorDeclared(source, "padding-right"))
        {
            v.PaddingRight = Length.FromPx(v.FontSize / 2);
        }

        if (!AppearanceDisabling.IsAuthorDeclared(source, "padding-bottom"))
        {
            v.PaddingBottom = Length.Zero;
        }

        if (!AppearanceDisabling.IsAuthorDeclared(source, "align-items"))
        {
            v.AlignItems = AlignKind.Center;
        }

        if (!AppearanceDisabling.IsAuthorDeclared(source, "row-gap"))
        {
            v.RowGap = Length.FromPx(v.FontSize / 2);
        }

        if (!AppearanceDisabling.IsAuthorDeclared(source, "column-gap"))
        {
            v.ColumnGap = Length.FromPx(v.FontSize / 2);
        }

        if (!AppearanceDisabling.IsAuthorDeclared(source, "white-space") && !AppearanceDisabling.IsAuthorDeclared(source, "text-wrap-mode"))
        {
            v.TextWrapMode = TextWrapModeKind.NoWrap;
        }

        if (!AppearanceDisabling.IsAuthorDeclared(source, "font-weight") && IsHtmlTag(element.Parent, "optgroup"))
        {
            v.FontWeight = 400;
        }

        if (element.Matches(DisabledSelector) && !AppearanceDisabling.IsAuthorDeclared(source, "color"))
        {
            v.Color = new ColorValue(v.Color.R, v.Color.G, v.Color.B, v.Color.A * 0.5f);
        }

        return table.Derive(style, in v);
    }

    // Called once for a select with base appearance, before its children are built: where they go.
    private void OpenSelectContents(Node element, int idx)
    {
        int picker = -1;
        if (!IsListbox(element) && Form is not null && Form.IsOpen(element))
        {
            if (HasBasePicker(element) && _current.GetPseudoStyle(element, PseudoElementKind.Picker) is { } rules)
            {
                StyleId sid = PickerStyle(rules, _tree.StyleOf(idx));
                if (!_tree.Styles[sid].Display.IsNone)
                {
                    picker = _tree.NewNode(StyledNodeKind.Element, idx, sid, -1);
                    if (picker >= 0)
                    {
                        _tree.SetComputedSource(picker, rules);
                        _tree.SetPseudo(picker, PseudoElementKind.Picker);
                        _pickerOwners[picker] = idx;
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
    private StyleId PickerStyle(ComputedStyle rules, StyleId select)
    {
        StyleId sid = Resolve(rules, select, true, false);
        ComputedValues v = _tree.Styles[sid];
        v.Control = ControlKind.SelectPopup;
        v.TopLayerOrder = TopLayerRank.Popup;
        v.ZIndexAuto = false;
        v.ZIndex = int.MaxValue;
        return _tree.Styles.Derive(sid, in v);
    }

    private void AddSelectPart(Node owner, int ownerIdx, PseudoElementKind part, int depth)
    {
        if (!_current.IsNull && _current.GetPseudoStyle(owner, part) is { } rules)
        {
            CreatePseudoNode(StyledNodeKind.Element, rules, ownerIdx, owner, depth, _current, part);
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

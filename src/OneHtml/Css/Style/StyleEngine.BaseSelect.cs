using System.Collections.Generic;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Selectors;

namespace RecursiveAI.OneHtml.Css;

// The user-agent declarations of a select with its base appearance (CSS Forms 1 appendix A; HTML rendering of the select element). Which rules
// apply depends on the select's own computed appearance, which no selector can ask, so the select is cascaded and then, when it computes to
// base-select, cascaded again with these among the user-agent rules. Its descendants then inherit its font and colour from the page. An option
// of such a select gets its rules the same way, by what its select computes to.
internal sealed partial class StyleEngine
{
    private const string BaseSelectCommon =
        "font: inherit; color: inherit; background-color: transparent; border: 1px solid currentcolor; border-radius: 0; box-sizing: border-box; user-select: none; "
        + "letter-spacing: inherit; word-spacing: inherit; line-height: inherit; text-transform: inherit; text-indent: inherit; text-shadow: inherit; "
        + "text-align: inherit; white-space: normal; cursor: default";

    private const string BaseSelectDropDown = BaseSelectCommon
        + "; border-radius: 0.5em; padding-block: 0.25em; padding-inline: 0.5em; display: inline-flex; gap: 0.5em; align-content: center; align-items: normal; "
        + "min-inline-size: calc-size(auto, max(size, 24px)); min-block-size: calc-size(auto, max(size, 24px, 1lh))";

    private const string BaseSelectListBox = BaseSelectCommon + "; padding: 0; display: inline-block; overflow: auto";

    private const string BaseSelectDisabled = "color: color-mix(currentcolor 50%, transparent); opacity: 1";

    private const string BaseSelectHover = "background-color: color-mix(currentcolor 10%, transparent)";

    private const string BaseSelectActive = "background-color: color-mix(currentcolor 20%, transparent)";

    // HTML rendering: the options of a select whose contents have the base appearance.
    private const string BaseOption = "min-inline-size: 24px; min-block-size: max(24px, 1lh); padding-inline: 0.5em; padding-block-end: 0; "
        + "align-items: center; gap: 0.5em; white-space: nowrap";

    // Above every selector, and below any author rule by origin.
    private const long BaseSelectSpecificity = long.MaxValue / 2;

    // A renderer adds the default look of its native select as a user sheet, which these declarations replace as they replace the user-agent
    // sheet: they are ranked with the user's normal declarations, above any layer of them. Their origin still reads as the user agent's.
    private static long AboveUserSheets(long key) => key | (1L << Cand.TierShift) | uint.MaxValue;

    private static bool HasBaseSelectAppearance(Node el, ComputedStyle style) =>
        el.Namespace == ElementNamespace.Html && el.LocalName == "select" && style.GetPropertyValue("appearance") is "base-select" or "base";

    public static bool IsSelect(Node el) => el.IsElement && el.Namespace == ElementNamespace.Html && el.LocalName == "select";

    // The select an option belongs to, and that select's style. A copy in selectedcontent is not an option of it.
    private static (Node Select, ComputedStyle? Style) SelectOfOption(Node el, ComputedStyle? parent)
    {
        ComputedStyle? style = parent;
        Node n = el.Parent;
        for (int i = 0; i < 64 && style is not null && !n.IsNull && n.IsElement && n.Namespace == ElementNamespace.Html; i++, n = n.Parent, style = style.Parent)
        {
            if (n.LocalName == "selectedcontent")
            {
                break;
            }

            if (n.LocalName == "select")
            {
                return (n, style);
            }
        }

        return default;
    }

    // HTML, "a select's contents are being rendered with base appearance": a list box with it, or a drop-down whose picker has it too.
    private bool IsBaseSelectOption(Node el, ComputedStyle? parent, SelectorMatchOptions? options)
    {
        if (el.Namespace != ElementNamespace.Html || el.LocalName != "option")
        {
            return false;
        }

        (Node select, ComputedStyle? style) = SelectOfOption(el, parent);
        if (style is null || !HasBaseSelectAppearance(select, style))
        {
            return false;
        }

        return IsListBox(select)
            || CascadePseudo(select, "picker", style, options, false, null, false, false, -1, out _, out _)?.GetPropertyValue("appearance") is "base-select" or "base";
    }

    // The ::picker(select) style the element inherits from: it is a child of a drop-down select other than its button, and the select's
    // contents are rendered with base appearance.
    private ComputedStyle? PickerHolding(Node el, ComputedStyle parent, SelectorMatchOptions options)
    {
        Node select = el.Parent;
        if (select.IsNull || !select.IsElement || !HasBaseSelectAppearance(select, parent) || IsListBox(select) || IsButtonOfSelect(el))
        {
            return null;
        }

        ComputedStyle? picker = CascadePseudo(select, "picker", parent, options, false, null, false, false, -1, out _, out _);
        return picker?.GetPropertyValue("appearance") is "base-select" or "base" ? picker : null;
    }

    private static bool IsButtonOfSelect(Node el)
    {
        if (el.Namespace != ElementNamespace.Html || el.LocalName != "button")
        {
            return false;
        }

        for (Node before = el.PreviousSibling; !before.IsNull; before = before.PreviousSibling)
        {
            if (before.IsElement)
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsListBox(Node select)
    {
        int size = select.GetAttribute("size") is { } text && int.TryParse(text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int rows) ? rows : 0;
        return size > 1 || (select.HasAttribute("multiple") && size != 1);
    }

    private void AddBaseOptionRules(Node el, SelectorMatchOptions? options, List<(StyleRule Rule, long Specificity)> sources)
    {
        Add(BaseOption, 0);
        // The user-agent rule for hidden stands.
        if (!el.HasAttribute("hidden"))
        {
            Add("display: flex", 0);
        }

        if (ElementState.IsDisabled(el, options?.State?.FormState))
        {
            // A disabled select has halved the colour for all that is in it.
            Node select = el.Parent;
            while (!select.IsNull && select.IsElement && select.LocalName != "select")
            {
                select = select.Parent;
            }

            // A list box inherits the select's halved color. The picker of a drop-down has a color of its own, which is halved here.
            Add(ElementState.IsDisabled(select, options?.State?.FormState) && IsListBox(select) ? "color: inherit" : "color: color-mix(currentcolor 50%, transparent)", 1);
        }
        else if (options?.State is { } state && (Holds(el, state.Active) || Holds(el, state.Hover)))
        {
            Add(Holds(el, state.Active) ? BaseSelectActive : BaseSelectHover, 1);
        }

        void Add(string declarations, int above) => sources.Add((InlineRule(declarations, DeclarationKind.Sheet)!, BaseSelectSpecificity + above));
    }

    private void AddBaseSelectRules(Node el, SelectorMatchOptions? options, List<(StyleRule Rule, long Specificity)> sources)
    {
        if (el.LocalName == "option")
        {
            AddBaseOptionRules(el, options, sources);
            return;
        }

        bool listBox = IsListBox(el);
        sources.Add((InlineRule(listBox ? BaseSelectListBox : BaseSelectDropDown, DeclarationKind.Sheet)!, BaseSelectSpecificity));
        if (ElementState.IsDisabled(el, options?.State?.FormState))
        {
            sources.Add((InlineRule(BaseSelectDisabled, DeclarationKind.Sheet)!, BaseSelectSpecificity + 1));
        }
        else if (options?.State is { } state && (Holds(el, state.Active) || Holds(el, state.Hover)))
        {
            sources.Add((InlineRule(Holds(el, state.Active) ? BaseSelectActive : BaseSelectHover, DeclarationKind.Sheet)!, BaseSelectSpecificity + 1));
        }
    }

    // The options of a select take their rules by what it computes to, and by what its picker does, which none of their own selectors
    // reads: a select matched or replaced has everything in it matched again, when it had or has the base appearance.
    public static bool RestylesContents(Node el, ComputedStyle? old, ComputedStyle fresh) =>
        HasBaseSelectAppearance(el, fresh) || (old is not null && HasBaseSelectAppearance(el, old));

    // Whether the node is the element or inside it, as :hover and :active count it.
    private static bool Holds(Node el, Node inner)
    {
        // Pointing into the picker of an open select does not point at the select.
        for (Node n = inner; !n.IsNull && !IsShownInPicker(n, el); n = n.Parent)
        {
            if (n.Index == el.Index && n.Equals(el))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsShownInPicker(Node n, Node select) =>
        n.IsElement && n.Parent.Equals(select) && n.LocalName != "button";
}

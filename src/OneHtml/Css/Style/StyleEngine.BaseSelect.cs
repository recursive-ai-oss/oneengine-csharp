using System.Collections.Generic;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Selectors;

namespace RecursiveAI.OneHtml.Css;

// The user-agent declarations of a select with its base appearance (CSS Forms 1 appendix A; HTML rendering of the select element). Which rules
// apply depends on the select's own computed appearance, which no selector can ask, so the select is cascaded and then, when it computes to
// base-select, cascaded again with these among the user-agent rules. Its descendants then inherit its font and colour from the page.
internal sealed partial class StyleEngine
{
    private const string BaseSelectCommon =
        "font: inherit; color: inherit; background-color: transparent; border: 1px solid currentcolor; border-radius: 0; box-sizing: border-box; user-select: none; "
        + "letter-spacing: inherit; word-spacing: inherit; line-height: inherit; text-transform: inherit; text-indent: inherit; text-shadow: inherit; "
        + "text-align: inherit; white-space: normal; cursor: default";

    private const string BaseSelectDropDown = BaseSelectCommon
        + "; border-radius: 0.5em; padding: 0.25em 0.5em; display: inline-flex; gap: 0.5em; align-content: center; align-items: normal; "
        + "min-inline-size: calc-size(auto, max(size, 24px)); min-block-size: calc-size(auto, max(size, 24px, 1lh))";

    private const string BaseSelectListBox = BaseSelectCommon + "; padding: 0; display: inline-block; overflow: auto";

    private const string BaseSelectDisabled = "color: color-mix(currentcolor 50%, transparent); opacity: 1";

    // Above every selector, and below any author rule by origin.
    private const long BaseSelectSpecificity = long.MaxValue / 2;

    // A renderer adds the default look of its native select as a user sheet, which these declarations replace as they replace the user-agent
    // sheet: they are ranked with the user's normal declarations, above any layer of them. Their origin still reads as the user agent's.
    private static long AboveUserSheets(long key) => key | (1L << Cand.TierShift) | uint.MaxValue;

    private static bool HasBaseSelectAppearance(Node el, ComputedStyle style) =>
        el.Namespace == ElementNamespace.Html && el.LocalName == "select" && style.GetPropertyValue("appearance") is "base-select" or "base";

    private void AddBaseSelectRules(Node el, SelectorMatchOptions? options, List<(StyleRule Rule, long Specificity)> sources)
    {
        bool listBox = el.HasAttribute("multiple")
            || (el.GetAttribute("size") is { } size && int.TryParse(size, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int rows) && rows > 1);
        sources.Add((InlineRule(listBox ? BaseSelectListBox : BaseSelectDropDown, DeclarationKind.Sheet)!, BaseSelectSpecificity));
        if (ElementState.IsDisabled(el, options?.State?.FormState))
        {
            sources.Add((InlineRule(BaseSelectDisabled, DeclarationKind.Sheet)!, BaseSelectSpecificity + 1));
        }
    }
}

using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Selectors;

namespace RecursiveAI.OneHtml.Css;

// CSS Box Alignment 3 section 6.1: justify-items `legacy`, the initial value, computes to the parent's value when that has the keyword beside
// left, right or center. A parent's value that is not inherited cannot be asked of a declaration, so such an element is cascaded again with it.
internal sealed partial class StyleEngine
{
    private static readonly int s_justifyItems = PropertyTable.IdOf("justify-items");

    // The value descendants take, or null.
    private static string? LegacyJustification(ComputedStyle? style) =>
        style?.GetPropertyValue(s_justifyItems) is { } value && value.StartsWith("legacy ", System.StringComparison.Ordinal) ? value : null;

    // What the element computes to when its declarations are not it, or null: the parent's value for a bare `legacy`, and `legacy` first
    // where the side was written first.
    private static string? LegacyJustificationInstead(ComputedStyle? parent, ComputedStyle style)
    {
        string own = style.GetPropertyValue(s_justifyItems);
        return own == "legacy" ? LegacyJustification(parent)
            : own.EndsWith(" legacy", System.StringComparison.Ordinal) ? "legacy " + own[..^7]
            : null;
    }

    /// <summary>
    /// Whether a style made for the element's winning declarations under another parent may be wrong: <c>justify-items</c> was or is to be
    /// taken from the parent.
    /// </summary>
    public static bool TakesFromParentByLegacy(ComputedStyle old, ComputedStyle parent) =>
        LegacyJustification(old) is not null || LegacyJustification(parent) is not null;
}

using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Css;

namespace OneRender.Animation;

// The keyframes of the user agent style sheet of CSS View Transitions 1 section 5, which any animation may name.
internal static class ViewTransitionKeyframes
{
    public const string UserAgent = "@keyframes -ua-view-transition-fade-out { to { opacity: 0 } }"
        + "@keyframes -ua-view-transition-fade-in { from { opacity: 0 } }"
        + "@keyframes -ua-mix-blend-mode-plus-lighter { from { mix-blend-mode: plus-lighter } to { mix-blend-mode: plus-lighter } }";

    private static DocumentStyles? s_sheet;

    // The page's own rules of the same name win; only names no sheet of the page defines are looked up here.
    public static IReadOnlyList<ResolvedKeyframes?> Fill(ComputedStyle style, IReadOnlyList<ResolvedKeyframes?> found)
    {
        ResolvedKeyframes?[]? filled = null;
        string[]? names = null;
        for (int i = 0; i < found.Count; i++)
        {
            if (found[i] is not null)
            {
                continue;
            }

            names ??= style.GetPropertyValue("animation-name").Split(',', StringSplitOptions.TrimEntries);
            if (i < names.Length && names[i].StartsWith("-ua-", StringComparison.Ordinal))
            {
                s_sheet ??= DocumentStyles.Create(Document.Parse("<style>" + UserAgent + "</style>"));
                if (s_sheet.ResolveKeyframes(style, names[i], i) is { } resolved)
                {
                    filled ??= [.. found];
                    filled[i] = resolved;
                }
            }
        }

        return filled ?? found;
    }
}

using System;

namespace RecursiveAI.OneHtml.Css;

// Most reads of a computed value find a keyword, or the initial value, of a property whose value is written as it was cascaded. Writing it out
// the long way gives the same text after looking at the property's name several times over, so those reads are answered first.
public sealed partial class ComputedStyle
{
    private static readonly System.Buffers.SearchValues<char> Uppercase = System.Buffers.SearchValues.Create("ABCDEFGHIJKLMNOPQRSTUVWXYZ");
    private static readonly System.Buffers.SearchValues<char> Lowercase = System.Buffers.SearchValues.Create("abcdefghijklmnopqrstuvwxyz");

    // Properties whose computed text may differ from the cascaded text. Every name ComputeValue or WriteComputedValue treats by itself has to be
    // here; a test compares the two ways for every property.
    private static readonly bool[] Rewritten = BuildRewritten();

    // The computed text of the initial value of the other properties, where it is not a keyword: it depends on nothing of the element.
    private static readonly string?[] InitialTexts = new string?[PropertyIds.Count];

    // Written out in their grammar's order, which leaves a single lowercase word as it is: only that is answered here.
    private static readonly int ContainerType = PropertyIds.Get("container-type");
    private static readonly int PositionTryFallbacks = PropertyIds.Get("position-try-fallbacks");

    private static bool[] BuildRewritten()
    {
        var rewritten = new bool[PropertyIds.Count];
        for (int id = 0; id < rewritten.Length; id++)
        {
            string name = PropertyIds.Info[id].Name;

            // Animation and transition lists are written canonically (`auto` as `0s`, `step-start` as `steps(1, start)`).
            rewritten[id] = PropertyIds.Info[id].IsShorthand || HoldsColors(name)
                || name.StartsWith("animation-", StringComparison.Ordinal) || name.StartsWith("transition-", StringComparison.Ordinal);
        }

        foreach (string name in new[]
        {
            "tab-size", "letter-spacing", "text-justify", "text-orientation", "writing-mode", "text-fit", "text-underline-offset",
            "text-decoration-thickness", "text-emphasis-style", "hyphenate-limit-chars", "text-box-edge",
            "color", "background-color", "outline-color", "font-size", "font-weight", "font-style", "font-family", "display", "-webkit-box-orient",
            "visibility", "opacity", "zoom", "position", "top", "right", "bottom", "left", "overflow-x", "overflow-y", "overflow", "position-visibility",
            "outline-style", "outline-width", "outline-offset", "border-top-width", "border-right-width", "border-bottom-width", "border-left-width",
            "border-top-color", "border-right-color", "border-bottom-color", "border-left-color", "column-rule-color", "text-decoration-color",
            "contain", "margin-trim", "contain-intrinsic-width", "contain-intrinsic-height", "contain-intrinsic-block-size", "contain-intrinsic-inline-size",
            "text-emphasis-color", "-webkit-text-fill-color", "-webkit-text-stroke-color", "caret-color", "accent-color", "fill", "stroke", "flood-color",
            "stop-color", "lighting-color", "scrollbar-color", "column-rule-width", "line-height", "-webkit-border-horizontal-spacing",
            "-webkit-border-vertical-spacing", "font-stretch", "font-width", "column-width", "column-height", "column-count", "background-repeat",
            "background-attachment", "background-origin", "background-clip", "background-size", "background-position-x", "background-position-y",
            "shape-image-threshold", "corner-top-left-shape", "corner-top-right-shape", "corner-bottom-right-shape", "corner-bottom-left-shape",
            "speak", "grid-lanes-direction", "grid-lanes-pack", "clip", "fit-tolerance", "flow-tolerance", "vertical-align", "word-spacing",
            "box-shadow", "text-shadow", "dynamic-range-limit", "aspect-ratio", "text-decoration-line", "row-rule-width",
            "column-rule-inset-cap-start", "column-rule-inset-cap-end", "column-rule-inset-junction-start", "column-rule-inset-junction-end",
            "row-rule-inset-cap-start", "row-rule-inset-cap-end", "row-rule-inset-junction-start", "row-rule-inset-junction-end", "math-depth", "scroll-marker-group",

            // Written out from their longhands although the table does not file them as shorthands.
            "border-spacing", "background-position", "container", "columns",
        })
        {
            int id = PropertyIds.Get(name);
            if (id >= 0)
            {
                rewritten[id] = true;
            }
        }

        return rewritten;
    }

    // The computed text when nothing is to be done to the cascaded one, or null.
    private string? Unchanged(int id, bool concreteColors)
    {
        int physical = LogicalMap.Physical(id, Mode) is var p and >= 0 ? p : id;
        if (Rewritten[id] || Rewritten[physical])
        {
            return null;
        }

        StyleValue value = Get(physical);
        string text = value.Text;
        bool letters = false, other = false;
        foreach (char c in text)
        {
            if (char.IsAsciiLetter(c))
            {
                letters = true;
            }
            else if (c is not ('-' or ' '))
            {
                other = true;
                break;
            }
        }

        if (letters && !other)
        {
            if ((physical == ContainerType || physical == PositionTryFallbacks) && (text.Contains(' ') || text.AsSpan().ContainsAny(Uppercase)))
            {
                return null;
            }

            return text;
        }

        // An initial value with no letter in it has no unit and no function: nothing in it is relative to anything.
        if (!concreteColors || !ReferenceEquals(value, InitialOf(physical)) || text.AsSpan().ContainsAny(Lowercase))
        {
            return null;
        }

        return InitialTexts[physical] ??= WriteComputedValue(physical, PropertyIds.Info[physical].Name, concreteColors);
    }
}

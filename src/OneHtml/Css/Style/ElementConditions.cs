using System;
using RecursiveAI.OneHtml.Dom;

namespace RecursiveAI.OneHtml.Css;

/// <summary>
/// The element whose style is being computed on this thread, for the conditions of <c>if()</c>: they read its media features, its registered
/// custom properties, the lengths of its font and what its parent holds.
/// </summary>
internal static class ElementConditions
{
    internal readonly record struct Element(StyleEngine Engine, ComputedStyle? Parent, int[] Ids, StyleValue[] Values);

    [ThreadStatic]
    private static Element t_current;

    public static Element Current => t_current;

    // supports() in an element of a quirks-mode document reads lengths without units, as the document does.
    public static SupportsOptions? Supports => t_current.Engine is { Doc.Mode: QuirksMode.Quirks } ? new SupportsOptions { Quirks = true } : null;

    // The media features, noted as read: a change of them then computes every style again.
    public static MediaFeatures ReadMedia()
    {
        if (t_current.Engine is not { } engine)
        {
            return MediaFeatures.Default;
        }

        engine.ConditionsReadMedia = true;
        return engine.Context.Media;
    }

    public static Element Enter(StyleEngine engine, ComputedStyle? parent, int[] ids, StyleValue[] values)
    {
        Element previous = t_current;
        t_current = new Element(engine, parent, ids, values);
        return previous;
    }

    public static void Leave(Element previous) => t_current = previous;
}

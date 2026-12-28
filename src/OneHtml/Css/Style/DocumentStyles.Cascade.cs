using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Selectors;

namespace RecursiveAI.OneHtml.Css;

public sealed partial class DocumentStyles
{
    // The styles of a document with the rules gathered from it, taking over what has not changed from the earlier ones.
    internal static DocumentStyles Gathered(Document document, StyleContext context, StyleSourceOptions options, DocumentStyles? earlier)
    {
        var gatherer = new RuleGatherer(document, context, options, default);
        if (earlier is not null)
        {
            gatherer.Follow(earlier._engine.Db, earlier._engine.FrameOf(earlier._doc)?.RootOfKey);
        }

        RuleDatabase db = gatherer.Build();
        return new DocumentStyles(document, context, options, new StyleEngine(document, context, db, options, earlier?._engine), null);
    }

    // No styles yet, over another state of the tree under the same rules: what the engine shares between elements stays.
    internal DocumentStyles Over(Document document, StyleContext context) => new(document, context, _options, _engine, null);

    internal void SetCustomElementProbe(ICustomElementProbe probe) => _match.Custom = probe;

    // The element's style, as the object it had before when nothing about it changed: its descendants' styles are then shared.
    internal ComputedStyle Keep(int element, ComputedStyle? earlier)
    {
        ComputedStyle style = StyleOf(element);
        if (earlier is null || !style.IsBuiltAs(earlier))
        {
            return style;
        }

        _styles![element] = earlier;
        return earlier;
    }
}

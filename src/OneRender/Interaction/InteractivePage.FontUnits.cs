using OneRender.Style;
using OneRender.Tree;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;

namespace OneRender.Interaction;

/// <summary>
/// The sizes of the font-relative units that depend on font metrics, for one element (CSS Values 4 section 6.1), in unzoomed CSS px.
/// </summary>
/// <param name="XHeight">1ex: the x-height of the element's font.</param>
/// <param name="CapHeight">1cap: its capital height.</param>
/// <param name="ZeroAdvance">1ch: the advance of its zero.</param>
/// <param name="IdeographicAdvance">1ic: the advance of its water ideograph.</param>
/// <param name="LineHeight">1lh: its used line height.</param>
/// <param name="RootLineHeight">1rlh: the root element's used line height.</param>
public readonly record struct FontUnitSizes(double XHeight, double CapHeight, double ZeroAdvance, double IdeographicAdvance, double LineHeight, double RootLineHeight);

public sealed partial class InteractivePage
{
    /// <summary>
    /// Measures the font-relative units of an element, including one that has no box of its own such as the content of an inline
    /// <c>svg</c>, whose lengths script reads (SVG 2 section 4, <c>SVGLength</c>). Pending edits are shown first.
    /// </summary>
    /// <param name="element">An element of the document.</param>
    /// <param name="sizes">The sizes; all zero when the method returns false.</param>
    /// <returns>False for a node that is not an attached element.</returns>
    public bool TryGetFontUnits(MutableNode element, out FontUnitSizes sizes) => TryGetFontUnits(NodeOf(element), out sizes);

    /// <inheritdoc cref="TryGetFontUnits(MutableNode, out FontUnitSizes)"/>
    public bool TryGetFontUnits(Node element, out FontUnitSizes sizes)
    {
        sizes = default;
        FlushPending();
        if (element.IsNull || !ReferenceEquals(element.Document, _page.Document) || element.Kind != NodeKind.Element)
        {
            return false;
        }

        StyleSource styles = _live is not null ? new StyleSource(_live) : new StyleSource(_view);
        ComputedStyle style = styles.GetStyle(element);
        StyledTree tree = _page.Styled;
        StyledNode own = tree.FindBySource(element.Index);
        ComputedValues values = own.IsNull ? BoxlessValues(element) : own.Values;

        double size = style.FontSizePx;
        ComputeEnvironment units = tree.Styles.FontUnitsOf(in values);
        double line = values.LineHeight.Kind is LengthKind.Number or LengthKind.Px or LengthKind.Percent or LengthKind.Calc && own.IsNull
            ? style.LineHeightPx
            : units.RootLineHeight;
        sizes = new FontUnitSizes(units.RootExRatio * size, units.RootCapRatio * size, units.RootChRatio * size, units.RootIcRatio * size, line, tree.Styles.RootEnvironment.RootLineHeight);
        return true;
    }

    // Kept: a host asks for elements without a box (a hidden frame) at every step, and the source holds arrays for every property.
    private OneHtmlSource? _boxlessSource;

    // The computed values of an element that has no box, computed on the nearest ancestor that has a style.
    private ComputedValues BoxlessValues(Node element)
    {
        StyleSource styles = _live is not null ? new StyleSource(_live) : new StyleSource(_view);
        StyledTree tree = _page.Styled;
        StyledNode above = default;
        for (Node n = element.Parent; above.IsNull && !n.IsNull && n.Kind == NodeKind.Element; n = n.Parent)
        {
            above = tree.FindBySource(n.Index);
        }

        OneHtmlSource declarations = _boxlessSource ??= new OneHtmlSource();
        declarations.Reset(styles.GetStyle(element));
        return tree.Styles.ComputeDetached(declarations, above.IsNull ? default : tree.StyleOf(above.Index), !above.IsNull);
    }
}

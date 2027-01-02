using System.Runtime.CompilerServices;
using OneRender.Style;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Css;

namespace OneRender.Tree;

public sealed partial class HtmlFrontEnd
{
    // HTML Standard 4.16.3 and Selectors 4 section 8.3: a visited link paints only the color-type properties of its :visited rules, and a
    // descendant of one inherits them. The second cascade (DocumentStyles.GetVisitedStyle) is read for those properties alone, alpha stays the
    // unvisited style's, and the element keeps its unvisited style: the visited colors go beside it (see VisitedPaint).
    // CSS Color Adjust 1 section 3.1: under forced colors a link is LinkText (VisitedText when visited) whatever the author's color says.
    /// <summary>The host's visited-link function, from the style context the page was built under; null when no link is visited.</summary>
    internal Func<Node, bool>? VisitedLinks { get; init; }

    // The visited colors of the element being styled, and those its parent paints with.
    private VisitedPaint? _visitedPaint;
    private StyleId _visitedParent;
    // Whether the svg markup last written differs in its visited colors from the time before.
    private bool _visitedMarkupChanged;

    private StyleId ApplyLinkColors(LayoutNode element, StyleId style, StyleId parentStyle)
    {
        _visitedPaint = null;
        if (_current.IsNull || element.Namespace != ElementNamespace.Html)
        {
            return style;
        }

        StyleTable table = _tree.Styles;
        Func<Node, bool>? visitedLinks = VisitedLinks;
        bool visited = visitedLinks is not null && InVisitedLink(element, visitedLinks);
        bool link = IsLinkElement(element);
        bool forced = table.ForcedColors && link;
        if (!visited && !forced)
        {
            return style;
        }

        return LinkStyle(element, style, parentStyle, visited, link);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private StyleId LinkStyle(LayoutNode element, StyleId style, StyleId parentStyle, bool visited, bool link)
    {
        StyleTable table = _tree.Styles;
        bool forced = table.ForcedColors && link;
        ComputedValues v = table[style];
        bool dark = v.DarkScheme;
        SystemColorPalette? palette = table.SystemColors;
        bool auto = forced && (ForcedColorAdjustKind)v.Ext.ForcedColorAdjust == ForcedColorAdjustKind.Auto;
        // A system color the author wrote for the link's own color stays (CSS Color Adjust 1 section 3.1); everything else, a reset such as
        // `color: inherit` included, is the link color. The cascade says which it was, so no color is guessed from its value.
        bool own = auto && AuthorSystemColor(element);
        auto &= !own;
        if (auto)
        {
            SystemColors.TryResolve("LinkText", dark, palette, out ColorValue c);
            v.Color = c;
        }

        style = table.Derive(style, in v);
        if (!visited)
        {
            return style;
        }

        // The visited style is read from an immutable view; one serves every link from here on.
        _current = _current.ToSnapshot();
        ComputedStyle cascaded = _current.GetVisitedStyle(element);
        StyleId above = _visitedParent.IsNone ? parentStyle : _visitedParent;
        StyleId vid = Resolve(cascaded, above, !above.IsNone, above.IsNone);
        ref readonly ComputedValues w = ref table[vid];
        int declared = above.IsNone ? (1 << VisitedColors.Count) - 1 : VisitedColors.Differences(in w, in table[above]);
        int important = 0;
        for (int i = 0; i < VisitedColors.Count; i++)
        {
            if (cascaded.GetSource(VisitedColors.Names[i]) is { IsImportant: true })
            {
                important |= 1 << i;
            }
        }

        v.Color = Unveil(v.Color, w.Color);
        v.BackgroundColor = Unveil(v.BackgroundColor, w.BackgroundColor);
        v.BorderTopColor = Unveil(v.BorderTopColor, w.BorderTopColor);
        v.BorderRightColor = Unveil(v.BorderRightColor, w.BorderRightColor);
        v.BorderBottomColor = Unveil(v.BorderBottomColor, w.BorderBottomColor);
        v.BorderLeftColor = Unveil(v.BorderLeftColor, w.BorderLeftColor);
        v.OutlineColor = Unveil(v.OutlineColor, w.OutlineColor);
        v.ColumnRules = v.ColumnRules.WithColors(Unveil(v.ColumnRules.Colors, w.ColumnRules.Colors));
        v.RowRules = v.RowRules.WithColors(Unveil(v.RowRules.Colors, w.RowRules.Colors));
        v.TextDecorationColor = Unveil(v.TextDecorationColor, w.TextDecorationColor);
        v.CaretColor = Unveil(v.CaretColor, w.CaretColor);
        v.Ext.EmphasisColor = Unveil(v.Ext.EmphasisColor, w.Ext.EmphasisColor);
        if (auto && link)
        {
            SystemColors.TryResolve("VisitedText", dark, palette, out ColorValue c);
            v.Color = c;
            declared |= 1;
        }

        _visitedPaint = new VisitedPaint(style, table.Derive(style, in v), declared, important);
        return style;
    }

    // What the nearest element above paints with, which a visited cascade inherits from.
    private StyleId VisitedAbove(int node)
    {
        if (!_tree.HasVisitedPaint)
        {
            return default;
        }

        for (; node >= 0; node = _tree.ParentOf(node))
        {
            if (_tree.TryGetVisitedPaint(node, out VisitedPaint paint))
            {
                return paint.Visited;
            }
        }

        return default;
    }

    // The visited color with the unvisited alpha, so a :visited rule cannot tell the page which pixels are translucent (Selectors 4 section 8.3).
    private static ColorValue Unveil(ColorValue unvisited, ColorValue visited) =>
        visited.IsCurrentColor || unvisited.IsCurrentColor || visited.IsFunctionOfCurrentColor || unvisited.IsFunctionOfCurrentColor
            ? (visited.IsCurrentColor ? unvisited : visited) : new ColorValue(visited.R, visited.G, visited.B, unvisited.A);

    private static RuleList<ColorValue> Unveil(RuleList<ColorValue> unvisited, RuleList<ColorValue> visited)
    {
        ColorValue Pair(ColorValue[] mine, int i, ColorValue theirs) => mine.Length == 0 ? theirs : Unveil(mine[i % mine.Length], theirs);
        ColorValue[] Each(ColorValue[] mine, ColorValue[] theirs)
        {
            var result = new ColorValue[theirs.Length];
            for (int i = 0; i < result.Length; i++)
            {
                result[i] = Pair(mine, i, theirs[i]);
            }

            return result;
        }

        return new(Each(unvisited.Lead, visited.Lead), Each(unvisited.Auto, visited.Auto), Each(unvisited.Trail, visited.Trail), visited.Runs);
    }

    // The visited cascade for the shapes of an inline svg inside a visited link, for fill and stroke; null when no link around it is visited.
    private Func<Node, ComputedStyle?>? VisitedSvgStyles(LayoutNode svg, StyleSource styles) =>
        VisitedLinks is { } visited && !styles.IsNull && InVisitedLink(svg, visited) ? n => styles.GetVisitedStyle(n) : null;

    private bool AuthorSystemColor(LayoutNode element)
    {
        SpecifiedValue color = _current.GetStyle(element).GetSpecified("color");
        return color.Kind == SpecifiedKind.SystemColor && color.Origin != StyleOrigin.UserAgent;
    }

    private static bool IsLinkElement(LayoutNode element) =>
        (element.LocalName.Equals("a", StringComparison.Ordinal) || element.LocalName.Equals("area", StringComparison.Ordinal)) && element.HasAttribute("href");

    private static bool InVisitedLink(LayoutNode element, Func<Node, bool> visitedLinks)
    {
        for (LayoutNode n = element; n.IsElement; n = n.Parent)
        {
            if (IsLinkElement(n) && visitedLinks(n))
            {
                return true;
            }
        }

        return false;
    }
}

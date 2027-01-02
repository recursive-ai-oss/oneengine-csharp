using System.Runtime.CompilerServices;
using OneRender.Style;

namespace OneRender.Tree;

// Selectors 4 section 8.3: what a visited link looks like is never something the page can ask about. The styled tree therefore holds the
// unvisited style of every element, and layout, queries, animations and transitions work from it. The :visited colors are kept beside it
// and put on the boxes only while they are painted.

/// <summary>The <c>:visited</c> colors of one element in a visited link.</summary>
/// <param name="Unvisited">The element's style as cascaded, before any animation.</param>
/// <param name="Visited">That style with the visited colors.</param>
/// <param name="Own">The colors the element's visited cascade does not simply take from its parent.</param>
/// <param name="Important">The colors an important <c>:visited</c> declaration holds against animations.</param>
internal readonly record struct VisitedPaint(StyleId Unvisited, StyleId Visited, int Own, int Important);

/// <summary>Tells which colors of an element a keyframe or script animation drives.</summary>
internal interface IColorAnimations
{
    /// <summary>A set of <see cref="VisitedColors"/> bits; transitions do not count.</summary>
    int AnimatedColors(StyledTree tree, int node);
}

/// <summary>The properties a <c>:visited</c> rule may paint, by index.</summary>
internal static class VisitedColors
{
    internal const int Plain = 10;
    internal const int Count = 12;

    // color, caret-color and text-emphasis-color: the ones that inherit.
    internal const int Inherited = 1 | (1 << 8) | (1 << 9);

    internal static readonly string[] Names =
    [
        "color", "background-color", "border-top-color", "border-right-color", "border-bottom-color", "border-left-color", "outline-color",
        "text-decoration-color", "caret-color", "text-emphasis-color", "column-rule-color", "row-rule-color",
    ];

    internal static ColorValue Get(in ComputedValues v, int i) => i switch
    {
        0 => v.Color,
        1 => v.BackgroundColor,
        2 => v.BorderTopColor,
        3 => v.BorderRightColor,
        4 => v.BorderBottomColor,
        5 => v.BorderLeftColor,
        6 => v.OutlineColor,
        7 => v.TextDecorationColor,
        8 => v.CaretColor,
        _ => v.Ext.EmphasisColor,
    };

    internal static void Set(ref ComputedValues v, int i, ColorValue c)
    {
        switch (i)
        {
            case 0: v.Color = c; break;
            case 1: v.BackgroundColor = c; break;
            case 2: v.BorderTopColor = c; break;
            case 3: v.BorderRightColor = c; break;
            case 4: v.BorderBottomColor = c; break;
            case 5: v.BorderLeftColor = c; break;
            case 6: v.OutlineColor = c; break;
            case 7: v.TextDecorationColor = c; break;
            case 8: v.CaretColor = c; break;
            default: v.Ext.EmphasisColor = c; break;
        }
    }

    internal static RuleList<ColorValue> Rules(in ComputedValues v, int i) => i == Plain ? v.ColumnRules.Colors : v.RowRules.Colors;

    internal static bool Same(RuleList<ColorValue> a, RuleList<ColorValue> b) =>
        ReferenceEquals(a, b) || (a.Lead.AsSpan().SequenceEqual(b.Lead) && a.Auto.AsSpan().SequenceEqual(b.Auto) && a.Trail.AsSpan().SequenceEqual(b.Trail));

    /// <summary>The bits of the colors in which two styles differ.</summary>
    internal static int Differences(in ComputedValues a, in ComputedValues b)
    {
        int bits = 0;
        for (int i = 0; i < Count; i++)
        {
            if (i < Plain ? !Get(in a, i).Equals(Get(in b, i)) : !Same(Rules(in a, i), Rules(in b, i)))
            {
                bits |= 1 << i;
            }
        }

        return bits;
    }
}

public sealed partial class StyledTree
{
    private Dictionary<int, VisitedPaint>? _visited;

    internal bool HasVisitedPaint => _visited is { Count: > 0 };

    // The markup of an inline svg says its colors, so one in a visited link is written twice: the tree's own markup is the unvisited one,
    // and what differs with visited colors waits here for painting. Whole drawings and first pieces by node, later pieces by source index.
    private readonly Dictionary<int, string> _visitedDrawing = [], _visitedPiece = [], _visitedTail = [];

    // A drawing whose visited colors alone changed is painted again and is not a change of its node: a visited and an unvisited link must
    // give layout the same work.
    private readonly List<int> _visitedRepaints = [];

    internal List<int> VisitedRepaints => _visitedRepaints;

    internal void SetVisitedDrawing(int node, string? markup) => Note(node, Put(_visitedDrawing, node, markup));

    internal void SetVisitedPiece(int node, string? markup) => Note(node, Put(_visitedPiece, node, markup));

    internal void SetVisitedTail(int svg, int sourceIndex, string? markup) => Note(svg, Put(_visitedTail, sourceIndex, markup));

    // The later pieces of a drawing are painted by the boxes of its foreignObjects, which are nodes under the svg.
    private void Note(int svg, bool changed)
    {
        if (!changed)
        {
            return;
        }

        _visitedRepaints.Add(svg);
        for (int c = FirstChildOf(svg); c >= 0; c = NextSiblingOf(c))
        {
            _visitedRepaints.Add(c);
        }
    }

    internal string? VisitedDrawingOf(int node) => _visitedDrawing.GetValueOrDefault(node);

    internal string? VisitedPieceOf(int node) => _visitedPiece.GetValueOrDefault(node);

    internal string? VisitedTailOf(int sourceIndex) => _visitedTail.GetValueOrDefault(sourceIndex);

    private static bool Put(Dictionary<int, string> map, int key, string? markup)
    {
        if (markup is null)
        {
            return map.Remove(key);
        }

        if (map.TryGetValue(key, out string? was) && SvgPercentTransforms.Same(was, markup))
        {
            return false;
        }

        map[key] = markup;
        return true;
    }

    private void ClearVisitedMarkup()
    {
        _visitedDrawing.Clear();
        _visitedPiece.Clear();
        _visitedTail.Clear();
        _visitedRepaints.Clear();
    }

    /// <summary>The animations of the page, which painting asks about.</summary>
    internal IColorAnimations? ColorAnimations { get; set; }

    internal bool TryGetVisitedPaint(int i, out VisitedPaint paint)
    {
        paint = default;
        return _visited is not null && _visited.TryGetValue(i, out paint);
    }

    /// <summary>Records or drops an element's visited colors; true when that changed anything.</summary>
    internal bool SetVisitedPaint(int i, VisitedPaint? paint)
    {
        if (paint is not { } p)
        {
            return _visited?.Remove(i) == true;
        }

        if (TryGetVisitedPaint(i, out VisitedPaint was) && was == p)
        {
            return false;
        }

        (_visited ??= [])[i] = p;
        return true;
    }

    // A change of the visited colors alone leaves every style as it was, and the boxes of the element and of what is under it, which take
    // colors from it, still have to be painted again.
    internal void NoteRepaint(int root)
    {
        ReplaceStyleRecorded(root, StyleOf(root));
        for (int c = FirstChildOf(root); c >= 0;)
        {
            ReplaceStyleRecorded(c, StyleOf(c));
            int next = FirstChildOf(c);
            while (next < 0 && c != root)
            {
                next = NextSiblingOf(c);
                c = ParentOf(c);
            }

            c = next;
        }
    }

    private void MarkVisitedStyles(StyleTable table)
    {
        if (_visited is null)
        {
            return;
        }

        foreach (VisitedPaint p in _visited.Values)
        {
            table.Mark(p.Unvisited.Index);
            table.Mark(p.Visited.Index);
        }
    }
}

/// <summary>Takes the visited colors off the boxes again when disposed.</summary>
internal readonly struct VisitedPaintScope(BoxTree? boxes) : IDisposable
{
    public void Dispose() => boxes?.EndVisitedPaint();
}

public sealed partial class BoxTree
{
    [InlineArray(VisitedColors.Plain)]
    private struct ColorSet
    {
        private ColorValue _first;
    }

    // What an element in a visited link has now (the unvisited colors, animations included) and what it paints.
    private struct LinkColors
    {
        public ColorSet Now;
        public ColorSet Paint;
        public RuleList<ColorValue> ColumnNow, ColumnPaint, RowNow, RowPaint;
    }

    private int _visitedDepth;

    // What an svg box draws, which inside the visited scope is the markup with visited colors.
    internal string? DrawnMarkup(StyledNode node)
    {
        if (_visitedDepth > 0)
        {
            return node.PaintSource is { } piece ? Styled.VisitedPieceOf(node.Index) ?? piece : Styled.VisitedDrawingOf(node.Index) ?? node.ReplacedSource;
        }

        return node.PaintSource ?? node.ReplacedSource;
    }

    internal string? DrawnTail(StyledNode node) =>
        node.ForeignTail is { } tail ? (_visitedDepth > 0 ? Styled.VisitedTailOf(node.SourceIndex) ?? tail : tail) : null;
    private Dictionary<int, LinkColors>? _linkColors;
    private Dictionary<int, StyleId>? _paintRows;
    private List<(int Box, int Style)>? _swapped;
    private List<int>? _linkChain;

    /// <summary>
    /// Puts the visited colors on the boxes until the scope is disposed. Only painting may call this: nothing that answers a page may see
    /// a box inside the scope.
    /// </summary>
    internal VisitedPaintScope BeginVisitedPaint()
    {
        if (!Styled.HasVisitedPaint)
        {
            return default;
        }

        if (_visitedDepth++ == 0)
        {
            PutVisitedColors();
        }

        return new VisitedPaintScope(this);
    }

    internal void EndVisitedPaint()
    {
        if (--_visitedDepth > 0 || _swapped is null)
        {
            return;
        }

        foreach ((int box, int style) in _swapped)
        {
            _style[box] = style;
        }

        _swapped.Clear();
    }

    private void PutVisitedColors()
    {
        _linkColors ??= [];
        _linkColors.Clear();
        _paintRows ??= [];
        _swapped ??= [];
        StyleTable table = Styled.Styles;
        for (int box = 0; box < _count; box++)
        {
            int node = _node[box];
            if (node < 0 || node >= Styled.Count)
            {
                continue;
            }

            int link = VisitedAncestor(node);
            if (link < 0)
            {
                continue;
            }

            LinkColors colors = ColorsOf(link);
            ref readonly ComputedValues current = ref table[new StyleId(_style[box])];
            ComputedValues v = current;
            bool changed = false;
            // Text and pseudo-elements have no visited cascade of their own: they follow the element in what they inherit from it.
            int follows = node == link ? (1 << VisitedColors.Count) - 1 : VisitedColors.Inherited;
            for (int i = 0; i < VisitedColors.Plain; i++)
            {
                if ((follows & (1 << i)) != 0 && !colors.Now[i].Equals(colors.Paint[i]) && VisitedColors.Get(in current, i).Equals(colors.Now[i]))
                {
                    VisitedColors.Set(ref v, i, colors.Paint[i]);
                    changed = true;
                }
            }

            if (node == link)
            {
                if (!VisitedColors.Same(colors.ColumnNow, colors.ColumnPaint))
                {
                    v.ColumnRules = v.ColumnRules.WithColors(colors.ColumnPaint);
                    changed = true;
                }

                if (!VisitedColors.Same(colors.RowNow, colors.RowPaint))
                {
                    v.RowRules = v.RowRules.WithColors(colors.RowPaint);
                    changed = true;
                }
            }

            if (!changed)
            {
                continue;
            }

            // One row of its own per box, rewritten in place like an animated one, so the painter sees the same row from paint to paint.
            if (!_paintRows.TryGetValue(box, out StyleId row) || !table.IsPrivateRow(row))
            {
                if (!table.TryAllocatePrivate(in v, out row))
                {
                    continue;
                }

                _paintRows[box] = row;
            }

            table.MutableRow(row) = v;
            _swapped.Add((box, _style[box]));
            _style[box] = row.Index;
        }
    }

    private int VisitedAncestor(int node)
    {
        while (node >= 0 && !Styled.TryGetVisitedPaint(node, out _))
        {
            node = Styled.ParentOf(node);
        }

        return node;
    }

    // Selectors 4 section 8.3: the visited color with the alpha the unvisited one has now, mid-transition and through a color-mix() of
    // currentcolor too, so that which pixels are translucent does not depend on the history.
    private static ColorValue WithAlphaOf(ColorValue now, ColorValue visited, ColorValue current, ColorValue shown)
    {
        if (now.IsCurrentColor && visited.IsCurrentColor)
        {
            return visited;
        }

        ColorValue c = visited.Resolve(shown);
        return new ColorValue(c.R, c.G, c.B, now.Resolve(current).A);
    }

    private static RuleList<ColorValue> WithAlphaOf(RuleList<ColorValue> now, RuleList<ColorValue> visited, ColorValue current, ColorValue shown)
    {
        ColorValue[] Each(ColorValue[] mine, ColorValue[] theirs)
        {
            var result = new ColorValue[theirs.Length];
            for (int i = 0; i < result.Length; i++)
            {
                result[i] = mine.Length == 0 ? theirs[i] : WithAlphaOf(mine[i % mine.Length], theirs[i], current, shown);
            }

            return result;
        }

        return new(Each(now.Lead, visited.Lead), Each(now.Auto, visited.Auto), Each(now.Trail, visited.Trail), visited.Runs);
    }

    // The outer elements are worked out first, without recursion: a link may hold a tree of any depth.
    private LinkColors ColorsOf(int link)
    {
        if (_linkColors!.TryGetValue(link, out LinkColors known))
        {
            return known;
        }

        List<int> chain = _linkChain ??= [];
        chain.Clear();
        LinkColors outer = default;
        bool inside = false;
        for (int n = link; n >= 0; n = VisitedAncestor(Styled.ParentOf(n)))
        {
            if (_linkColors.TryGetValue(n, out outer))
            {
                inside = true;
                break;
            }

            chain.Add(n);
        }

        StyleTable table = Styled.Styles;
        for (int k = chain.Count - 1; k >= 0; k--)
        {
            int node = chain[k];
            Styled.TryGetVisitedPaint(node, out VisitedPaint paint);
            ref readonly ComputedValues now = ref table[Styled.StyleOf(node)];
            ref readonly ComputedValues still = ref table[paint.Unvisited];
            ref readonly ComputedValues visited = ref table[paint.Visited];
            int animated = Styled.ColorAnimations?.AnimatedColors(Styled, node) ?? 0;
            LinkColors c = default;
            for (int i = 0; i < VisitedColors.Count; i++)
            {
                int bit = 1 << i;
                bool takes = inside && (paint.Own & bit) == 0 && (animated & bit) == 0 && (VisitedColors.Inherited & bit) != 0;
                bool important = (paint.Important & bit) != 0;
                if (i < VisitedColors.Plain)
                {
                    ColorValue u = VisitedColors.Get(in now, i), u0 = VisitedColors.Get(in still, i), p0 = VisitedColors.Get(in visited, i);
                    c.Now[i] = u;
                    // A transition leaves the visited color where it is; an animation shows unless the visited rule is important.
                    // currentcolor is the element's own color (the color property has computed it away): the unvisited one gives the alpha,
                    // the painted one the rest.
                    ColorValue current = c.Now[0], shownColor = i == 0 ? c.Now[0] : c.Paint[0];
                    c.Paint[i] = takes && u.Equals(outer.Now[i]) ? outer.Paint[i]
                        : important ? WithAlphaOf(u, p0, current, shownColor)
                        : (animated & bit) != 0 && !u.Equals(u0) ? u
                        : !p0.Equals(u0) ? WithAlphaOf(u, p0, current, shownColor)
                        : u;
                    continue;
                }

                RuleList<ColorValue> r = VisitedColors.Rules(in now, i), r0 = VisitedColors.Rules(in still, i), q0 = VisitedColors.Rules(in visited, i);
                RuleList<ColorValue> shown = important || (!VisitedColors.Same(q0, r0) && ((animated & bit) == 0 || VisitedColors.Same(r, r0)))
                    ? WithAlphaOf(r, q0, c.Now[0], c.Paint[0])
                    : r;
                if (i == VisitedColors.Plain)
                {
                    (c.ColumnNow, c.ColumnPaint) = (r, shown);
                }
                else
                {
                    (c.RowNow, c.RowPaint) = (r, shown);
                }
            }

            _linkColors[node] = c;
            outer = c;
            inside = true;
        }

        return outer;
    }

    private void MarkPaintRows(StyleTable table)
    {
        if (_paintRows is not null)
        {
            foreach (StyleId row in _paintRows.Values)
            {
                table.Mark(row.Index);
            }
        }
    }
}

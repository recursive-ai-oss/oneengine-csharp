using OneRender.Layout;
using OneRender.Style;
using OneRender.Tree;

namespace OneRender.Interaction;

public sealed partial class LayoutQueries
{
    // The boxes still to visit of the walk below, kept between queries.
    private Stack<Box>? _columnWalk;

    /// <summary>
    /// The scrollable overflow of a box that is not a scroll container and whose content is split over columns: its length along one
    /// page axis past the padding edge, measured with the columns laid end to end again (CSS Fragmentation 3 §2: a fragmented box is
    /// one box cut into pieces, so what overflows it is as long as all its pieces together). Browsers report that as the scroll size.
    /// </summary>
    private bool TryColumnReach(Fragment first, bool horizontal, out double reach)
    {
        reach = 0;
        Fragment column = EnclosingColumn(first);
        if (column.IsNull)
        {
            return false;
        }

        Fragment multicol = column.Parent;
        ref readonly ComputedValues flow = ref multicol.Box.Values;
        bool vertical = flow.WritingMode != WritingModeKind.HorizontalTb;
        bool fromRight = flow.WritingMode is WritingModeKind.VerticalRl or WritingModeKind.SidewaysRl;
        bool alongBlock = horizontal == vertical;

        double origin = double.PositiveInfinity, end = double.NegativeInfinity;
        Box principal = first.Box;
        bool positioned = principal.Values.Position != PositionKind.Static;
        Stack<Box> walk = _columnWalk ??= new Stack<Box>();
        walk.Clear();
        walk.Push(principal);
        while (walk.TryPop(out Box box))
        {
            for (Fragment f = _fragments.FragmentOf(box); !f.IsNull; f = f.NextOfBox)
            {
                // Where the piece stands in its column, then where that column starts once the columns are end to end.
                Rect r = f.BorderBox;
                double x = r.X, y = r.Y;
                Fragment up = f.Parent;
                while (!up.IsNull && up.Kind != FragmentKind.Column)
                {
                    x += up.BorderBox.X;
                    y += up.BorderBox.Y;
                    up = up.Parent;
                }

                if (up.IsNull || up.Parent.Index != multicol.Index)
                {
                    continue;
                }

                double start, length;
                if (alongBlock)
                {
                    double before = 0;
                    for (Fragment c = multicol.FirstChild; !c.IsNull && c.Index != up.Index; c = c.NextSibling)
                    {
                        if (c.Kind == FragmentKind.Column)
                        {
                            before += vertical ? c.BorderBox.Width : c.BorderBox.Height;
                        }
                    }

                    start = before + (!vertical ? y : fromRight ? up.BorderBox.Width - x - r.Width : x);
                    length = vertical ? r.Width : r.Height;
                }
                else
                {
                    start = vertical ? y : x;
                    length = vertical ? r.Height : r.Width;
                }

                if (box.Index == principal.Index)
                {
                    origin = Math.Min(origin, start);
                }

                end = Math.Max(end, start + length);
            }

            // What a descendant clips or lays out in columns of its own stays inside its border box.
            if (box.Index != principal.Index && (box.Values.OverflowX != OverflowKind.Visible || box.Values.OverflowY != OverflowKind.Visible))
            {
                continue;
            }

            for (Box child = box.FirstChild; !child.IsNull; child = child.NextSibling)
            {
                // An absolutely positioned box overflows its containing block, which a box that is not positioned is not.
                if (child.Values.Position == PositionKind.Fixed || (child.Values.Position == PositionKind.Absolute && !positioned))
                {
                    continue;
                }

                walk.Push(child);
            }
        }

        if (!(end >= origin))
        {
            return false;
        }

        reach = end - origin;
        return true;
    }

    private static Fragment EnclosingColumn(Fragment f)
    {
        Fragment up = f.Parent;
        while (!up.IsNull && up.Kind != FragmentKind.Column)
        {
            up = up.Parent;
        }

        return up;
    }
}

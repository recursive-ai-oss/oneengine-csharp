using OneRender.Style;
using OneRender.Tree;

namespace OneRender.Layout;

public sealed partial class BlockLayoutEngine
{
    // HTML rendering §15.6, converting a list of dimensions to a list of pixel values, for the grid a frameset is laid out as. As Chrome
    // does (black box), sizes are whole pixels with the rest on the last entry that takes it, and a list with no relative entry is
    // stretched to fill the surface: its percentages first, else its lengths.
    private static GridTrackList FramesetTracks(GridTrackList list, double size, double gap)
    {
        int n = list.Head.Length;
        double space = Math.Floor(Math.Max(0, size - (gap * (n - 1))));
        Span<double> px = stackalloc double[n <= 256 ? n : 0];
        if (px.Length != n)
        {
            return list;
        }

        double absolute = 0, percent = 0, relative = 0;
        foreach (GridTrackSize t in list.Head)
        {
            GridBreadth b = t.Max;
            if (b.Kind == GridBreadthKind.Flex)
            {
                relative += b.Flex;
            }
            else if (b.Length.Kind == LengthKind.Percent)
            {
                percent += b.Length.Value;
            }
            else
            {
                absolute += b.Length.Value;
            }
        }

        double remaining = space;
        double scale = absolute > remaining ? remaining / absolute : 1;
        for (int i = 0; i < n; i++)
        {
            GridBreadth b = list.Head[i].Max;
            if (b.Kind == GridBreadthKind.Length && b.Length.Kind == LengthKind.Px)
            {
                px[i] = Math.Floor(b.Length.Value * scale);
                remaining -= px[i];
            }
        }

        double wanted = percent * space / 100;
        scale = wanted > remaining ? remaining / wanted : 1;
        for (int i = 0; i < n; i++)
        {
            GridBreadth b = list.Head[i].Max;
            if (b.Kind == GridBreadthKind.Length && b.Length.Kind == LengthKind.Percent)
            {
                px[i] = Math.Floor(b.Length.Value * space / 100 * scale);
                remaining -= px[i];
            }
        }

        // Which entries take what is left over: the relative ones, else the percentages, else the lengths.
        bool flex = relative > 0, percentages = percent > 0;
        double share = Math.Max(0, remaining), weights = flex ? relative : percentages ? percent : absolute;
        int last = -1;
        for (int i = 0; i < n; i++)
        {
            GridBreadth b = list.Head[i].Max;
            bool takes = flex ? b.Kind == GridBreadthKind.Flex
                : b.Kind == GridBreadthKind.Length && (b.Length.Kind == LengthKind.Percent) == percentages;
            if (takes && weights > 0)
            {
                double add = Math.Floor(share * (flex ? b.Flex : b.Length.Value) / weights);
                px[i] += add;
                remaining -= add;
                last = i;
            }
        }

        if (last >= 0 && remaining > 0)
        {
            px[last] += remaining;
        }

        var tracks = new GridTrackSize[n];
        for (int i = 0; i < n; i++)
        {
            var breadth = new GridBreadth(GridBreadthKind.Length, new Length(LengthKind.Px, px[i]), 0);
            tracks[i] = new GridTrackSize(breadth, breadth);
        }

        return new GridTrackList(false, tracks, list.HeadNames, [], GridTrackList.NoNames, false, [], GridTrackList.NoNames);
    }
}

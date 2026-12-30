using OneRender.Style;

namespace OneRender.Layout;

public sealed partial class BlockLayoutEngine
{
    // CSSOM §7.1: a grid container's resolved grid-template-columns and -rows are its used track sizes, so layout leaves them on the
    // container's fragment. A subgrid's axis is its parent's tracks and is not recorded.
    private double[] _trackSizes = new double[16];

    private void RecordGridTracks(GridLevel L)
    {
        for (int k = 0; k < L.CtxCount; k++)
        {
            ref GCtx cx = ref L.Ctx[k];
            if (cx.LaneAxis >= 0 || (k > 0 && cx.Frag < 0))
            {
                continue;
            }

            // The record is in the box's own columns and rows, which an orthogonal subgrid runs across the level's axes.
            int colAxis = cx.Swap ? 1 : 0, rowAxis = 1 - colAxis;
            GridAxis cols = L.AxisOf(k, colAxis), rows = L.AxisOf(k, rowAxis);
            bool hasCols = !(cx.Swap ? cx.Sub1 : cx.Sub0), hasRows = !(cx.Swap ? cx.Sub0 : cx.Sub1);
            int colSpan = cx.Swap ? cx.Span1 : cx.Span0, rowSpan = cx.Swap ? cx.Span0 : cx.Span1;
            int nc = hasCols ? cols.Count : 0, nr = hasRows ? rows.Count : 0;
            if (_trackSizes.Length < nc + nr)
            {
                _trackSizes = new double[Math.Max(nc + nr, _trackSizes.Length * 2)];
            }

            for (int i = 0; i < nc; i++)
            {
                _trackSizes[i] = cols.Collapsed[i] ? 0 : Math.Max(0, cols.End[i] - cols.Start[i]);
            }

            for (int i = 0; i < nr; i++)
            {
                _trackSizes[nc + i] = rows.Collapsed[i] ? 0 : Math.Max(0, rows.End[i] - rows.Start[i]);
            }

            _out.SetGridTracks(cx.Frag, hasCols, cols.Before, hasCols ? cols.Explicit : colSpan, _trackSizes.AsSpan(0, nc), hasRows, rows.Before, hasRows ? rows.Explicit : rowSpan, _trackSizes.AsSpan(nc, nr));
        }

        // Every item keeps its area's block extent for fragmentation; only one with a percentage margin is asked for its inline size.
        for (int k = 0; k < L.CtxCount; k++)
        {
            ref GCtx cx = ref L.Ctx[k];
            for (int i = 0; i < cx.ItemCount; i++)
            {
                ref GItem it = ref L.Item[cx.FirstItem + i];
                if (it.Frag < 0 || !it.HasAreaWidth || cx.LaneAxis >= 0)
                {
                    continue;
                }

                ref readonly ComputedValues v = ref _boxes.Make(it.Box).Values;
                bool percent = v.MarginLeft.IsPercentage || v.MarginRight.IsPercentage || v.MarginTop.IsPercentage || v.MarginBottom.IsPercentage;
                _out.SetGridArea(it.Frag, percent ? it.AreaWidth : double.NaN, it.AreaOffset, it.AreaHeight);
            }
        }
    }
}

namespace OneRender.Layout;

public sealed partial class FragmentTree
{
    /// <summary>
    /// True when the fragments <c>[first, first + count)</c> are whole subtrees of consecutive children of <paramref name="parent"/>: every
    /// fragment in the run hangs from <paramref name="parent"/> or from another fragment of the run, and none has a child outside it.
    /// Layout appends a line and its text one after the other, so the lines of a paragraph are such a run.
    /// </summary>
    internal bool IsSiblingRun(int first, int count, int parent)
    {
        int end = first + count;
        if (first < 0 || count < 0 || end > _count || (uint)parent >= (uint)_count)
        {
            return false;
        }

        for (int k = first; k < end; k++)
        {
            int p = _f[k].Parent;
            if (p != parent && (p < first || p >= k))
            {
                return false;
            }

            if (_f[k].Last >= end)
            {
                return false;
            }
        }

        return count == 0 || _f[first].Parent == parent;
    }

    /// <summary>
    /// Appends copies of the subtrees in the sibling run <c>[first, first + count)</c> of <paramref name="source"/> (see
    /// <see cref="IsSiblingRun"/>) as the last children of <paramref name="parent"/>, with the lines moved down by <paramref name="dy"/> and
    /// every source offset into the text moved by <paramref name="dText"/>. Glyph runs are copied along. Returns the index of the first copy.
    /// </summary>
    internal int CopySiblingRun(FragmentTree source, int first, int count, int parent, double dy, int dText)
    {
        int d0 = _count;
        if (count == 0)
        {
            return d0;
        }

        int need = d0 + count;
        while (_f.Length < need)
        {
            Grow();
        }

        int sourceParent = source._f[first].Parent;
        int delta = d0 - first;
        Array.Copy(source._f, first, _f, d0, count);
        AnyScrollShift |= source.AnyScrollShift;
        AnyHidden |= source.AnyHidden;
        for (int k = 0; k < count; k++)
        {
            CopyEdges(source, first + k, d0 + k);
        }

        MoveLinks(d0, count, delta);

        // The run's own children hang from the new parent and follow its last child; the links that led out of the run are cut.
        int firstTop = -1, lastTop = -1;
        for (int k = 0; k < count; k++)
        {
            int d = d0 + k;
            if (source._f[first + k].Parent != sourceParent)
            {
                continue;
            }

            _f[d].Parent = parent;
            if (dy != 0)
            {
                _f[d].Y += dy;
            }

            if (firstTop < 0)
            {
                firstTop = d;
                _f[d].Prev = _f[parent].Last;
            }

            lastTop = d;
        }

        _f[lastTop].Next = -1;
        if (_f[parent].Last >= 0)
        {
            _f[_f[parent].Last].Next = firstTop;
        }
        else
        {
            _f[parent].First = firstTop;
        }

        _f[parent].Last = lastTop;
        for (int k = d0; k < need; k++)
        {
            DropTableBorders(k);
            DropGapRules(k);
            DropGridTracks(k);
        }

        _count = need;
        _copyShifted |= delta != 0;
        int runsBefore = _runCount;
        CopyRuns(source, first, d0, count);
        for (int k = 0; k < count; k++)
        {
            int i = d0 + k;
            // Moving along the text changes no pixel, so a copy that stays where it was counts as unchanged for paint.
            _src[i] = dy == 0 ? first + k : -1;
            _nextOfBox[i] = -1;
            if ((FragmentKind)_f[i].Kind == FragmentKind.Box)
            {
                LinkBox(_f[i].Box, i);
            }
        }

        if (dText != 0)
        {
            for (int k = d0; k < need; k++)
            {
                if ((FragmentKind)_f[k].Kind == FragmentKind.Text)
                {
                    _f[k].TextStart += dText;
                }
            }

            for (int r = runsBefore; r < _runCount; r++)
            {
                GlyphRun g = _runs[r];
                _runs[r] = new GlyphRun(g.Face, g.FontSize, g.GlyphStart, g.GlyphCount, g.TextStart + dText, g.TextLength, g.RightToLeft)
                {
                    SyntheticBold = g.SyntheticBold,
                    SyntheticSlant = g.SyntheticSlant,
                    Upright = g.Upright,
                    UprightOrigin = g.UprightOrigin,
                    Wait = g.Wait,
                };
                for (int q = g.GlyphStart; q < g.GlyphStart + g.GlyphCount; q++)
                {
                    _glyphCluster[q] += dText;
                }
            }
        }

        return d0;
    }
}

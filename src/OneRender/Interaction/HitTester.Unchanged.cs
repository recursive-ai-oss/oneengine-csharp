namespace OneRender.Interaction;

public sealed partial class HitTester
{
    // Folds in what moves a fragment's content or itself without a layout: its scroll position and its transform (animated ones included).
    internal void MixMovement(int fragment, ref ulong h)
    {
        EnsureAt(fragment);
        if (fragment == 0 && _scroll is not null)
        {
            LayoutQueries.Mix(ref h, _scroll.ViewportX);
            LayoutQueries.Mix(ref h, _scroll.ViewportY);
        }

        if (_scroll is not null && (_flags[fragment] & FlagScrollable) != 0)
        {
            ScrollOffset(fragment, out double x, out double y);
            LayoutQueries.Mix(ref h, x);
            LayoutQueries.Mix(ref h, y);
        }

        if ((_flags[fragment] & FlagTransform) != 0 && TransformOf(fragment, out System.Numerics.Matrix4x4 m))
        {
            for (int row = 0; row < 4; row++)
            {
                for (int column = 0; column < 4; column++)
                {
                    LayoutQueries.Mix(ref h, m[row, column]);
                }
            }
        }
    }
}

namespace OneRender.Layout;

public sealed partial class FragmentTree
{
    // A fragment's place alone changes; its subtree comes with it, being placed relative to it.
    internal void MoveInPlace(int fragment, double dx, double dy)
    {
        _f[fragment].X += dx;
        _f[fragment].Y += dy;
        _f[fragment].Src = -1;
    }

    internal void NoteMoved() => _version++;
}

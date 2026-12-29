using OneRender.Layout;
using OneRender.Tree;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Mutation;

namespace OneRender.Interaction;

// The "nothing changed" test for observers: what an intersection reads of a target, folded into one number, without working out any rectangle.
public sealed partial class LayoutQueries
{
    /// <summary>
    /// Whether everything an intersection of <paramref name="target"/> reads is as it was when <paramref name="stamp"/> was last filled: the target's
    /// fragments and, for every box above them, its place, size, edges, style (overflow, clip, clip-path, transform), scroll position and scroll bars,
    /// and the viewport. An observer keeps one stamp per target, starting at 0, and computes the intersection again only when this returns false;
    /// its root and margins are its own to keep constant. Commits pending edits first. It costs the depth of the target and allocates nothing.
    /// </summary>
    /// <param name="target">The observed element.</param>
    /// <param name="stamp">The state at the last call; replaced by the state now.</param>
    /// <returns>
    /// True when nothing the intersection reads changed. False when something did, or when that cannot be told cheaply (a box that follows an anchor's
    /// scrolling, an inline box split by a block).
    /// </returns>
    public bool IntersectionUnchanged(MutableNode target, ref ulong stamp)
    {
        if (!Resolve(target, out LayoutQueries q, out Node t))
        {
            stamp = 0;
            return false;
        }

        return q.IntersectionUnchanged(t, ref stamp);
    }

    /// <summary><see cref="IntersectionUnchanged(MutableNode, ref ulong)"/> for a node of the page's document.</summary>
    /// <param name="target">The observed element.</param>
    /// <param name="stamp">The state at the last call; replaced by the state now.</param>
    /// <returns>True when nothing the intersection reads changed.</returns>
    public bool IntersectionUnchanged(Node target, ref ulong stamp)
    {
        StyledNode s = StyledOf(target);
        // An element a drawing draws has no box to stamp: its geometry is in the drawing's markup.
        ulong now = s.IsNull && target.IsElement && target.Namespace == ElementNamespace.Svg ? 0 : StampOf(s);
        bool same = now != 0 && now == stamp;
        stamp = now;
        return same;
    }

    // 0 when it cannot be told.
    private ulong StampOf(StyledNode s)
    {
        if (_fragments.AnyScrollShift)
        {
            return 0;
        }

        Box box = BoxOf(s);
        if (!box.IsNull && !box.NextPiece.IsNull)
        {
            return 0;
        }

        ulong h = 14695981039346656037UL;
        Mix(ref h, _boxes.Epoch);
        Mix(ref h, ViewportWidth);
        Mix(ref h, ViewportHeight);
        Mix(ref h, _boxes.ViewportBars);
        for (Fragment f = _fragments.FragmentOf(box); !f.IsNull; f = f.NextOfBox)
        {
            for (int i = f.Index; i >= 0; i = _fragments.ParentOf(i))
            {
                Rect r = _fragments.BorderBoxOf(i);
                Mix(ref h, r.X);
                Mix(ref h, r.Y);
                Mix(ref h, r.Width);
                Mix(ref h, r.Height);
                Mix(ref h, _fragments.TraitsOf(i));
                if ((FragmentKind)_fragments.KindOf(i) != FragmentKind.Box)
                {
                    continue;
                }

                int b = _fragments.BoxOf(i);
                Insets border = _fragments.BorderOf(i), padding = _fragments.PaddingOf(i);
                Mix(ref h, border.Left);
                Mix(ref h, border.Top);
                Mix(ref h, border.Horizontal);
                Mix(ref h, border.Vertical);
                Mix(ref h, padding.Left);
                Mix(ref h, padding.Top);
                Mix(ref h, padding.Horizontal);
                Mix(ref h, padding.Vertical);
                Mix(ref h, b);
                Mix(ref h, _boxes.StyleOf(b).GetHashCode());
                Mix(ref h, _boxes.TouchStampOf(b));
                Mix(ref h, _boxes.BarsOf(b));
                _hits.MixMovement(i, ref h);
            }
        }

        return h == 0 ? 1 : h;
    }

    internal static void Mix(ref ulong h, double value) => h = (h ^ (ulong)BitConverter.DoubleToInt64Bits(value)) * 1099511628211UL;
}

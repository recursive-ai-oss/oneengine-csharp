using OneRender.Style;
using OneRender.Tree;

namespace OneRender.Animation;

internal sealed partial class AnimationController : IColorAnimations
{
    // The animated properties are the same for visited and unvisited links; painting asks which colors keyframes drive, where an
    // animation shows on a visited link and a transition does not (see VisitedPaint).
    int IColorAnimations.AnimatedColors(StyledTree tree, int node)
    {
        if (!_effects.TryGetValue(KeyOf(tree, node), out ElementEffects? e))
        {
            return 0;
        }

        int bits = 0;
        foreach (AnimationInstance animation in e.Animations)
        {
            foreach (PropertyId p in animation.Declared)
            {
                int i = p switch
                {
                    PropertyId.Color => 0,
                    PropertyId.BackgroundColor => 1,
                    PropertyId.BorderTopColor => 2,
                    PropertyId.BorderRightColor => 3,
                    PropertyId.BorderBottomColor => 4,
                    PropertyId.BorderLeftColor => 5,
                    PropertyId.OutlineColor => 6,
                    PropertyId.TextDecorationColor => 7,
                    PropertyId.CaretColor => 8,
                    PropertyId.TextEmphasisColor => 9,
                    PropertyId.ColumnRuleColor => VisitedColors.Plain,
                    PropertyId.RowRuleColor => VisitedColors.Plain + 1,
                    _ => -1,
                };
                if (i >= 0)
                {
                    bits |= 1 << i;
                }
            }
        }

        return bits;
    }
}

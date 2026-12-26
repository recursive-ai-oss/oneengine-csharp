using OneRender.Style;
using OneRender.Tree;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Css;

namespace OneRender;

// Taking registered properties (CSS.registerProperty) in place. The cascade says which elements differ in custom properties only; those
// take their new style object, everything else is computed again. It says nothing about pseudo-elements, so all of them are looked at.
public sealed partial class HtmlPage
{
    // What holds styles that no restyle makes again, or reads custom properties past the cascade, is built from the new styles.
    private bool CanTakeRegistrations(StyleSource styles)
    {
        StyledTree st = Styled;
        if (_front is null || !CanTakeFullRestyle() || (_builtPartRules && HasFieldWithParts(styles.Document)) || _fileButtonRules || (_selectPartRules && HasSelect(styles.Document))
            || st.HasLineSplit || UncomparedPseudoRulesApply(styles) || st.PositionTryRules is not null
            || Motion?.ReadsCustomPast(styles.ToSnapshot()) == true)
        {
            return false;
        }

        // The marker of a generated list item is styled when the pseudo-element's box is made.
        for (int i = 0; i < st.Capacity; i++)
        {
            if (!st.IsFreeSlot(i) && st.KindOf(i) == (byte)StyledNodeKind.Marker && st.ParentOf(i) is var holder and >= 0 && st.KindOf(holder) != (byte)StyledNodeKind.Element)
            {
                return false;
            }
        }

        return true;
    }

    private void MarkRegistered(StyledTree st, StyleSource styles, ReadOnlySpan<int> changed, IReadOnlySet<int> customOnly)
    {
        foreach (int index in changed)
        {
            bool custom = customOnly.Contains(index);
            StyledNode n = st.FindBySource(index);
            if (n.IsNull)
            {
                // A shape of an inline svg is drawn from its standard properties.
                if (!custom)
                {
                    MarkSvgOwnerDirty(st, styles.Document.GetNode(index));
                }
            }
            else if (!custom || st.KindOf(n.Index) != (byte)StyledNodeKind.Element
                || !_front!.TryKeepStyle(st, n.Index, styles, Motion) || _front.ScrollbarMoved(st, styles, n.Index))
            {
                st.MarkStyleDirty(n.Index);
            }
        }

        // Pseudo-element boxes, the boxes that have no element, and the placeholder text of a control.
        for (int i = 0; i < st.Capacity; i++)
        {
            if (st.IsFreeSlot(i))
            {
                continue;
            }

            bool mayDiffer = (StyledNodeKind)st.KindOf(i) switch
            {
                StyledNodeKind.Element => st.SourceIndexOf(i) < 0,
                StyledNodeKind.Text => st.ParentOf(i) is var holder and >= 0 && st.Styles[st.StyleOf(holder)].Control != Forms.ControlKind.None,
                _ => true,
            };
            if (mayDiffer)
            {
                st.MarkStyleDirty(i);
            }
        }
    }

    private static int[] MayCountDifferently(StyledTree st, ReadOnlySpan<int> changed, IReadOnlySet<int> customOnly)
    {
        var judged = new List<int>();
        foreach (int index in changed)
        {
            if (!customOnly.Contains(index) || (st.FindBySource(index) is { IsNull: false } n && HasPseudoBox(st, n.Index)))
            {
                judged.Add(index);
            }
        }

        return [.. judged];
    }

    private static bool HasPseudoBox(StyledTree st, int node)
    {
        for (int c = st.FirstChildOf(node); c >= 0; c = st.NextSiblingOf(c))
        {
            if ((StyledNodeKind)st.KindOf(c) is StyledNodeKind.Before or StyledNodeKind.After or StyledNodeKind.Marker)
            {
                return true;
            }
        }

        return false;
    }
}

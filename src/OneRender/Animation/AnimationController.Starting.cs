using OneRender.Style;
using OneRender.Tree;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Css;

namespace OneRender.Animation;

// CSS Transitions 2 §3.2: an element that had no style, or generated no box, transitions from its starting style, the cascade with the rules of
// @starting-style blocks.
internal sealed partial class AnimationController
{
    private readonly OneHtmlSource _startingSource = new();

    // True while Recalc styles a tree that has no predecessor.
    private bool _firstStyle;

    // Whether the node has no before-change style: it was not on the page at the last style change, or generated no box then.
    private bool Appears(StyledTree tree, int i, StyledTree? previous, bool useOld, StyleId oldStyle)
    {
        if (previous is not null)
        {
            int before = MapNode(tree, previous, i);
            return before < 0 || previous.Styles[previous.StyleOf(before)].Display.IsNone;
        }

        return useOld ? tree.Styles[oldStyle].Display.IsNone : _firstStyle || (tree.KindsOf(i) & NodeChanges.Added) != 0;
    }

    // The starting style of the node; false when no rule of an @starting-style block matches it.
    private bool TryStartingStyle(StyledTree tree, int i, out ComputedValues values)
    {
        values = default;
        int key = KeyOf(tree, i);
        int source = AnimationKeys.IsPseudo(key) ? AnimationKeys.ElementOf(key) : key;
        if (_styles.IsNull || source < 0)
        {
            return false;
        }

        Node element = _styles.Document.GetNode(source);
        PseudoElementKind? pseudo = !AnimationKeys.IsPseudo(key) ? null : AnimationKeys.PseudoOf(key) switch
        {
            Interaction.PseudoElementTarget.Before => PseudoElementKind.Before,
            Interaction.PseudoElementTarget.After => PseudoElementKind.After,
            Interaction.PseudoElementTarget.Picker => PseudoElementKind.Picker,
            Interaction.PseudoElementTarget.PickerIcon => PseudoElementKind.PickerIcon,
            Interaction.PseudoElementTarget.Marker => PseudoElementKind.Marker,
            Interaction.PseudoElementTarget.Backdrop => PseudoElementKind.Backdrop,
            _ => PseudoElementKind.Checkmark,
        };
        if (element.Kind != NodeKind.Element || _styles.GetStartingStyle(element, pseudo) is not { } starting)
        {
            return false;
        }

        int parent = tree.ParentOf(i);
        _startingSource.Reset(starting);
        StyleId id = tree.Styles.Compute(starting, 0, _startingSource, parent >= 0 ? tree.StyleOf(parent) : default, parent >= 0, parent < 0, weak: true);
        _startingSource.Reset(null);
        values = tree.Styles[id];
        // A legend's display is blockified (HTML section 15.3.13), so the starting style must not differ from the style by that alone.
        if (pseudo is null && element.Namespace == ElementNamespace.Html && element.LocalName == "legend" && !values.Display.IsNone && !values.Display.IsContents)
        {
            values.Display = values.Display.Blockified();
        }

        return true;
    }
}

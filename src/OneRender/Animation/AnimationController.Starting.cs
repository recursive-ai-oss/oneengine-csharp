using OneRender.Style;
using OneRender.Tree;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Css;

namespace OneRender.Animation;

// CSS Transitions 2 §3.2: an element that had no style, or generated no box, transitions from its starting style, the cascade with the rules of
// @starting-style blocks.
internal sealed partial class AnimationController
{
    // Made for the first element that has a starting style.
    private OneHtmlSource? _startingSource;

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
        StyleId inherited = parent >= 0 ? AfterChangeStyleOf(tree, parent) : default;
        OneHtmlSource declared = _startingSource ??= new OneHtmlSource();
        declared.Reset(starting);
        StyleId id = tree.Styles.Compute(starting, 0, declared, inherited, parent >= 0, parent < 0, weak: true);
        declared.Reset(null);
        values = tree.Styles[id];

        // A legend's display is blockified, in the starting style as in the style it appears with (HTML section 15.3.13, and Chrome for
        // every legend): the two differing would start a transition of `display`.
        if (tree.Styles[tree.StyleOf(i)].Display == values.Display.Blockified() && pseudo is null && element.Namespace == ElementNamespace.Html && element.LocalName.Equals("legend", StringComparison.Ordinal))
        {
            values.Display = values.Display.Blockified();
        }

        return true;
    }

    // CSS Transitions 2 section 3.2: a starting style inherits from the parent's after-change style, which is not what a parent with
    // running animations or transitions shows.
    private StyleId AfterChangeStyleOf(StyledTree tree, int node)
    {
        StyleId shown = tree.StyleOf(node);
        return _effects.TryGetValue(KeyOf(tree, node), out ElementEffects? e) && e.HasRow && shown.Equals(e.Row)
            ? tree.Styles.Derive(shown, in e.Cascaded)
            : shown;
    }
}

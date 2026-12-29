using OneRender.Interaction;

namespace OneRender.Animation;

// An animation's target is named by a key that survives rebuilds: the source node index of an element, or -1 for none, or -2 - i for a
// node of a builder tree. A pseudo-element's box (::before, ::after, ::marker, ::backdrop, the parts of a select) is named by its originating element's index
// and which box it is, below PseudoBase, where no builder index can reach (a tree holds at most Limits.MaxNodes nodes).
internal static class AnimationKeys
{
    public const int PseudoBase = -(1 << 30);

    public static bool IsPseudo(int key) => key <= PseudoBase;

    public static int PseudoKey(int sourceIndex, PseudoElementTarget pseudo) =>
        (uint)sourceIndex >= (1u << 27) || pseudo == PseudoElementTarget.None ? -1 : PseudoBase - ((sourceIndex << 3) | Code(pseudo));

    public static int ElementOf(int pseudoKey) => (PseudoBase - pseudoKey) >> 3;

    public static PseudoElementTarget PseudoOf(int pseudoKey) => ((PseudoBase - pseudoKey) & 7) switch
    {
        0 => PseudoElementTarget.Before,
        1 => PseudoElementTarget.After,
        2 => PseudoElementTarget.Picker,
        3 => PseudoElementTarget.PickerIcon,
        4 => PseudoElementTarget.Checkmark,
        5 => PseudoElementTarget.Marker,
        _ => PseudoElementTarget.Backdrop,
    };

    private static int Code(PseudoElementTarget pseudo) => pseudo switch
    {
        PseudoElementTarget.Before => 0,
        PseudoElementTarget.After => 1,
        PseudoElementTarget.Picker => 2,
        PseudoElementTarget.PickerIcon => 3,
        PseudoElementTarget.Checkmark => 4,
        PseudoElementTarget.Marker => 5,
        _ => 6,
    };

    /// <summary>The selector of the box, as animation events name it.</summary>
    public static string NameOf(int pseudoKey) => PseudoOf(pseudoKey) switch
    {
        PseudoElementTarget.Before => "::before",
        PseudoElementTarget.After => "::after",
        PseudoElementTarget.Picker => "::picker(select)",
        PseudoElementTarget.PickerIcon => "::picker-icon",
        PseudoElementTarget.Marker => "::marker",
        PseudoElementTarget.Backdrop => "::backdrop",
        _ => "::checkmark",
    };

    /// <summary>Whether the pseudo-element is one that has a box, which an animation can apply to.</summary>
    public static bool HasBox(PseudoElementTarget pseudo) =>
        pseudo is PseudoElementTarget.Before or PseudoElementTarget.After or PseudoElementTarget.Picker or PseudoElementTarget.PickerIcon or PseudoElementTarget.Checkmark
            or PseudoElementTarget.Marker or PseudoElementTarget.Backdrop;

    /// <summary>
    /// A sort key in composite order (CSS Animations 2 section 3.1): by the element's place in tree order, and for one element the element
    /// itself, then ::marker, ::before, any other pseudo-element and ::after. A node of a builder tree keeps its key.
    /// </summary>
    public static int Placed(int key, RecursiveAI.OneHtml.Document? document)
    {
        if (key >= 0)
        {
            return (document?.PlaceOf(key) ?? key) << 3;
        }

        if (!IsPseudo(key))
        {
            return key;
        }

        int rank = PseudoOf(key) switch
        {
            PseudoElementTarget.Marker => 1,
            PseudoElementTarget.Before => 2,
            PseudoElementTarget.Backdrop => 3,
            PseudoElementTarget.Checkmark => 4,
            PseudoElementTarget.Picker => 5,
            PseudoElementTarget.PickerIcon => 6,
            _ => 7,
        };
        int element = ElementOf(key);
        return ((document?.PlaceOf(element) ?? element) << 3) | rank;
    }

    /// <summary>The key after the document's nodes were renumbered; -1 when the element is gone.</summary>
    public static int Remap(int key, ReadOnlySpan<int> oldToNew)
    {
        if (key >= 0)
        {
            return key < oldToNew.Length ? oldToNew[key] : -1;
        }

        if (IsPseudo(key))
        {
            int s = ElementOf(key);
            int n = s < oldToNew.Length ? oldToNew[s] : -1;
            return n < 0 ? -1 : PseudoKey(n, PseudoOf(key));
        }

        return key;
    }
}

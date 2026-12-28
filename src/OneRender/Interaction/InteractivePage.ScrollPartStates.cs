using OneRender.Tree;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Css;

namespace OneRender.Interaction;

// :hover, :active, :focus, :focus-visible and :focus-within of scroll buttons, markers and marker groups (CSS Overflow 5 section 3). The pointer and
// the keyboard reach a part, not only the element it was made for, so the page tells the cascade which part has which state. A part is named by its
// PartKey, since the tree is built again when a state changes what a part generates.
public sealed partial class InteractivePage
{
    private long _hoverPartKey = -1;
    private long _hoverGroupKey = -1;
    private long _activePartKey = -1;
    private long _activeGroupKey = -1;
    private (long Key, ScrollPartStates States)[] _appliedPartStates = [];

    private void NotePointerOverParts(in PointerInput input)
    {
        if (_page.Styled.ScrollParts.Count == 0 && _hoverPartKey < 0 && _hoverGroupKey < 0 && _activePartKey < 0 && _activeGroupKey < 0)
        {
            return;
        }

        (long part, long group) = input.Action == PointerAction.Leave ? (-1, -1) : PartKeysAt(input.X, input.Y);
        _hoverPartKey = part;
        _hoverGroupKey = group;
        if (input.Action == PointerAction.Down && input.Button == 0)
        {
            (_activePartKey, _activeGroupKey) = (part, group);
        }
        else if (input.Action == PointerAction.Cancel || (input.Action == PointerAction.Up && input.Button == 0))
        {
            (_activePartKey, _activeGroupKey) = (-1, -1);
        }
    }

    // The keys of the button or marker and of the marker group at a point; -1 where there is none.
    private (long Part, long Group) PartKeysAt(double x, double y)
    {
        int node = ScrollPartAt(x, y);
        if (node < 0)
        {
            return (-1, -1);
        }

        StyledTree st = _page.Styled;
        return (StyledNodeKind)st.KindOf(node) switch
        {
            StyledNodeKind.ScrollMarkerGroup => (-1, PartKey(node)),
            StyledNodeKind.ScrollMarker => (PartKey(node), PartKey(st.ParentOf(node))),
            _ => (PartKey(node), -1),
        };
    }

    // The states each part has now, sorted by key. Column markers share one cascade style per container and are left without states.
    private (long Key, ScrollPartStates States)[] ReadPartStates()
    {
        long focus = _focusPartKey;
        if (_hoverPartKey < 0 && _hoverGroupKey < 0 && _activePartKey < 0 && _activeGroupKey < 0 && focus < 0)
        {
            return [];
        }

        long focusGroup = -1;
        if (focus >= 0 && FocusedPartNode() is var node and >= 0 && (StyledNodeKind)_page.Styled.KindOf(node) == StyledNodeKind.ScrollMarker)
        {
            focusGroup = PartKey(_page.Styled.ParentOf(node));
        }

        var states = new SortedDictionary<long, ScrollPartStates>();
        void Add(long key, ScrollPartStates state)
        {
            if (key >= 0 && key < (1L << 40))
            {
                states[key] = states.GetValueOrDefault(key) | state;
            }
        }

        Add(_hoverPartKey, ScrollPartStates.Hover);
        Add(_hoverGroupKey, ScrollPartStates.Hover);
        Add(_activePartKey, ScrollPartStates.Active);
        Add(_activeGroupKey, ScrollPartStates.Active);
        Add(focus, ScrollPartStates.Focus | ScrollPartStates.FocusWithin | (_focusVisible ? ScrollPartStates.FocusVisible : ScrollPartStates.None));
        Add(focusGroup, ScrollPartStates.FocusWithin);
        var result = new (long, ScrollPartStates)[states.Count];
        int i = 0;
        foreach ((long key, ScrollPartStates state) in states)
        {
            result[i++] = (key, state);
        }

        return result;
    }

    private (Node Element, PseudoElementKind Kind, ScrollPartStates States)[] PartStatesOfSnapshot((long Key, ScrollPartStates States)[] states)
    {
        var parts = new (Node, PseudoElementKind, ScrollPartStates)[states.Length];
        for (int i = 0; i < parts.Length; i++)
        {
            (long key, ScrollPartStates state) = states[i];
            parts[i] = (InSnapshot(_page.Document.GetNode((int)(key / 64))), (PseudoElementKind)(key % 64), state);
        }

        return parts;
    }
}

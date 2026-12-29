using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Selectors;

namespace RecursiveAI.OneHtml.Css;

// The state anchors one walk asks about, filed by what a selector's subject must have, so that an element is matched only
// against the selectors it could satisfy: one walk over a reach serves every anchor, and most elements are matched by none.
// Refilled for each walk; allocates only while it grows.
internal sealed class AnchorSet
{
    // Names compare ASCII case-insensitively in quirks mode and for some element names; a filter may let too much through.
    private readonly Dictionary<string, int> _byId = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, int> _byClass = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, int> _byTag = new(StringComparer.OrdinalIgnoreCase);
    private int _generic = -1;
    private int[] _next = new int[8];

    public readonly List<FocusAnchor> Anchors = [];

    /// <summary>The anchors the last <see cref="Collect"/> found.</summary>
    public readonly List<int> Picked = [];

    /// <summary>The fewest and the most levels below its root an anchor here reaches.</summary>
    public int MinDepth { get; private set; }

    public int MaxDepth { get; private set; }

    /// <summary>A number for this filling, to mark the elements already asked about it.</summary>
    public int Id { get; set; }

    public void Clear()
    {
        Anchors.Clear();
        _byId.Clear();
        _byClass.Clear();
        _byTag.Clear();
        _generic = -1;
        MinDepth = int.MaxValue;
        MaxDepth = 0;
    }

    public void Add(in FocusAnchor anchor)
    {
        int i = Anchors.Count;
        Anchors.Add(anchor);
        if (i == _next.Length)
        {
            Array.Resize(ref _next, i * 2);
        }

        MinDepth = Math.Min(MinDepth, anchor.MaxDepth);
        MaxDepth = Math.Max(MaxDepth, anchor.MaxDepth);
        Dictionary<string, int>? map = anchor.Subject.Kind switch
        {
            SelectorKeyKind.Id => _byId,
            SelectorKeyKind.Class => _byClass,
            SelectorKeyKind.Tag => _byTag,
            _ => null,
        };
        if (map is null)
        {
            _next[i] = _generic;
            _generic = i;
            return;
        }

        _next[i] = map.TryGetValue(anchor.Subject.Name, out int head) ? head : -1;
        map[anchor.Subject.Name] = i;
    }

    /// <summary>Fills <see cref="Picked"/> with the anchors whose selector the element could be the subject of, among those that reach <paramref name="level"/> levels down.</summary>
    public void Collect(Node element, int level)
    {
        Picked.Clear();
        Take(_generic, level);
        if (_byTag.Count > 0 && _byTag.TryGetValue(element.LocalName, out int tagged))
        {
            Take(tagged, level);
        }

        if (_byId.Count > 0 && element.FindAttr(N.Id) is int id and >= 0
            && _byId.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(element.AttrValue(id), out int named))
        {
            Take(named, level);
        }

        if (_byClass.Count > 0 && element.FindAttr(N.Class) is int at and >= 0)
        {
            Dictionary<string, int>.AlternateLookup<ReadOnlySpan<char>> classes = _byClass.GetAlternateLookup<ReadOnlySpan<char>>();
            foreach (ReadOnlySpan<char> token in new ClassList(element.AttrValue(at)))
            {
                if (classes.TryGetValue(token, out int head))
                {
                    Take(head, level);
                }
            }
        }
    }

    private void Take(int i, int level)
    {
        for (; i >= 0; i = _next[i])
        {
            if (level <= Anchors[i].MaxDepth)
            {
                Picked.Add(i);
            }
        }
    }
}

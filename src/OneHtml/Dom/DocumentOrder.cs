using RecursiveAI.OneHtml.Dom;

namespace RecursiveAI.OneHtml;

// Tree order of a document whose indices are the working tree's slots: preorder from the root, with a shadow root or template contents ahead
// of its element's children, as a snapshot numbers its nodes. In any other document an index is its own place.
public sealed partial class Document
{
    private Order? _order;

    internal bool SlotOrdered { get; init; }

    private bool IsSlotOrdered => SlotOrdered || LiveOwner is not null;

    /// <summary>The nodes of the tree in tree order. A node that is not in the tree is left out.</summary>
    internal NodesInOrder InTreeOrder => new(this, IsSlotOrdered ? TreeOrder().Nodes : null);

    /// <summary>
    /// Where a node stands in tree order, for comparing and sorting: its place in <see cref="InTreeOrder"/>, or <see cref="int.MaxValue"/> for a
    /// node outside the tree. Negative indices stay as they are.
    /// </summary>
    internal int PlaceOf(int index)
    {
        if (index < 0 || !IsSlotOrdered)
        {
            return index;
        }

        int[] places = TreeOrder().Places;
        return index < places.Length ? places[index] : int.MaxValue;
    }

    // Takes over the tree order of a version with the same links.
    internal void InheritOrder(Document previous) => _order = previous._order;

    private Order TreeOrder()
    {
        if (_order is { } known)
        {
            return known;
        }

        Arena a = Arena;
        var places = new int[a.Count];
        System.Array.Fill(places, int.MaxValue);
        var nodes = new System.Collections.Generic.List<int>(a.Count);
        var stack = new System.Collections.Generic.Stack<int>();
        stack.Push(0);
        while (stack.Count > 0)
        {
            int n = stack.Pop();
            places[n] = nodes.Count;
            nodes.Add(n);
            for (int c = a.Last[n]; c >= 0; c = a.Prev[c])
            {
                stack.Push(c);
            }

            if (a.Kind[n] == (byte)NodeKind.Element && a.Aux is { } aux && aux[n] >= 0)
            {
                stack.Push(aux[n]);
            }
        }

        return _order = new Order([.. nodes], places);
    }

    private sealed record Order(int[] Nodes, int[] Places);

    internal readonly struct NodesInOrder(Document document, int[]? nodes)
    {
        public int Count => nodes?.Length ?? document.NodeCount;

        public Node this[int place] => document.GetNode(nodes is null ? place : nodes[place]);
    }
}

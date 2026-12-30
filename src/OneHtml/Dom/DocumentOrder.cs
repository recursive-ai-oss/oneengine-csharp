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

        // The walk's stack is kept for the thread: a page that is loading asks for the order of version after version.
        System.Collections.Generic.Stack<int> stack = t_walk ??= new();
        int count = 0;
        stack.Push(0);
        while (stack.Count > 0)
        {
            int n = stack.Pop();
            places[n] = count++;
            for (int c = a.Last[n]; c >= 0; c = a.Prev[c])
            {
                stack.Push(c);
            }

            if (a.Kind[n] == (byte)NodeKind.Element && a.Aux is { } aux && aux[n] >= 0)
            {
                stack.Push(aux[n]);
            }
        }

        return _order = new Order(places, count);
    }

    [System.ThreadStatic]
    private static System.Collections.Generic.Stack<int>? t_walk;

    // Where each node stands, and, made when first asked for, the nodes as they stand: most askers only compare places.
    private sealed class Order(int[] places, int count)
    {
        private int[]? _nodes;

        public int[] Places => places;

        public int[] Nodes => _nodes ?? Invert();

        private int[] Invert()
        {
            var nodes = new int[count];
            for (int i = 0; i < places.Length; i++)
            {
                if (places[i] != int.MaxValue)
                {
                    nodes[places[i]] = i;
                }
            }

            return _nodes = nodes;
        }
    }

    internal readonly struct NodesInOrder(Document document, int[]? nodes)
    {
        public int Count => nodes?.Length ?? document.NodeCount;

        public Node this[int place] => document.GetNode(nodes is null ? place : nodes[place]);
    }
}

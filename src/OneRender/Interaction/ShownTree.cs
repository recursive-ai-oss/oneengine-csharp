using OneRender.Tree;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Mutation;

namespace OneRender.Interaction;

// The tree as the page shows it, for use when the document has moved on. A node that changed places has its old place in the change set; any
// other is where it was.
internal sealed class ShownTree(DocumentChanges changes, StyledTree styled, WorkingSnapshot shown, WorkingSnapshot to)
{
    private Dictionary<MutableNode, (MutableNode Parent, MutableNode Previous)>? _old;

    private Dictionary<MutableNode, (MutableNode Parent, MutableNode Previous)> Old
    {
        get
        {
            if (_old is null)
            {
                _old = [];
                foreach (RemovedNode r in changes.Removed)
                {
                    _old[r.Node] = (r.OldParent, r.OldPreviousSibling);
                }

                foreach (MovedNode m in changes.Moved)
                {
                    _old[m.Node] = (m.OldParent, m.OldPreviousSibling);
                }
            }

            return _old;
        }
    }

    public MutableNode Parent(MutableNode node) => Old.TryGetValue(node, out var old) ? old.Parent : Now(node, static n => n.Parent, static n => n.Parent);

    public MutableNode PreviousSibling(MutableNode node) => Old.TryGetValue(node, out var old) ? old.Previous : Now(node, static n => n.PreviousSibling, static n => n.PreviousSibling);

    public MutableNode LastChild(MutableNode node)
    {
        foreach (RemovedNode r in changes.Removed)
        {
            if (r.OldNextSibling.IsNull && r.OldParent.Equals(node))
            {
                return r.Node;
            }
        }

        foreach (MovedNode m in changes.Moved)
        {
            if (m.OldNextSibling.IsNull && m.OldParent.Equals(node))
            {
                return m.Node;
            }
        }

        MutableNode last = to.Contains(node) ? Mutable(to.ToNode(node).LastChild, to) : node.LastChild;
        while (!last.IsNull && (!shown.Contains(last) || (Old.TryGetValue(last, out var was) && !was.Parent.Equals(node))))
        {
            last = Now(last, static n => n.PreviousSibling, static n => n.PreviousSibling);
        }

        return last;
    }

    // Node.FlatParent as shown: a child of a shadow root has the host, and a child of a host the slot it is in.
    public MutableNode FlatParent(MutableNode node)
    {
        if (!Old.ContainsKey(node) && to.Contains(node))
        {
            return Mutable(to.ToNode(node).FlatParent, to);
        }

        MutableNode parent = Parent(node);
        if (parent.IsStale)
        {
            return parent;
        }

        if (parent.IsShadowRoot)
        {
            return parent.Host;
        }

        // A node that left a host keeps the slot it was in on its styled node; one that was not rendered answers with the host.
        if (!parent.ShadowRoot.IsNull && shown.Contains(node))
        {
            StyledNode n = styled.FindBySource(shown.ToNode(node).Index);
            for (n = n.IsNull ? n : n.Parent; !n.IsNull; n = n.Parent)
            {
                if (n.Kind == StyledNodeKind.Element && n.SourceIndex >= 0)
                {
                    return shown.ToMutable(shown.Document.GetNode(n.SourceIndex));
                }
            }
        }

        return parent;
    }

    public bool InLightTree(MutableNode node)
    {
        for (MutableNode a = node; !a.IsNull; a = Parent(a))
        {
            if (!a.IsStale && a.IsShadowRoot)
            {
                return false;
            }
        }

        return true;
    }

    // A node that did not change places, read from the new version, or from the working tree when it is inside what left. A node released with
    // what left (a subtree adopted elsewhere) is only in the old version.
    private MutableNode Now(MutableNode node, Func<Node, Node> read, Func<MutableNode, MutableNode> detached) =>
        to.Contains(node) ? Mutable(read(to.ToNode(node)), to) : node.IsStale ? Mutable(read(shown.ToNode(node)), shown) : detached(node);

    private static MutableNode Mutable(Node node, WorkingSnapshot of) => node.IsNull ? default : of.ToMutable(node);
}

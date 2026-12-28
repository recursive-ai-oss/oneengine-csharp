using System.Collections.Generic;
using RecursiveAI.OneEngine;
using RecursiveAI.OneHtml.Mutation;

namespace OneRender.Interaction;

// What the page reads of the document's change record: which nodes arrived and whose child lists changed. The DOM does not
// write the record yet, so each applied change list is said into one of the page's own first; the reader is written against
// the record and takes the node store's when that is written.
public sealed partial class InteractivePage
{
    private readonly ChangeRecord _record = new();
    private long _recordCursor;
    private readonly List<MutableNode> _arrived = [];
    private readonly List<MutableNode> _relisted = [];
    private readonly HashSet<int> _relistedSlots = [];

    // False when the record cannot say what changed, and the caller has to look at the whole tree. The lists are then empty.
    private bool ReadTreeChanges(DocumentChanges changes)
    {
        _arrived.Clear();
        _relisted.Clear();
        _relistedSlots.Clear();
        AppendTreeChanges(changes);
        bool known = !changes.IsApproximate;
        while (known)
        {
            ChangeRead read = _record.Read(ref _recordCursor, out Change change);
            if (read != ChangeRead.Entry)
            {
                known = read == ChangeRead.End;
                break;
            }

            if (change.Kind == ChangeKind.Inserted)
            {
                MutableNode node = _mutable!.NodeAt(change.Node);
                if (!node.IsNull)
                {
                    _arrived.Add(node);
                }
            }

            if (change.Kind is ChangeKind.Inserted or ChangeKind.Removed && _relistedSlots.Add(change.Parent))
            {
                MutableNode parent = _mutable!.NodeAt(change.Parent);
                if (!parent.IsNull)
                {
                    _relisted.Add(parent);
                }
            }
        }

        if (!known)
        {
            _recordCursor = _record.Version;
            _arrived.Clear();
            _relisted.Clear();
        }

        return known;
    }

    // The net changes as record entries, the tree's only. A move is a removal and an insertion.
    private void AppendTreeChanges(DocumentChanges changes)
    {
        foreach (RemovedNode removed in changes.Removed)
        {
            Append(ChangeKind.Removed, removed.Node, removed.OldParent);
        }

        foreach (MovedNode moved in changes.Moved)
        {
            Append(ChangeKind.Removed, moved.Node, moved.OldParent);
            Append(ChangeKind.Inserted, moved.Node, moved.NewParent);
        }

        foreach (InsertedNode inserted in changes.Inserted)
        {
            Append(ChangeKind.Inserted, inserted.Node, inserted.Parent);
        }

        void Append(ChangeKind kind, MutableNode node, MutableNode parent) =>
            _record.Append(new Change(kind, new NodeId(node.Slot, (int)(node.Key >> 32)), parent.Slot));
    }
}

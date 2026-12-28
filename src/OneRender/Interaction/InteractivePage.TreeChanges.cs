using System.Collections.Generic;
using RecursiveAI.OneEngine;
using RecursiveAI.OneHtml.Mutation;

namespace OneRender.Interaction;

// What the page reads of the document's change record: which nodes arrived and whose child lists changed.
public sealed partial class InteractivePage
{
    private long _recordCursor;
    private readonly List<MutableNode> _arrived = [];
    private readonly List<MutableNode> _relisted = [];
    private readonly HashSet<int> _relistedSlots = [];

    // What the document holds now is looked at whole; only what comes after is read.
    private void FollowRecord() => _recordCursor = _mutable!.Store.Changes.Version;

    // False when the record no longer holds all that changed, and the caller has to look at the whole tree. The lists are then
    // empty. Entries the snapshot does not show yet (edits made during this flush) are left to be read again.
    private bool ReadTreeChanges(WorkingSnapshot to)
    {
        _arrived.Clear();
        _relisted.Clear();
        _relistedSlots.Clear();
        ChangeRecord record = _mutable!.Store.Changes;
        long cursor = _recordCursor;
        bool known = true;
        while (known)
        {
            ChangeRead read = record.Read(ref cursor, out Change change);
            if (read != ChangeRead.Entry)
            {
                known = read == ChangeRead.End;
                break;
            }

            if (change.Kind is not (ChangeKind.Inserted or ChangeKind.Removed))
            {
                continue;
            }

            if (change.Kind == ChangeKind.Inserted)
            {
                MutableNode node = _mutable!.NodeAt(change.Node);
                if (!node.IsNull)
                {
                    _arrived.Add(node);
                }
            }

            if (_relistedSlots.Add(change.Parent))
            {
                MutableNode parent = _mutable!.NodeAt(change.Parent);
                if (!parent.IsNull)
                {
                    _relisted.Add(parent);
                }
            }
        }

        if (!_mutable.HasPendingChanges && _mutable.Version == to.Version)
        {
            _recordCursor = cursor;
        }

        if (!known)
        {
            _arrived.Clear();
            _relisted.Clear();
        }

        return known;
    }
}

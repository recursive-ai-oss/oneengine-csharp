using System.Collections.Generic;
using System.Threading;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Mutation;

namespace RecursiveAI.OneEngine;

// The cascade of a page that styles snapshots of the document. The snapshot numbers its nodes its own way, so the engine reads
// through the snapshot's maps; what changed comes from the changes between the two snapshots, which the same derivation as the
// store's takes. The styles stay with the snapshot the page holds: the engine keeps none between two calls.
public sealed partial class CascadeStyleEngine
{
    // The maps of the snapshot being styled: null where a node's index is its slot, as in the engine's own tree.
    private int[]? _indexOfSlot;
    private ulong[]? _keys;

    // Restyles whose elements this engine derived, and those left to the styles' own comparison, for the tests.
    internal int SnapshotRestyles { get; private set; }

    internal int SnapshotFallbacks { get; private set; }

    /// <summary>An engine for <see cref="RestyleSnapshot"/> alone: it does not become the store's style engine.</summary>
    internal static CascadeStyleEngine ForSnapshots(MutableDocument document) => new(document, null, null, ownsStore: false);

    /// <summary>
    /// The styles of the snapshot <paramref name="to"/>, from those of <paramref name="from"/>: what
    /// <see cref="DocumentStylesMutation.Restyle(DocumentStyles, DocumentChanges, WorkingSnapshot, WorkingSnapshot, CancellationToken)"/>
    /// returns, for the same arguments.
    /// </summary>
    internal RestyleResult RestyleSnapshot(DocumentStyles styles, DocumentChanges changes, WorkingSnapshot from, WorkingSnapshot to, CancellationToken cancellationToken)
    {
        if (TryRestyleSnapshot(styles, changes, from, to, cancellationToken) is { } result)
        {
            SnapshotRestyles++;
            return result;
        }

        SnapshotFallbacks++;
        return styles.Restyle(changes, from, to, cancellationToken);
    }

    // Null where the derivation does not cover the change.
    private RestyleResult? TryRestyleSnapshot(DocumentStyles styles, DocumentChanges changes, WorkingSnapshot from, WorkingSnapshot to, CancellationToken ct)
    {
        // The derivation reads the shape of the working tree, so the snapshot has to be of the tree as it stands. Custom element
        // states and ignored style attributes are not in the changes it takes.
        if (ReferenceEquals(from, to) || changes.IsApproximate || _document.HasPendingChanges || to.Version != _document.Version
            || changes.ShadowRootsAttached.Count > 0 || changes.CustomElementsChanged.Count > 0 || changes.StyleAttributeIgnoredChanged.Count > 0
            || !ReferenceEquals(styles.Document, from.Document) || !ReferenceEquals(from.Source, _document) || !ReferenceEquals(to.Source, _document))
        {
            return null;
        }

        // This derivation names the elements a rule could style and has each cascaded anew. Where that means every sibling, or a
        // search, comparing which selectors match costs far less, and the styles' own restyle does that.
        if ((styles.Engine.UsesStructure || styles.Engine.UsesHas)
            && changes.Inserted.Count + changes.Removed.Count + changes.Moved.Count + changes.Text.Count + changes.ChildListChanged.Count > 0)
        {
            return null;
        }

        StyleChange change = DocumentStylesMutation.ToStyleChange(changes, from, to);
        change.EndedStates = _document.EndedStatesBetween(from, to);
        RestyleResult? result = styles.RestyleDerived(
            to.Document, change, _document.CreateStyleSourceOptions(to, styles.SourceOptions), view => DeriveSnapshot(view, changes, from, to), ct);
        return result is null || change.EndedStates is null ? result : result with { EndedStates = change.EndedStates };
    }

    // The elements of the new snapshot whose rules may match otherwise than before, or null when any element may.
    private HashSet<int>? DeriveSnapshot(DocumentStyles view, DocumentChanges changes, WorkingSnapshot from, WorkingSnapshot to)
    {
        (_tree, _styles, _indexOfSlot, _keys) = (to.Document, view, to.SlotMap, to.Keys);
        try
        {
            foreach (AttributeChange change in changes.Attributes)
            {
                foreach (AttributeDelta delta in change.Deltas)
                {
                    _attributes.Add((change.Element.Slot, Store.Atoms.Intern(delta.LocalName), delta.Old));
                }
            }

            foreach (InsertedNode node in changes.Inserted)
            {
                _moves.Add((node.Node.Slot, node.Parent.Slot, true));
            }

            foreach (RemovedNode node in changes.Removed)
            {
                // What has left may be gone from the store, so whether it held a form element is read where it still stands.
                int old = from.IndexOf(node.Node.Key);
                _forms |= old >= 0 && HeldForm(from.Document.GetNode(old));
                _moves.Add((-1, node.OldParent.Slot, false));
            }

            foreach (MovedNode node in changes.Moved)
            {
                _moves.Add((node.Node.Slot, node.NewParent.Slot, true));
                _moves.Add((-1, node.OldParent.Slot, false));
            }

            foreach (TextChange change in changes.Text)
            {
                if (Store.Parent(change.Node.Slot) is int parent and >= 0)
                {
                    _texts.Add(parent);
                }
            }

            foreach (MutableNode parent in changes.ChildListChanged)
            {
                _moves.Add((-1, parent.Slot, false));
            }

            Derive();

            // Form state, which forms share, and what lies anywhere below an element: left to the styles' own restyle.
            if (_all || _forms || _searches.Count > 0 || _everywhere.Count > 0)
            {
                return null;
            }

            var affected = new HashSet<int>(_work.Count);
            foreach (int slot in _work)
            {
                if (NodeOf(slot) is { IsNull: false } node)
                {
                    affected.Add(node.Index);
                }
            }

            return affected;
        }
        finally
        {
            _attributes.Clear();
            _moves.Clear();
            _texts.Clear();
            _searches.Clear();
            _everywhere.Clear();
            _work.Clear();
            _queued.Clear();
            _deepened.Clear();
            _all = _forms = false;
            (_tree, _styles, _indexOfSlot, _keys) = (null, null, null, null);
        }
    }

    private static bool HeldForm(Node root)
    {
        if (!root.IsElement)
        {
            return false;
        }

        var open = new Stack<Node>();
        open.Push(root);
        while (open.TryPop(out Node at))
        {
            if (IsFormName(at.LocalName))
            {
                return true;
            }

            for (Node child = at.FirstChild; !child.IsNull; child = child.NextSibling)
            {
                if (child.IsElement)
                {
                    open.Push(child);
                }
            }
        }

        return false;
    }

    // The slot of a node of the tree being styled.
    private int SlotOf(Node node) => _keys is null ? node.Index : (int)(uint)_keys[node.Index];
}

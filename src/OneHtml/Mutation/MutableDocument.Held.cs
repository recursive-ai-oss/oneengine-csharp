using System;
using System.Collections.Generic;
using RecursiveAI.OneHtml.Events;

namespace RecursiveAI.OneHtml.Mutation;

// The nodes a document refers to by itself while operations are under way, for a host that releases detached trees before they end.
public sealed partial class MutableDocument
{
    // The observers a notification under way has still to hand records to, the records handed to the callbacks running, and the
    // reaction queues being run. Each is a stack, as a callback may start another.
    private List<List<MutationObserver>>? _moNotifying;
    private List<MutationRecord[]>? _moDelivering;
    private List<List<MutableNode>>? _ceInvoking;

    /// <summary>
    /// Adds to <paramref name="roots"/> the root of every node of this document that the engine still refers to by itself: the paths,
    /// targets and touch targets of the events being dispatched on this thread, mutation records not yet delivered and those of the
    /// callbacks running, custom element reactions queued or running, slots waiting for <c>slotchange</c>, selects waiting to update their
    /// selected content, and the boundaries of live ranges and node iterators. A detached tree whose root is not added can be released
    /// (<see cref="Release"/>) as far as the engine is concerned; whether script or the caller still holds one of its nodes is for the
    /// caller to know.
    /// </summary>
    /// <remarks>
    /// <para>Call it between DOM operations, not while one is under way: a node that an operation has taken out and not yet put in, as
    /// happens while its mutation hooks and the events they fire run, is not listed. A listener or callback that is not inside an operation
    /// may call it.</para>
    /// <para>The cost follows what is held (the records above all) and the depth of the tree, not the size of the document. Roots of
    /// connected nodes are the document. A root can be added more than once, so a set is the natural collection.</para>
    /// </remarks>
    /// <param name="roots">Where the roots are added.</param>
    /// <exception cref="ArgumentNullException"><paramref name="roots"/> is null.</exception>
    public void CollectHeldRoots(ICollection<MutableNode> roots)
    {
        ArgumentNullException.ThrowIfNull(roots);
        var held = new HeldRoots(this, roots);
        EventDispatcher.CollectHeld(ref held);
        foreach (MutationObserver mo in _moPending)
        {
            held.Add(mo.Queue);
        }

        if (_moNotifying is { } notifying)
        {
            foreach (List<MutationObserver> list in notifying)
            {
                foreach (MutationObserver mo in list)
                {
                    held.Add(mo.Queue);
                }
            }
        }

        if (_moDelivering is { } delivering)
        {
            foreach (MutationRecord[] records in delivering)
            {
                held.Add(records);
            }
        }

        // Reactions are queued on the document that holds the stack, for elements of any document that shares it.
        MutableDocument home = _ceHome ?? this;
        if (home._ceStack is { } stack)
        {
            foreach (List<MutableNode> queue in stack)
            {
                held.Add(queue);
            }
        }

        if (home._ceBackup is { } backup)
        {
            held.Add(backup);
        }

        if (home._ceInvoking is { } invoking)
        {
            foreach (List<MutableNode> queue in invoking)
            {
                held.Add(queue);
            }
        }

        foreach (int slot in _signalSlots)
        {
            held.Add(slot);
        }

        if (_scHeld is { } selects)
        {
            foreach (MutableNode select in selects)
            {
                held.Add(select);
            }
        }

        if (_lrSet is { } set)
        {
            foreach (LiveRange range in set.Ranges)
            {
                held.Add(range.SS);
                held.Add(range.ES);
            }

            foreach (LiveNodeIterator iterator in set.Iterators)
            {
                held.Add(iterator.Root);
                held.Add(iterator.Ref);
            }
        }
    }

    internal readonly struct HeldRoots(MutableDocument document, ICollection<MutableNode> roots)
    {
        public void Add(MutableNode node)
        {
            if (node.Document == document && !node.IsStale)
            {
                Add(node.Slot);
            }
        }

        // Up through parents, and from a shadow root or a template's contents to the element that has it: a release takes those along.
        public void Add(int slot)
        {
            if (slot < 0 || (document._flags[slot] & FLive) == 0)
            {
                return;
            }

            while (true)
            {
                int up = document._parent[slot];
                if (up < 0)
                {
                    up = document._owner[slot];
                }

                if (up < 0)
                {
                    break;
                }

                slot = up;
            }

            roots.Add(document.Make(slot));
        }

        public void Add(List<MutableNode> nodes)
        {
            foreach (MutableNode node in nodes)
            {
                Add(node);
            }
        }

        public void Add(IReadOnlyList<MutationRecord> records)
        {
            foreach (MutationRecord record in records)
            {
                Add(record.Target);
                Add(record.PreviousSibling);
                Add(record.NextSibling);
                foreach (MutableNode node in record.AddedNodes)
                {
                    Add(node);
                }

                foreach (MutableNode node in record.RemovedNodes)
                {
                    Add(node);
                }
            }
        }
    }
}

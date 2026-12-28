using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using RecursiveAI.OneEngine;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Mutation;

// What a script binding in another assembly builds on the store: one object per node in a column, and collections that
// stay current from the change record. Only public members are used.
public sealed class BindingColumnsTests
{
    private sealed class Wrapper;

    // The object of a connected node is held strongly, that of a detached one weakly.
    private sealed class Wrappers(MutableDocument document) : MutationHooks
    {
        private readonly NodeColumn<object?> _column = document.Store.CreateColumn<object?>();

        public override MutationSteps Steps => MutationSteps.Insertion | MutationSteps.Removing;

        public Wrapper? Get(MutableNode node) => node.IsStale ? null : _column[node.Slot] switch
        {
            Wrapper strong => strong,
            WeakReference<Wrapper> weak when weak.TryGetTarget(out Wrapper? target) => target,
            _ => null,
        };

        public void Set(MutableNode node, Wrapper wrapper) =>
            _column[node.Slot] = node.IsConnected ? wrapper : new WeakReference<Wrapper>(wrapper);

        public bool IsStrong(MutableNode node) => _column[node.Slot] is Wrapper;

        public bool IsEmpty(int slot) => _column[slot] is null;

        public override void InsertionSteps(MutableNode inserted) => Hold(inserted);

        public override void RemovingSteps(MutableNode removed, MutableNode oldParent) => Hold(removed, detached: true);

        private void Hold(MutableNode node, bool detached = false)
        {
            if (Get(node) is { } wrapper)
            {
                _column[node.Slot] = node.IsConnected && !detached ? wrapper : new WeakReference<Wrapper>(wrapper);
            }
        }
    }

    // The elements with a name below the document, updated from the record.
    private sealed class Named(MutableDocument document, string name)
    {
        private readonly List<NodeId> _members = [];
        private readonly Atom _name = document.Store.Atoms.Intern("name");
        private long _cursor = -1;

        public int Walks { get; private set; }

        public int Count
        {
            get
            {
                if (_cursor < 0 || Stale())
                {
                    Walk();
                }

                return _members.Count;
            }
        }

        private void Walk()
        {
            _cursor = document.Store.Changes.Version;
            _members.Clear();
            foreach (MutableNode node in document.Root.QuerySelectorAll("*"))
            {
                if (IsMember(node))
                {
                    _members.Add(document.Store.IdOf(node.Slot));
                }
            }

            Walks++;
        }

        private bool Stale()
        {
            ChangeRead read;
            while ((read = document.Store.Changes.Read(ref _cursor, out Change change)) != ChangeRead.End)
            {
                if (read == ChangeRead.Lost || Affects(change))
                {
                    return true;
                }
            }

            return false;
        }

        private bool Affects(in Change change)
        {
            if (change.Kind is not (ChangeKind.Inserted or ChangeKind.Removed or ChangeKind.Attribute)
                || (change.Kind == ChangeKind.Attribute && change.Name != _name))
            {
                return false;
            }

            MutableNode node = document.NodeAt(change.Node);
            if (node.IsNull)
            {
                // Released since: an insertion or removal of it may have changed the members.
                return change.Kind != ChangeKind.Attribute;
            }

            if (change.Kind == ChangeKind.Attribute)
            {
                return _members.Contains(change.Node) != IsMember(node);
            }

            // One entry stands for the node and everything below it.
            if (Touches(change.Kind, node))
            {
                return true;
            }

            foreach (MutableNode below in node.QuerySelectorAll("*"))
            {
                if (Touches(change.Kind, below))
                {
                    return true;
                }
            }

            return false;
        }

        private bool Touches(ChangeKind kind, MutableNode node) =>
            _members.Contains(document.Store.IdOf(node.Slot)) || (kind == ChangeKind.Inserted && node.IsConnected && IsMember(node));

        private bool IsMember(MutableNode node) => node.Kind == NodeKind.Element && node.GetAttribute("name") == name;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Wrap(Wrappers wrappers, MutableNode node) => wrappers.Set(node, new Wrapper());

    [Fact]
    public void A_column_holds_one_object_per_node_as_long_as_the_node_can_be_reached()
    {
        MutableDocument doc = MutableDocument.Parse("<body><div id=d><p id=p></p></div>");
        var wrappers = new Wrappers(doc);
        using IDisposable hooks = doc.AddMutationHooks(wrappers);
        MutableNode body = doc.Root.QuerySelector("body");
        MutableNode div = body.FirstChild;
        Wrap(wrappers, div);
        Assert.True(wrappers.IsStrong(div));

        div.Remove();
        Assert.False(wrappers.IsStrong(div));
        body.AppendChild(div);
        Assert.True(wrappers.IsStrong(div));

        div.Remove();
        int slot = div.Slot;
        doc.Release(div);
        Assert.True(wrappers.IsEmpty(slot));
        Assert.Null(wrappers.Get(div));
    }

    [Fact]
    public void A_collection_walks_again_only_when_the_record_says_its_members_can_differ()
    {
        MutableDocument doc = MutableDocument.Parse("<body><div><p name=a></p></div><span></span>");
        var named = new Named(doc, "a");
        MutableNode body = doc.Root.QuerySelector("body");
        MutableNode div = body.FirstChild;
        MutableNode span = doc.Root.QuerySelector("span");
        Assert.Equal(1, named.Count);

        span.SetAttribute("class", "x");
        span.AppendChild(doc.CreateTextNode("text"));
        span.AppendChild(doc.CreateElement("i"));
        Assert.Equal(1, named.Count);
        Assert.Equal(1, named.Walks);

        span.SetAttribute("name", "a");
        Assert.Equal(2, named.Count);

        // A whole subtree is one entry.
        div.Remove();
        Assert.Equal(1, named.Count);
        body.AppendChild(div);
        Assert.Equal(2, named.Count);

        div.Remove();
        doc.Release(div);
        Assert.Equal(1, named.Count);
        Assert.Equal(5, named.Walks);
    }
}

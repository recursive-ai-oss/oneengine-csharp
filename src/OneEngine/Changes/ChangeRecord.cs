using System;

namespace RecursiveAI.OneEngine;

/// <summary>What changed.</summary>
public enum ChangeKind : byte
{
    /// <summary>A node got a parent. A move is <see cref="Removed"/> then <see cref="Inserted"/>.</summary>
    Inserted,

    /// <summary>A node left its parent; <see cref="Change.Parent"/> and <see cref="Change.PreviousSibling"/> say where it was.</summary>
    Removed,

    /// <summary>An attribute was added, set or removed; <see cref="Change.Name"/> names it and the old value is kept.</summary>
    Attribute,

    /// <summary>The data of a text, comment or processing-instruction node changed.</summary>
    Text,

    /// <summary><see cref="ElementState"/> changed; <see cref="Change.Detail"/> is the old bits.</summary>
    State,

    /// <summary>The style sheets or their rules changed. The node is the document or the shadow root they belong to.</summary>
    Sheets,

    /// <summary>Something loaded for the node arrived or was dropped: an image, a font (on the document), a frame's size.</summary>
    Resource,

    /// <summary>Viewport, scale, preference or media type changed. The node is the document.</summary>
    Environment,
}

/// <summary>One entry of the change record.</summary>
public readonly struct Change
{
    /// <summary>Creates an entry. Slots are -1 where they do not apply.</summary>
    public Change(ChangeKind kind, NodeId node, int parent = -1, int previousSibling = -1, Atom name = default, int detail = 0)
        : this(kind, node, parent, previousSibling, name, detail, 0, -1)
    {
    }

    internal Change(ChangeKind kind, NodeId node, int parent, int previousSibling, Atom name, int detail, int oldStart, int oldLength) =>
        (Kind, Node, Parent, PreviousSibling, Name, Detail, OldStart, OldLength) = (kind, node, parent, previousSibling, name, detail, oldStart, oldLength);

    /// <summary>What changed.</summary>
    public ChangeKind Kind { get; }

    /// <summary>The node. It may have been released since: check <see cref="NodeStore.IsAlive"/>.</summary>
    public NodeId Node { get; }

    /// <summary>The parent's slot, for insertions and removals.</summary>
    public int Parent { get; }

    /// <summary>The previous sibling's slot, for insertions and removals.</summary>
    public int PreviousSibling { get; }

    /// <summary>The attribute.</summary>
    public Atom Name { get; }

    /// <summary>Depends on <see cref="Kind"/>.</summary>
    public int Detail { get; }

    internal int OldStart { get; }

    /// <summary>The length of an attribute's old value, or -1 if it did not exist.</summary>
    public int OldLength { get; }
}

/// <summary>The answer of <see cref="ChangeRecord.Read"/>.</summary>
public enum ChangeRead
{
    /// <summary>The cursor is at the end.</summary>
    End,

    /// <summary>An entry was read.</summary>
    Entry,

    /// <summary>The reader fell too far behind. The cursor is now at the end; the reader must redo its stage from the tree.</summary>
    Lost,
}

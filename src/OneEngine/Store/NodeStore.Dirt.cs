using System;

namespace RecursiveAI.OneEngine;

public sealed partial class NodeStore
{
    private const uint SelfMask = 0xFFFF;
    private const int BelowShift = 16;

    /// <summary>
    /// Where the style engine has read <see cref="Changes"/> to. Public so that a style engine in another assembly can
    /// stand in; nothing else writes it.
    /// </summary>
    public long StyleCursor { get; set; }

    /// <summary>The engine <see cref="EnsureStyle"/> calls.</summary>
    public IStyleEngine? StyleEngine { get; set; }

    /// <summary>True when a style flush would have something to look at. Two compares: cheap enough for every read.</summary>
    public bool IsStyleStale =>
        Changes.Version != StyleCursor || ((_stage[0].Dirty | (_stage[0].Dirty >> BelowShift)) & (uint)(Dirt.Style | Dirt.StyleSubtree)) != 0;

    /// <summary>Makes the node's computed style current.</summary>
    public void EnsureStyle(int slot)
    {
        // A node no flush has styled has no style yet, however clean the document is.
        if (IsStyleStale || Style(slot).IsNone)
        {
            StyleEngine?.Flush(slot);
        }
    }

    /// <summary>The node's own dirty bits.</summary>
    public Dirt DirtOf(int slot) => (Dirt)(_stage[slot].Dirty & SelfMask);

    /// <summary>The bits set on any flat-tree descendant: a stage that finds none of its bits here skips the subtree.</summary>
    public Dirt DirtBelow(int slot) => (Dirt)(_stage[slot].Dirty >> BelowShift);

    /// <summary>Marks a node, and "below" on its flat-tree ancestors up to the first that has it already.</summary>
    public void Invalidate(int slot, Dirt dirt)
    {
        uint bits = (uint)dirt;
        if ((_stage[slot].Dirty & bits) == bits)
        {
            return;
        }

        _stage[slot].Dirty |= bits;
        MarkAncestors(slot, bits);
    }

    /// <summary>Clears the node's own bits of a stage.</summary>
    public void Clean(int slot, Dirt dirt) => _stage[slot].Dirty &= ~(uint)dirt;

    /// <summary>Clears the "below" bits of a stage, after the stage has visited and cleaned every marked descendant.</summary>
    public void CleanBelow(int slot, Dirt dirt) => _stage[slot].Dirty &= ~((uint)dirt << BelowShift);

    // ---- what writers report ----
    // Each appends one entry to Changes and sets the dirt that follows from the tree itself. What follows from style rules
    // is the style engine's, which reads the record.

    /// <summary>For the DOM implementation, after it has linked <paramref name="child"/> into the tree and the flat tree.</summary>
    internal void NoteInserted(int child)
    {
        Changes.Append(new Change(ChangeKind.Inserted, IdOf(child), Parents[child], Prevs[child]));
        _stage[child].Dirty |= (uint)Dirt.StyleSubtree;
        Attach(child);
    }

    /// <summary>For the DOM implementation, before it unlinks <paramref name="child"/>. A move is this and then <see cref="NoteInserted"/>.</summary>
    internal void NoteRemoving(int child)
    {
        Changes.Append(new Change(ChangeKind.Removed, IdOf(child), Parents[child], Prevs[child]));
        int flat = FlatParent(child);
        if (flat >= 0)
        {
            Invalidate(flat, Dirt.Boxes);
        }
    }

    /// <summary>
    /// For the DOM implementation, after slot assignment or a new shadow root has given a node that stayed in the DOM tree
    /// another flat-tree parent (-1 for none).
    /// </summary>
    internal void NoteFlatParentChanged(int node, int oldFlatParent)
    {
        if (oldFlatParent >= 0)
        {
            Invalidate(oldFlatParent, Dirt.Boxes);
        }

        _stage[node].Dirty |= (uint)Dirt.StyleSubtree;
        Attach(node);
    }

    /// <summary>For the DOM implementation, when it adds, sets or removes an attribute.</summary>
    internal void NoteAttribute(int element, Atom name, ReadOnlySpan<char> oldValue, bool existed) =>
        Changes.Append(new Change(ChangeKind.Attribute, IdOf(element), name: name), oldValue, existed);

    /// <summary>For the DOM implementation, when the data of a text, comment or processing-instruction node changes.</summary>
    internal void NoteText(int node)
    {
        Changes.Append(new Change(ChangeKind.Text, IdOf(node)));
        Invalidate(node, Dirt.Layout);
    }

    /// <summary>For the DOM implementation, when state of an element that the bits of <see cref="ElementState"/> do not hold moves.</summary>
    internal void NoteState(int element) => Changes.Append(new Change(ChangeKind.State, IdOf(element), detail: (int)_stage[element].State));

    /// <summary>The style sheets of the document or of a shadow root, or their rules, changed.</summary>
    public void NoteSheets(int root) => Changes.Append(new Change(ChangeKind.Sheets, IdOf(root)));

    /// <summary>Something loaded for a node arrived or was dropped. The stage that reads it decides what is dirty.</summary>
    public void NoteResource(int node) => Changes.Append(new Change(ChangeKind.Resource, IdOf(node)));

    /// <summary>Viewport, scale, preference or media type changed.</summary>
    public void NoteEnvironment() => Changes.Append(new Change(ChangeKind.Environment, IdOf(0)));

    // Gives a node's flat parent new boxes to make and carries the node's own and "below" bits to the new ancestors.
    private void Attach(int node)
    {
        int flat = FlatParent(node);
        if (flat >= 0)
        {
            Invalidate(flat, Dirt.Boxes);
            MarkAncestors(node, (_stage[node].Dirty | (_stage[node].Dirty >> BelowShift)) & SelfMask);
        }
    }

    private void MarkAncestors(int slot, uint bits)
    {
        uint below = bits << BelowShift;
        for (int p = FlatParent(slot); p >= 0 && (_stage[p].Dirty & below) != below; p = FlatParent(p))
        {
            _stage[p].Dirty |= below;
        }
    }
}

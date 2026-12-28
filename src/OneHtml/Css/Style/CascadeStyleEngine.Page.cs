using System.Collections.Generic;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Dom;

namespace RecursiveAI.OneEngine;

// What a page that lays the document out reads beyond the computed values: the cascaded styles, which elements a flush gave
// new ones, and the sizes of the query containers, all by slot.
public sealed partial class CascadeStyleEngine
{
    // The sizes of the query containers, and the containers whose size changed since the last update.
    private Dictionary<NodeId, ContainerSize> _sizes = [];
    private readonly HashSet<NodeId> _resized = [];

    // Since the last TakeRestyled: the style each replaced element had, and the elements looked at again. Null until asked for.
    private Dictionary<int, OneHtml.Css.ComputedStyle>? _previous;
    private HashSet<int>? _reached;

    /// <summary>Whether the engine records what <see cref="TakeRestyled"/> reports.</summary>
    internal bool TracksRestyled
    {
        set
        {
            _previous = value ? _previous ?? [] : null;
            _reached = value ? _reached ?? [] : null;
        }
    }

    /// <summary>Takes in the pending changes: every style that has been read is current afterwards.</summary>
    internal void Flush()
    {
        if (IsStale)
        {
            Update();
        }
    }

    /// <summary>
    /// The cascaded style of an element, or null for a slot that is not an element of the document's tree. It is the same
    /// object as before for as long as nothing it is built from changes.
    /// </summary>
    internal OneHtml.Css.ComputedStyle? CascadedStyle(int slot)
    {
        Flush();
        Node node = NodeOf(slot);
        return node.IsNull ? null : Cascaded(node);
    }

    /// <summary>The cascaded style of a pseudo-element of an element, or null when nothing styles it.</summary>
    internal OneHtml.Css.ComputedStyle? CascadedPseudoStyle(int slot, PseudoElementKind kind, ScrollbarState state = ScrollbarState.None) =>
        PseudoCascade(slot, kind, state, out _);

    /// <summary>
    /// The cascade of the document as it is now, for what is not an element's own style: sheets, keyframes, visited and
    /// view-transition styles, styles under animated custom properties. Ask it about the nodes of <see cref="NodeAt"/>. It and
    /// they are good until the next change. An element's own style is <see cref="CascadedStyle"/>.
    /// </summary>
    internal DocumentStyles Cascade
    {
        get
        {
            Flush();
            return _live?.ToSnapshot() ?? _styles!;
        }
    }

    /// <summary>The node of <see cref="Cascade"/> for the element in a slot; the null node for anything else.</summary>
    internal Node NodeAt(int slot)
    {
        Flush();
        return NodeOf(slot);
    }

    /// <summary>
    /// Flushes and reports what happened to the styles since the last call, then forgets it.
    /// </summary>
    /// <param name="restyled">
    /// Receives the elements whose cascaded style is another object now, with the one each had at the last call. Elements that
    /// had none are not listed here.
    /// </param>
    /// <param name="reached">
    /// Receives the other elements the changes reached: their style object stands, but their pseudo-elements and computed values
    /// may differ, and new elements are among them.
    /// </param>
    /// <remarks>
    /// Only elements whose style has been read are followed. Pseudo-element styles are not kept: a caller that compares them
    /// with the earlier ones holds on to those itself.
    /// </remarks>
    internal void TakeRestyled(List<(int Slot, OneHtml.Css.ComputedStyle Previous)> restyled, List<int> reached)
    {
        Flush();
        if (_previous is null || _reached is null)
        {
            return;
        }

        foreach ((int slot, OneHtml.Css.ComputedStyle previous) in _previous)
        {
            if (Store.IsElement(slot))
            {
                restyled.Add((slot, previous));
            }
        }

        foreach (int slot in _reached)
        {
            if (Store.IsElement(slot) && !_previous.ContainsKey(slot))
            {
                reached.Add(slot);
            }
        }

        _previous.Clear();
        _reached.Clear();
    }

    /// <summary>
    /// Gives the content-box sizes of the query containers, replacing those given before. A change restyles what lies inside
    /// the containers whose size differs.
    /// </summary>
    internal void SetContainerSizes(IReadOnlyList<(int Slot, ContainerSize Size)> sizes)
    {
        var now = new Dictionary<NodeId, ContainerSize>(sizes.Count);
        foreach ((int slot, ContainerSize size) in sizes)
        {
            now[Store.IdOf(slot)] = size;
        }

        foreach ((NodeId id, ContainerSize size) in now)
        {
            if (!_sizes.TryGetValue(id, out ContainerSize was) || was != size)
            {
                _resized.Add(id);
            }
        }

        foreach (NodeId id in _sizes.Keys)
        {
            if (!now.ContainsKey(id))
            {
                _resized.Add(id);
            }
        }

        _sizes = now;
    }

    private StyleContext WithContainerSizes(Document tree, StyleContext context)
    {
        if (_sizes.Count == 0)
        {
            return context;
        }

        var sizes = new List<KeyValuePair<Node, ContainerSize>>(_sizes.Count);
        foreach ((NodeId id, ContainerSize size) in _sizes)
        {
            if (Held(id) is { IsNull: false } node)
            {
                sizes.Add(new(node, size));
            }
        }

        return context with { ContainerSizes = ContainerSizes.Create(sizes) };
    }

    // A size reaches the container's pseudo-elements and everything inside it, and nothing else (CSS Conditional 5).
    private void QueueResized()
    {
        foreach (NodeId id in _resized)
        {
            if (!_all && !Held(id).IsNull)
            {
                QueueFlatSubtree(id.Slot);
            }
        }
    }

    private void QueueFlatSubtree(int root)
    {
        _walk.Push(root);
        while (_walk.TryPop(out int slot))
        {
            if (!Store.IsElement(slot))
            {
                continue;
            }

            Queue(slot);
            foreach (int child in Store.FlatChildren(slot))
            {
                _walk.Push(child);
            }
        }
    }
}

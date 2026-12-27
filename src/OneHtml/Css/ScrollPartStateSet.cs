using System;
using System.Collections;
using System.Collections.Generic;
using RecursiveAI.OneHtml.Dom;

namespace RecursiveAI.OneHtml.Css;

/// <summary>
/// An immutable set of the interaction states of generated scroll parts (CSS Overflow 5 section 3): one entry per (element, kind) that has a state.
/// Sorted by element index then kind; equal when it holds the same entries.
/// </summary>
internal sealed class ScrollPartStateSet : IReadOnlyCollection<(Node Element, PseudoElementKind Kind, ScrollPartStates States)>, IEquatable<ScrollPartStateSet>
{
    public static readonly ScrollPartStateSet Empty = new([]);

    private readonly (Node Element, PseudoElementKind Kind, ScrollPartStates States)[] _items;
    private Dictionary<long, ScrollPartStates>? _keys;

    private ScrollPartStateSet((Node Element, PseudoElementKind Kind, ScrollPartStates States)[] items) => _items = items;

    public int Count => _items.Length;

    public static bool IsPart(PseudoElementKind kind) => PseudoNames.IsScrollButton(kind)
        || kind is PseudoElementKind.ScrollMarker or PseudoElementKind.ScrollMarkerGroup or PseudoElementKind.ColumnScrollMarker or PseudoElementKind.ColumnScrollMarkerGroup;

    /// <summary>Builds the set. Null nodes and entries with no state are dropped, and the states of a part named twice are joined.</summary>
    /// <exception cref="ArgumentException">A kind is not a scroll button, scroll marker or scroll marker group kind.</exception>
    public static ScrollPartStateSet From(IEnumerable<(Node Element, PseudoElementKind Kind, ScrollPartStates States)>? parts)
    {
        if (parts is ScrollPartStateSet already)
        {
            return already;
        }

        var list = new List<(Node Element, PseudoElementKind Kind, ScrollPartStates States)>();
        if (parts is not null)
        {
            foreach ((Node element, PseudoElementKind kind, ScrollPartStates states) in parts)
            {
                if (!IsPart(kind))
                {
                    throw new ArgumentException("The kind " + kind + " is not a scroll button, scroll marker or scroll marker group.", nameof(parts));
                }

                if (!element.IsNull && states != ScrollPartStates.None)
                {
                    list.Add((element, kind, states));
                }
            }
        }

        if (list.Count == 0)
        {
            return Empty;
        }

        list.Sort(static (a, b) => a.Element.Index != b.Element.Index ? a.Element.Index.CompareTo(b.Element.Index) : a.Kind.CompareTo(b.Kind));
        int n = 1;
        for (int i = 1; i < list.Count; i++)
        {
            if (list[i].Element.Index == list[n - 1].Element.Index && list[i].Kind == list[n - 1].Kind)
            {
                list[n - 1] = (list[i].Element, list[i].Kind, list[n - 1].States | list[i].States);
            }
            else
            {
                list[n++] = list[i];
            }
        }

        list.RemoveRange(n, list.Count - n);
        return new ScrollPartStateSet([.. list]);
    }

    /// <summary>The states by key of <see cref="PseudoNames.Key"/>, for the matcher.</summary>
    public Dictionary<long, ScrollPartStates> Keys
    {
        get
        {
            Dictionary<long, ScrollPartStates>? keys = _keys;
            if (keys is null)
            {
                keys = [];
                foreach ((Node element, PseudoElementKind kind, ScrollPartStates states) in _items)
                {
                    keys.Add(PseudoNames.Key(element.Index, kind), states);
                }

                _keys = keys;
            }

            return keys;
        }
    }

    public IEnumerator<(Node Element, PseudoElementKind Kind, ScrollPartStates States)> GetEnumerator() =>
        ((IEnumerable<(Node Element, PseudoElementKind Kind, ScrollPartStates States)>)_items).GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    public bool Equals(ScrollPartStateSet? other) => other is not null && _items.AsSpan().SequenceEqual(other._items);

    public override bool Equals(object? obj) => obj is ScrollPartStateSet s && Equals(s);

    public override int GetHashCode() => _items.Length;
}

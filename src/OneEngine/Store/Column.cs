using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace RecursiveAI.OneEngine;

internal interface IColumn
{
    void Grow(int count);

    void Release(int slot);
}

/// <summary>A value per slot, in pages of 1024 so that growth copies nothing once the first page is full.</summary>
/// <remarks>A <c>ref</c> from the indexer is good until the next node is made: the first page moves while it doubles.</remarks>
internal sealed class Column<T> : IColumn
{
    private const int Shift = 10;
    private const int PageSize = 1 << Shift;
    private const int FirstSize = 16;

    private T[][] _pages = [new T[FirstSize]];
    private int _pageCount = 1;

    public ref T this[int slot]
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => ref _pages[slot >> Shift][slot & (PageSize - 1)];
    }

    public void Grow(int count)
    {
        if (_pageCount == 1 && _pages[0].Length < Math.Min(count, PageSize))
        {
            int size = _pages[0].Length;
            while (size < Math.Min(count, PageSize))
            {
                size *= 2;
            }

            Array.Resize(ref _pages[0], size);
        }

        while (_pageCount * PageSize < count)
        {
            if (_pageCount == _pages.Length)
            {
                Array.Resize(ref _pages, _pageCount * 2);
            }

            _pages[_pageCount++] = new T[PageSize];
        }
    }

    public void Release(int slot) => this[slot] = default!;
}

/// <summary>
/// A column another component keeps on the store's slots (box ids, wrappers). It grows with the store and a slot's value
/// is cleared when the node is released. Page thread only.
/// </summary>
public sealed class NodeColumn<T> : IDisposable
{
    private readonly NodeStore _store;
    private readonly Column<T> _values;

    internal NodeColumn(NodeStore store, Column<T> values) => (_store, _values) = (store, values);

    /// <summary>The value of a slot, by reference. Do not keep the reference across the creation of a node.</summary>
    public ref T this[int slot] => ref _values[slot];

    /// <summary>Stops the store growing and clearing this column.</summary>
    public void Dispose() => _store.Detach(_values);
}

/// <summary>The same for values few nodes have (listeners, scroll offsets, wrappers of an isolated world).</summary>
public sealed class SideTable<T> : IColumn, IDisposable
{
    private readonly NodeStore _store;
    private readonly Dictionary<int, T> _values = [];

    internal SideTable(NodeStore store) => _store = store;

    /// <summary>The number of nodes with a value.</summary>
    public int Count => _values.Count;

    /// <summary>Reads a node's value.</summary>
    public bool TryGet(int slot, out T value) => _values.TryGetValue(slot, out value!);

    /// <summary>Sets a node's value.</summary>
    public void Set(int slot, T value) => _values[slot] = value;

    /// <summary>Removes a node's value.</summary>
    public bool Remove(int slot) => _values.Remove(slot);

    void IColumn.Grow(int count)
    {
    }

    void IColumn.Release(int slot) => _values.Remove(slot);

    /// <summary>Detaches the table from the store.</summary>
    public void Dispose()
    {
        _store.Detach(this);
        _values.Clear();
    }
}

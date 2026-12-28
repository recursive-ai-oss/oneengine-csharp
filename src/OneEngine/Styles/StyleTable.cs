using System;
using System.Collections.Generic;

namespace RecursiveAI.OneEngine;

/// <summary>
/// A document's computed styles, each stored once and counted by its holders (nodes through
/// <see cref="NodeStore.SetStyle"/>, anonymous boxes through <see cref="AddRef"/>). Page thread only.
/// </summary>
public sealed class StyleTable
{
    private readonly Dictionary<ComputedStyle, int> _ids = [];
    private readonly Stack<int> _free = new();
    private ComputedStyle[] _styles = new ComputedStyle[16];
    private int[] _refs = new int[16];
    private int _count = 1;

    /// <summary>The number of styles held.</summary>
    public int Count => _ids.Count;

    /// <summary>The style's groups.</summary>
    public ref readonly ComputedStyle this[StyleId id] => ref _styles[id.Value];

    /// <summary>The id of a style, adding it if new. A new id has no holder yet: give it one before interning on.</summary>
    public StyleId Intern(in ComputedStyle style)
    {
        if (_ids.TryGetValue(style, out int id))
        {
            return new StyleId(id);
        }

        if (!_free.TryPop(out id))
        {
            if (_count == _styles.Length)
            {
                Array.Resize(ref _styles, _count * 2);
                Array.Resize(ref _refs, _count * 2);
            }

            id = _count++;
        }

        _styles[id] = style;
        _ids.Add(style, id);
        return new StyleId(id);
    }

    /// <summary>Counts a holder.</summary>
    public void AddRef(StyleId id)
    {
        if (!id.IsNone)
        {
            _refs[id.Value]++;
        }
    }

    /// <summary>Drops a holder; the last one frees the style.</summary>
    public void Release(StyleId id)
    {
        if (!id.IsNone && --_refs[id.Value] == 0)
        {
            _ids.Remove(_styles[id.Value]);
            _styles[id.Value] = default;
            _free.Push(id.Value);
        }
    }
}

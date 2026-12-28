using System;
using System.Collections.Generic;

namespace RecursiveAI.OneEngine;

/// <summary>
/// A document's computed styles, each stored once and counted by its holders (nodes through
/// <see cref="NodeStore.SetStyle"/>, anonymous boxes through <see cref="AddRef"/>). Equal groups of different styles are
/// stored once too, so an equal group is the same object. Page thread only.
/// </summary>
public sealed class StyleTable
{
    private readonly Dictionary<ComputedStyle, int> _ids = new(StyleIdentity.Instance);
    private readonly Stack<int> _free = new();
    private readonly Pool<InheritedStyle> _inherited = new();
    private readonly Pool<TextStyle> _text = new();
    private readonly Pool<BoxStyle> _box = new();
    private readonly Pool<PaintStyle> _paint = new();
    private readonly Pool<RareStyle> _rare = new();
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
        var shared = new ComputedStyle(_inherited.Find(style.Inherited), _text.Find(style.Text), _box.Find(style.Box), _paint.Find(style.Paint), _rare.Find(style.Rare));
        if (_ids.TryGetValue(shared, out int id))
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

        _inherited.Add(shared.Inherited);
        _text.Add(shared.Text);
        _box.Add(shared.Box);
        _paint.Add(shared.Paint);
        _rare.Add(shared.Rare);
        _styles[id] = shared;
        _ids.Add(shared, id);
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
            ComputedStyle style = _styles[id.Value];
            _ids.Remove(style);
            _inherited.Remove(style.Inherited);
            _text.Remove(style.Text);
            _box.Remove(style.Box);
            _paint.Remove(style.Paint);
            _rare.Remove(style.Rare);
            _styles[id.Value] = default;
            _free.Push(id.Value);
        }
    }

    // One object per value of a group, counted by the styles that hold it.
    private sealed class Pool<T>
        where T : class
    {
        private readonly Dictionary<T, (T Group, int Styles)> _groups = [];

        public T Find(T group) => _groups.TryGetValue(group, out (T Group, int Styles) held) ? held.Group : group;

        public void Add(T group) => _groups[group] = (group, _groups.TryGetValue(group, out (T Group, int Styles) held) ? held.Styles + 1 : 1);

        public void Remove(T group)
        {
            (T Group, int Styles) held = _groups[group];
            if (held.Styles == 1)
            {
                _groups.Remove(group);
            }
            else
            {
                _groups[group] = (held.Group, held.Styles - 1);
            }
        }
    }
}

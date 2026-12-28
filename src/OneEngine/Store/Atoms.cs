using System;
using System.Collections.Generic;

namespace RecursiveAI.OneEngine;

/// <summary>An interned name: a tag, attribute name, id or class. The default value is no atom.</summary>
public readonly record struct Atom(int Value)
{
    /// <summary>True for no atom.</summary>
    public bool IsNone => Value == 0;
}

/// <summary>
/// The atoms of a family of documents (a page's document, its templates and the documents its script makes).
/// Page thread only. The hash is computed once, for selector filters.
/// </summary>
public sealed class AtomTable
{
    private readonly Dictionary<string, int> _ids = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int>.AlternateLookup<ReadOnlySpan<char>> _lookup;
    private string[] _names = new string[64];
    private uint[] _hashes = new uint[64];
    private int _count = 1;

    /// <summary>Creates an empty table.</summary>
    public AtomTable()
    {
        _lookup = _ids.GetAlternateLookup<ReadOnlySpan<char>>();
        _names[0] = string.Empty;
    }

    /// <summary>The atom for a name, added if new. A name already known allocates nothing.</summary>
    public Atom Intern(ReadOnlySpan<char> name)
    {
        if (_lookup.TryGetValue(name, out int id))
        {
            return new Atom(id);
        }

        if (_count == _names.Length)
        {
            Array.Resize(ref _names, _count * 2);
            Array.Resize(ref _hashes, _count * 2);
        }

        string s = name.ToString();
        _names[_count] = s;
        _hashes[_count] = (uint)string.GetHashCode(s, StringComparison.Ordinal);
        _ids.Add(s, _count);
        return new Atom(_count++);
    }

    /// <summary>The atom for a name if one exists.</summary>
    public Atom Find(ReadOnlySpan<char> name) => _lookup.TryGetValue(name, out int id) ? new Atom(id) : default;

    /// <summary>The name of an atom.</summary>
    public string NameOf(Atom atom) => _names[atom.Value];

    /// <summary>The atom's hash.</summary>
    public uint HashOf(Atom atom) => _hashes[atom.Value];
}

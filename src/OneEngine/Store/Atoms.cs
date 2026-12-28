using System;

namespace RecursiveAI.OneEngine;

/// <summary>An interned name: a tag, attribute name, id or class. The default value is no atom.</summary>
public readonly record struct Atom(int Value)
{
    /// <summary>True for no atom.</summary>
    public bool IsNone => Value == 0;
}

/// <summary>Names every table knows from the start, built once and shared: the n-th name (from 0) is atom n + 1.</summary>
public sealed class AtomSeed
{
    internal readonly string[] Names;
    internal readonly int[] Slots;

    /// <summary>Indexes the names, which must be distinct.</summary>
    public AtomSeed(ReadOnlySpan<string> names)
    {
        Names = names.ToArray();
        int size = 16;
        while (size < Names.Length * 3)
        {
            size <<= 1;
        }

        Slots = new int[size];
        for (int n = 0; n < Names.Length; n++)
        {
            int i = (int)(AtomTable.Hash(Names[n]) & (uint)(size - 1));
            while (Slots[i] != 0)
            {
                i = (i + 1) & (size - 1);
            }

            Slots[i] = n + 1;
        }
    }

    internal static AtomSeed Empty { get; } = new([]);
}

/// <summary>
/// A document's atoms. Written on its page thread only; a table nobody writes any more may be read from any thread.
/// </summary>
public sealed class AtomTable
{
    private readonly AtomSeed _seed;
    private string[] _names = [];
    private int[] _slots = [];
    private int _count;

    /// <summary>Creates a table.</summary>
    public AtomTable(AtomSeed? seed = null) => _seed = seed ?? AtomSeed.Empty;

    /// <summary>The number of atoms, the seeded ones included.</summary>
    public int Count => _seed.Names.Length + _count;

    /// <summary>A copy that takes new names without touching this one.</summary>
    public AtomTable Clone() => new(_seed) { _names = (string[])_names.Clone(), _slots = (int[])_slots.Clone(), _count = _count };

    /// <summary>The atom for a name, added if new. A name already known allocates nothing.</summary>
    public Atom Intern(ReadOnlySpan<char> name)
    {
        uint hash = Hash(name);
        int found = Look(name, hash);
        if (found != 0)
        {
            return new Atom(found);
        }

        if ((_count + 1) * 2 > _slots.Length)
        {
            Rehash();
        }

        if (_count == _names.Length)
        {
            Array.Resize(ref _names, Math.Max(16, _count * 2));
        }

        _names[_count++] = name.ToString();
        Place(_slots, hash, _count);
        return new Atom(_seed.Names.Length + _count);
    }

    /// <summary>The atom for a name if one exists.</summary>
    public Atom Find(ReadOnlySpan<char> name) => new(Look(name, Hash(name)));

    /// <summary>The name of an atom; empty for no atom.</summary>
    public string NameOf(Atom atom)
    {
        int i = atom.Value - 1;
        return i < 0 ? string.Empty : i < _seed.Names.Length ? _seed.Names[i] : _names[i - _seed.Names.Length];
    }

    /// <summary>A hash of the atom's name, for selector filters.</summary>
    public uint HashOf(Atom atom) => Hash(NameOf(atom));

    internal static uint Hash(ReadOnlySpan<char> s)
    {
        uint h = 2166136261;
        foreach (char c in s)
        {
            h = (h ^ c) * 16777619;
        }

        return h ^ (h >> 15);
    }

    private static void Place(int[] slots, uint hash, int value)
    {
        int i = (int)(hash & (uint)(slots.Length - 1));
        while (slots[i] != 0)
        {
            i = (i + 1) & (slots.Length - 1);
        }

        slots[i] = value;
    }

    private int Look(ReadOnlySpan<char> name, uint hash)
    {
        int[] known = _seed.Slots;
        for (int i = (int)(hash & (uint)(known.Length - 1)); known[i] != 0; i = (i + 1) & (known.Length - 1))
        {
            if (name.SequenceEqual(_seed.Names[known[i] - 1]))
            {
                return known[i];
            }
        }

        if (_slots.Length != 0)
        {
            for (int i = (int)(hash & (uint)(_slots.Length - 1)); _slots[i] != 0; i = (i + 1) & (_slots.Length - 1))
            {
                if (name.SequenceEqual(_names[_slots[i] - 1]))
                {
                    return _seed.Names.Length + _slots[i];
                }
            }
        }

        return 0;
    }

    private void Rehash()
    {
        int[] slots = new int[Math.Max(32, _slots.Length * 2)];
        for (int n = 0; n < _count; n++)
        {
            Place(slots, Hash(_names[n]), n + 1);
        }

        _slots = slots;
    }
}

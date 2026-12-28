using System;

namespace RecursiveAI.OneHtml.Dom;

/// <summary>
/// A document's element and attribute names as small integers: a view of its atom table. The names in <see cref="N"/> have
/// fixed ids shared by every document; any other name gets the next id the first time a document uses it. An id is one
/// less than the atom's value.
/// </summary>
internal sealed class NameTable
{
    private static readonly OneEngine.AtomSeed s_known = new(N.Names);

    public NameTable()
        : this(new OneEngine.AtomTable(s_known))
    {
    }

    private NameTable(OneEngine.AtomTable atoms) => Atoms = atoms;

    public OneEngine.AtomTable Atoms { get; }

    /// <summary>A private copy that can take new names without touching the original, which stays read-only.</summary>
    public NameTable Clone() => new(Atoms.Clone());

    /// <summary>The number of names the document added to the fixed ones.</summary>
    public int DynamicCount => Atoms.Count - N.Count;

    /// <summary>The id for a name, adding it if it is new.</summary>
    public int Intern(ReadOnlySpan<char> name) => Atoms.Intern(name).Value - 1;

    /// <summary>Looks a name up without adding it; -1 when it has no id.</summary>
    public int Find(ReadOnlySpan<char> name) => Atoms.Find(name).Value - 1;

    /// <summary>The text of an id.</summary>
    public string NameOf(int id) => Atoms.NameOf(new OneEngine.Atom(id + 1));
}

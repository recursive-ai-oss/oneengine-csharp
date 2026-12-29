using System.Collections.Generic;

namespace RecursiveAI.OneHtml.Selectors;

// The class, id and type selectors parsed so far for the sheets of one gather. Sheets name the same class in thousands of rules and a
// parsed selector is not written again, so equal ones are one object, and so is a compound that holds nothing else.
internal sealed class SelectorInterner
{
    private readonly Dictionary<(SimpleKind Kind, string Name), Simple> _simples = [];
    private readonly Dictionary<Simple, Compound> _alone = [];

    /// <summary>The selector of this kind and name, made by <paramref name="make"/> the first time.</summary>
    public Simple Named(SimpleKind kind, string name, System.Func<string, Simple> make)
    {
        lock (_simples)
        {
            if (!_simples.TryGetValue((kind, name), out Simple? simple))
            {
                _simples[(kind, name)] = simple = make(name);
            }

            return simple;
        }
    }

    /// <summary>The compound of one interned selector.</summary>
    public Compound Alone(Simple simple)
    {
        lock (_simples)
        {
            if (!_alone.TryGetValue(simple, out Compound? compound))
            {
                _alone[simple] = compound = new Compound { Parts = [simple] };
            }

            return compound;
        }
    }

    /// <summary>Whether this is the object <see cref="Named"/> gives for its name.</summary>
    public bool Holds(Simple simple)
    {
        lock (_simples)
        {
            return _simples.TryGetValue((simple.Kind, simple.Name), out Simple? held) && ReferenceEquals(held, simple);
        }
    }
}

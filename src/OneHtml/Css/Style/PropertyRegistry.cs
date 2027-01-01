using System;
using System.Collections.Generic;

namespace RecursiveAI.OneHtml.Css;

/// <summary>The registered custom properties in force for one style computation: the context's registrations, then the <c>@property</c> rules of the sheets for names the context does not register.</summary>
internal sealed class PropertyRegistry
{
    private readonly Dictionary<string, RegisteredProperty> _byName;

    private readonly Dictionary<string, string?> _initial = new(StringComparer.Ordinal);

    private PropertyRegistry(Dictionary<string, RegisteredProperty> byName, in LengthContext context, BoundedCache<(string, string, LengthContext), string?> computed)
    {
        _computed = computed;
        _byName = byName;
        All = [.. byName.Values];
        Array.Sort(All, static (a, b) => string.CompareOrdinal(a.Name, b.Name));
        var non = new List<RegisteredProperty>();
        foreach (RegisteredProperty p in All)
        {
            if (!p.Inherits)
            {
                non.Add(p);
            }
        }

        NonInheriting = [.. non];
        foreach (RegisteredProperty p in All)
        {
            _initial[p.Name] = p.InitialFor(in context);
        }
    }

    /// <summary>The computed initial value of a registered property in this context, or null for none.</summary>
    public string? InitialOf(RegisteredProperty property) => _initial[property.Name];

    /// <summary>Every registration, ordered by name.</summary>
    public RegisteredProperty[] All { get; }

    /// <summary>The registrations that do not inherit, ordered by name.</summary>
    public RegisteredProperty[] NonInheriting { get; }

    // A page sets the same few values on element after element; computing one tokenizes its text.
    private readonly BoundedCache<(string Syntax, string Text, LengthContext Context), string?> _computed;

    /// <summary>
    /// <see cref="RegisteredProperty.Compute"/>, remembered by the syntax, the text and everything in <paramref name="context"/>, on which alone it
    /// depends, so one cache serves any set of registrations.
    /// </summary>
    public string? Compute(RegisteredProperty property, string text, in LengthContext context)
    {
        if (property.IsUniversal || text.Length > VarSubstitution.MaxCachedTextLength)
        {
            return property.Compute(text, in context);
        }

        (string, string, LengthContext) key = (property.Syntax, text, context);
        if (!_computed.TryGet(key, out string? computed))
        {
            computed = property.Compute(text, in context);
            _computed.Add(key, computed);
        }

        return computed;
    }

    public bool TryGet(string name, out RegisteredProperty? property) => _byName.TryGetValue(name, out property);

    /// <summary>The registry for these registrations, or null when there are none.</summary>
    public static PropertyRegistry? Create(IReadOnlyList<RegisteredProperty> fromContext, Dictionary<string, RegisteredProperty> fromSheets, in LengthContext context, BoundedCache<(string, string, LengthContext), string?> computed)
    {
        if (fromContext.Count == 0 && fromSheets.Count == 0)
        {
            return null;
        }

        var d = new Dictionary<string, RegisteredProperty>(fromSheets, StringComparer.Ordinal);
        foreach (RegisteredProperty p in fromContext)
        {
            d[p.Name] = p;
        }

        return new PropertyRegistry(d, in context, computed);
    }
}

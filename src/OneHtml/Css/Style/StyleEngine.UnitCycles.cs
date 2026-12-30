using System;
using System.Collections.Generic;

namespace RecursiveAI.OneHtml.Css;

// Dependency cycles through relative units (CSS Properties and Values API 1, section "Dependency cycles via relative units"): a registered
// property written in em, lh and the like is computed against this element's font size or line height, so a font-size or line-height that
// reads it through var() closes a cycle. Everything on the path is invalid at computed-value time.
internal sealed partial class StyleEngine
{
    private sealed class CycleNode
    {
        public List<CycleNode>? Readers;
        public string Name = string.Empty;
        public bool Typed;
        public bool Units;
        public bool Cyclic;
    }

    /// <summary>
    /// The custom properties this element declares, or reads, that are in a cycle with its own font-size or line-height; null when none are.
    /// Time and memory are linear in the length of the values walked.
    /// </summary>
    private static HashSet<string>? UnitCycle(PropertyRegistry registry, ComputedStyle? parent, int[] ids, StyleValue[] vals, string[] names, StyleValue[] values)
    {
        HashSet<string>? found = null;
        for (int i = 0; i < ids.Length; i++)
        {
            if ((ids[i] == PropertyIds.FontSize || ids[i] == PropertyIds.LineHeight)
                && vals[i] is { Keyword: CssWideKeyword.None, Pending: true, NeedsAttrs: false } sink && sink.Declaration?.ShorthandName is null)
            {
                UnitCycle(registry, parent, sink.Tokens, ids[i] == PropertyIds.FontSize, names, values, ref found);
            }
        }

        return found;
    }

    private static void UnitCycle(PropertyRegistry registry, ComputedStyle? parent, ComponentValueList sink, bool fontSize, string[] names, StyleValue[] values, ref HashSet<string>? found)
    {
        List<string> roots = VarNames(sink);
        if (roots.Count == 0 || names.Length == 0)
        {
            return;
        }

        var own = new Dictionary<string, ComponentValueList>(names.Length, StringComparer.Ordinal);
        for (int i = 0; i < names.Length; i++)
        {
            if (values[i].Keyword == CssWideKeyword.None)
            {
                own[names[i]] = values[i].Tokens;
            }
        }

        bool root = parent is null;
        var nodes = new Dictionary<string, CycleNode>(StringComparer.Ordinal);
        var walk = new Stack<CycleNode>();

        CycleNode Visit(string name)
        {
            if (!nodes.TryGetValue(name, out CycleNode? node))
            {
                node = new CycleNode { Name = name, Typed = registry.TryGet(name, out RegisteredProperty? rp) && !rp!.IsUniversal };
                nodes.Add(name, node);
                walk.Push(node);
            }

            return node;
        }

        foreach (string name in roots)
        {
            Visit(name);
        }

        while (walk.TryPop(out CycleNode? node))
        {
            if (own.TryGetValue(node.Name, out ComponentValueList tokens))
            {
                node.Units = UsesUnitOf(tokens, fontSize, root);
                foreach (string name in VarNames(tokens))
                {
                    (Visit(name).Readers ??= []).Add(node);
                }
            }
            else if (!node.Typed && parent is not null && parent.Custom.Values.TryGetValue(node.Name, out string? text))
            {
                // An inherited unregistered property is its text, and its units are read where it is used.
                node.Units = UsesUnitOf(CssTree.ParseComponentValueList(text).Values, fontSize, root);
            }
        }

        // Text carries its units to whatever reads it; a typed property that reads them is in the cycle, and so is every reader of one.
        var units = new Stack<CycleNode>();
        foreach (CycleNode node in nodes.Values)
        {
            if (node.Units)
            {
                units.Push(node);
            }
        }

        var cyclic = new Stack<CycleNode>();
        while (units.TryPop(out CycleNode? node))
        {
            if (node.Typed)
            {
                // A typed property that is not declared here already holds a computed value.
                if (own.ContainsKey(node.Name))
                {
                    node.Cyclic = true;
                    cyclic.Push(node);
                }

                continue;
            }

            foreach (CycleNode reader in node.Readers ?? [])
            {
                if (!reader.Units)
                {
                    reader.Units = true;
                    units.Push(reader);
                }
            }
        }

        while (cyclic.TryPop(out CycleNode? node))
        {
            (found ??= new HashSet<string>(StringComparer.Ordinal)).Add(node.Name);
            foreach (CycleNode reader in node.Readers ?? [])
            {
                if (!reader.Cyclic)
                {
                    reader.Cyclic = true;
                    cyclic.Push(reader);
                }
            }
        }
    }

    // Every custom property a value names in var(), those of fallbacks included.
    private static List<string> VarNames(ComponentValueList value)
    {
        var names = new List<string>();
        TokenRange r = TokenRange.Of(value);
        for (int i = r.From; i < r.To; i++)
        {
            if (!r.IsFunction(i, "var"))
            {
                continue;
            }

            TokenRange inner = r.Inner(i).Trim();
            if (!inner.IsEmpty && inner.Kind(inner.From) == CssTokenKind.Ident && inner.IdentString(inner.From) is { } name && name.StartsWith("--", StringComparison.Ordinal))
            {
                names.Add(name);
            }
        }

        return names;
    }

    // Every font-* property but font-size, whose units are resolved where the size is computed.
    private static readonly bool[] TakesParentFontUnits = FontPropertiesButSize();

    private static bool[] FontPropertiesButSize()
    {
        var of = new bool[PropertyIds.Count];
        for (int i = 0; i < of.Length; i++)
        {
            of[i] = i != PropertyIds.FontSize && PropertyIds.Info[i].Name.StartsWith("font-", StringComparison.Ordinal);
        }

        return of;
    }

    /// <summary>Whether the declaration reads the parent's font: a font-relative unit in a <c>font-*</c> property other than <c>font-size</c>.</summary>
    internal static bool ReadsParentFont(int slot, StyleValue value) =>
        // An initial value has no tokens.
        TakesParentFontUnits[slot] && !value.IsInitial && value.Tokens.TryGetBounds(out _, out _, out _) && UsesUnitOf(value.Tokens, fontSize: true, root: false);

    // What a root element's font-* units are of: the initial font (CSS Values 4 section 6.1.1).
    private LengthContext InitialFontLengths()
    {
        LengthContext context = BaseLength with { FontSize = 16, RootFontSize = 16 };
        return Basis.FontMetrics is { } fonts ? fonts.Apply(in context, null, 16) : context;
    }

    // The units that are computed from what is being computed: for font-size every font-relative unit of the element, for line-height lh. On the
    // root element the root-relative ones are its own as well.
    private static bool UsesUnitOf(ComponentValueList value, bool fontSize, bool root)
    {
        TokenRange t = TokenRange.Of(value);
        for (int i = t.From; i < t.To; i++)
        {
            if (t.Kind(i) == CssTokenKind.Dimension && t.TryUnit(i, out CssUnit unit) && CssUnits.IsFontRelative(unit))
            {
                string name = CssUnits.GetName(unit);
                if ((root || name[0] != 'r') && (fontSize || name.EndsWith("lh", StringComparison.Ordinal)))
                {
                    return true;
                }
            }
        }

        return false;
    }
}

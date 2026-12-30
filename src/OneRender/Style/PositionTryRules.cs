using OneRender.Style;
using RecursiveAI.OneHtml.Css;

namespace OneRender.Style;

/// <summary>The declarations of one <c>@position-try</c> rule (CSS Anchor Positioning 1 §6.4).</summary>
internal sealed class PositionTryRule
{
    // What the rule says for each writing mode and direction it has been asked for, and the properties it reverts there.
    private readonly Reading?[] _readings = new Reading?[WritingPairs];
    private readonly PropertyId[]?[] _reverted = new PropertyId[]?[WritingPairs];

    private const int WritingPairs = 16;

    public PositionTryRule(string name, List<(string Property, string Value)> declarations)
    {
        Name = name;
        Declarations = declarations;
    }

    public string Name { get; }

    public List<(string Property, string Value)> Declarations { get; }

    /// <summary>Whether a declaration reads a custom property, so that what the rule says differs from box to box.</summary>
    public bool UsesVar => _usesVar ??= Declarations.Exists(static d => d.Value.Contains("var(", StringComparison.OrdinalIgnoreCase));

    private bool? _usesVar;

    /// <summary>Whether a declaration says <c>revert</c>.</summary>
    public bool RevertsAny => _revertsAny ??= Declarations.Exists(static d => d.Value.AsSpan().Trim().Equals("revert", StringComparison.OrdinalIgnoreCase));

    private bool? _revertsAny;

    private const int MaxSubstituted = 4096;

    // CSS Variables 1 section 3, for one value against the computed custom properties of the box, which hold no var() of their own. Null
    // when a name has neither a value nor a fallback, or the result would be too long.
    private static string? Substitute(string value, IReadOnlyDictionary<string, string>? custom, int depth)
    {
        int at = value.IndexOf("var(", StringComparison.OrdinalIgnoreCase);
        if (at < 0)
        {
            return value;
        }

        int open = 1, comma = -1, i = at + 4;
        for (; i < value.Length; i++)
        {
            char ch = value[i];
            open += ch == '(' ? 1 : ch == ')' ? -1 : 0;
            if (open == 0)
            {
                break;
            }

            if (ch == ',' && open == 1 && comma < 0)
            {
                comma = i;
            }
        }

        if (depth >= 16 || value.Length > MaxSubstituted)
        {
            return null;
        }

        string name = value[(at + 4)..(comma < 0 ? i : comma)].Trim();
        string? found = custom is not null && custom.TryGetValue(name, out string? v) ? v
            : comma >= 0 ? value[(comma + 1)..i].Trim()
            : null;
        return found is null ? null : Substitute(string.Concat(value.AsSpan(0, at), found, i < value.Length ? value.AsSpan(i + 1) : default), custom, depth + 1);
    }

    /// <summary>The rule as read for one writing mode and direction.</summary>
    internal sealed class Reading(StyleDeclaration declaration, List<PropertyId> unset)
    {
        public StyleDeclaration.Source Source { get; } = new() { Declaration = declaration };

        /// <summary>Whether the rule declared <paramref name="id"/>.</summary>
        public bool Declares(PropertyId id) => declaration.Get(id, out _) != ValueOrigin.Unset || unset.Contains(id);
    }

    private static int Pair(WritingModeKind mode, bool rtl) => (((int)mode * 2) + (rtl ? 1 : 0)) % WritingPairs;

    /// <summary>The declarations for a box; logical property names are turned into physical ones for its writing mode and direction. Kept,
    /// unless the rule reads custom properties.</summary>
    public Reading Read(WritingModeKind mode, bool rtl, IReadOnlyDictionary<string, string>? custom = null)
    {
        if (!UsesVar && _readings[Pair(mode, rtl)] is { } kept)
        {
            return kept;
        }

        var d = new StyleDeclaration();
        var unset = new List<PropertyId>();
        foreach ((string prop, string value) in Declarations)
        {
            string physical = PhysicalName(prop, mode, rtl);
            if (UsesVar && Substitute(value, custom, 0) is var replaced && !ReferenceEquals(replaced, value))
            {
                // Invalid at computed-value time reads as unset (CSS Variables 1 section 3.1).
                if (replaced is null || !d.TrySet(physical, replaced))
                {
                    NoteUnset(unset, physical);
                }

                continue;
            }

            // The option's declarations form an origin of their own above the author's (CSS Anchor Positioning 1 §6.4), so rolling
            // back one layer of it leaves the author's value, and `revert` goes back past the whole author origin (CSS Cascade 5 §7.3).
            ReadOnlySpan<char> keyword = value.AsSpan().Trim();
            if (keyword.Equals("revert-layer", StringComparison.OrdinalIgnoreCase) || keyword.Equals("revert-rule", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (keyword.Equals("revert", StringComparison.OrdinalIgnoreCase))
            {
                NoteUnset(unset, physical);

                continue;
            }

            d.TrySet(physical, value);
            if (value.AsSpan().Trim().Equals("unset", StringComparison.OrdinalIgnoreCase))
            {
                // A declared `unset` reads as not declared in the source, but it does remove what the base style set (§6.4: it is a
                // declaration like any other), so the ids it names are kept apart.
                NoteUnset(unset, physical);
            }
        }

        var reading = new Reading(d, unset);
        if (!UsesVar)
        {
            _readings[Pair(mode, rtl)] = reading;
        }

        return reading;
    }

    /// <summary>The properties the rule says <c>revert</c> for, in a writing mode and direction.</summary>
    public PropertyId[] Reverted(WritingModeKind mode, bool rtl)
    {
        if (_reverted[Pair(mode, rtl)] is { } kept)
        {
            return kept;
        }

        var ids = new List<PropertyId>();
        foreach ((string prop, string value) in Declarations)
        {
            if (value.AsSpan().Trim().Equals("revert", StringComparison.OrdinalIgnoreCase))
            {
                NoteUnset(ids, PhysicalName(prop, mode, rtl));
            }
        }

        return _reverted[Pair(mode, rtl)] = [.. ids];
    }

    private static void NoteUnset(List<PropertyId> ids, string name)
    {
        switch (name.ToLowerInvariant())
        {
            case "inset":
                ids.Add(PropertyId.Top);
                ids.Add(PropertyId.Right);
                ids.Add(PropertyId.Bottom);
                ids.Add(PropertyId.Left);
                return;
            case "margin":
                ids.Add(PropertyId.MarginTop);
                ids.Add(PropertyId.MarginRight);
                ids.Add(PropertyId.MarginBottom);
                ids.Add(PropertyId.MarginLeft);
                return;
        }

        if (Properties.TryGet(name, out PropertyId id))
        {
            ids.Add(id);
        }
    }

    // CSS Logical Properties 1 with Writing Modes 4 section 6.4: which side and size each flow-relative name stands for.
    private static string PhysicalName(string name, WritingModeKind mode, bool rtl)
    {
        string n = name.ToLowerInvariant();
        bool vertical = mode != WritingModeKind.HorizontalTb;
        string start, end, blockStart, blockEnd;
        if (!vertical)
        {
            (start, end) = rtl ? ("right", "left") : ("left", "right");
            (blockStart, blockEnd) = ("top", "bottom");
        }
        else
        {
            (start, end) = rtl != (mode == WritingModeKind.SidewaysLr) ? ("bottom", "top") : ("top", "bottom");
            (blockStart, blockEnd) = mode is WritingModeKind.VerticalRl or WritingModeKind.SidewaysRl ? ("right", "left") : ("left", "right");
        }

        string inline = vertical ? "height" : "width", block = vertical ? "width" : "height";
        switch (n)
        {
            case "inset-block-start": return blockStart;
            case "inset-block-end": return blockEnd;
            case "inset-inline-start": return start;
            case "inset-inline-end": return end;
            case "margin-block-start": return "margin-" + blockStart;
            case "margin-block-end": return "margin-" + blockEnd;
            case "margin-inline-start": return "margin-" + start;
            case "margin-inline-end": return "margin-" + end;
            case "inline-size": return inline;
            case "block-size": return block;
            case "min-inline-size": return "min-" + inline;
            case "min-block-size": return "min-" + block;
            case "max-inline-size": return "max-" + inline;
            case "max-block-size": return "max-" + block;
            default: return n;
        }
    }
}

// The order in which cascade layers were first named (CSS Cascade 5 §6.4.3). A layer's rank is the position of each of its segments among
// their siblings; where a rank ends, the rules are outside any further layer and come after all of them.
internal sealed class LayerOrder
{
    private const int MaxLayers = 1024, MaxSegments = 16;
    private readonly Dictionary<string, int> _order = new(StringComparer.Ordinal);
    private int _anonymous;

    public (int[] Rank, string Path) Enter(int[] rank, string path, string name)
    {
        if (name.Length == 0)
        {
            name = " " + _anonymous++;
        }

        // Segment by segment, so that a name of very many dots costs no more than the depth kept.
        for (int at = 0; at <= name.Length && rank.Length < MaxSegments;)
        {
            int dot = name.IndexOf('.', at);
            int end = dot < 0 ? name.Length : dot;
            path = string.Concat(path, ".", name.AsSpan(at, end - at));
            at = end + 1;
            if (!_order.TryGetValue(path, out int order))
            {
                order = _order.Count;
                if (order < MaxLayers)
                {
                    _order.Add(path, order);
                }
            }

            rank = [.. rank, order];
        }

        return (rank, path);
    }

    public static int Compare(int[] a, int[] b)
    {
        for (int i = 0; i < Math.Max(a.Length, b.Length); i++)
        {
            int x = i < a.Length ? a[i] : int.MaxValue, y = i < b.Length ? b[i] : int.MaxValue;
            if (x != y)
            {
                return x.CompareTo(y);
            }
        }

        return 0;
    }
}

/// <summary>The <c>@position-try</c> rules of a document, by name (a later rule of the same name wins, as with <c>@keyframes</c>).</summary>
internal sealed class PositionTryRules
{
    private const int MaxRules = 4096;
    private const int MaxRuleDepth = 32;
    private const int MaxDeclarations = 256;

    private readonly Dictionary<string, PositionTryRule> _rules = new(StringComparer.Ordinal);

    public int Count => _rules.Count;

    public bool TryGet(string name, out PositionTryRule rule) => _rules.TryGetValue(name, out rule!);

    /// <summary>The names whose rule came, went or declares something else; null when there are none.</summary>
    public static HashSet<string>? ChangedNames(PositionTryRules? was, PositionTryRules? now)
    {
        HashSet<string>? changed = null;
        if (was is not null)
        {
            foreach ((string name, PositionTryRule rule) in was._rules)
            {
                if (now is null || !now.TryGet(name, out PositionTryRule other) || !System.Linq.Enumerable.SequenceEqual(rule.Declarations, other.Declarations))
                {
                    (changed ??= new HashSet<string>(StringComparer.Ordinal)).Add(name);
                }
            }
        }

        if (now is not null)
        {
            foreach (string name in now._rules.Keys)
            {
                if (was is null || !was._rules.ContainsKey(name))
                {
                    (changed ??= new HashSet<string>(StringComparer.Ordinal)).Add(name);
                }
            }
        }

        return changed;
    }

    /// <summary>Reads the rules of a document's sheets; groups whose media condition fails are skipped. Null when there are none.</summary>
    public static PositionTryRules? Scan(DocumentStyles styles, MediaFeatures media, CancellationToken cancellationToken)
    {
        PositionTryRules? result = null;
        bool any = false;
        foreach (StyleSheetInfo info in styles.Sheets)
        {
            any |= info.Sheet.Mentions("position-try");
        }

        if (!any)
        {
            return null;
        }

        var layers = new LayerOrder();
        var ranks = new Dictionary<string, int[]>(StringComparer.Ordinal);
        var stack = new Stack<(IEnumerator<CssNode> Rules, int[] Layer, string Path)>();
        foreach (StyleSheetInfo info in styles.Sheets)
        {
            // Most pages have no such rule, and walking every sheet for one reads each media query again.
            if (!info.Sheet.Mentions("position-try") && !info.Sheet.Mentions("@layer"))
            {
                continue;
            }

            stack.Push((((IEnumerable<CssNode>)info.Sheet.Rules).GetEnumerator(), [], string.Empty));
            while (stack.Count > 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                (IEnumerator<CssNode> rules, int[] layer, string path) = stack.Peek();
                if (!rules.MoveNext())
                {
                    rules.Dispose();
                    stack.Pop();
                    continue;
                }

                CssNode node = rules.Current;
                if (node.Kind != CssNodeKind.AtRule)
                {
                    continue;
                }

                if (node.AtRuleKind == AtRuleKind.Media)
                {
                    if (node.HasBlock && stack.Count < MaxRuleDepth && MediaQueryList.Parse(node.Prelude.Trimmed()).Matches(media))
                    {
                        stack.Push((node.Rules.GetEnumerator(), layer, path));
                    }

                    continue;
                }

                if (node.AtRuleKind == AtRuleKind.Layer)
                {
                    string names = node.PreludeText.Trim().ToString();
                    if (node.HasBlock)
                    {
                        if (stack.Count < MaxRuleDepth)
                        {
                            (int[] inner, string innerPath) = layers.Enter(layer, path, names);
                            stack.Push((node.Rules.GetEnumerator(), inner, innerPath));
                        }
                    }
                    else
                    {
                        foreach (string one in names.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                        {
                            layers.Enter(layer, path, one);
                        }
                    }

                    continue;
                }

                if (node.AtRuleKind == AtRuleKind.Supports)
                {
                    if (node.HasBlock && stack.Count < MaxRuleDepth && HtmlPage.SupportsHolds(node))
                    {
                        stack.Push((node.Rules.GetEnumerator(), layer, path));
                    }

                    continue;
                }

                if (node.AtRuleKind != AtRuleKind.Unknown || !node.NameEqualsIgnoreCase("position-try"))
                {
                    continue;
                }

                string name = node.PreludeText.Trim().ToString();
                if (name.Length < 3 || name[0] != '-' || name[1] != '-')
                {
                    continue;
                }

                result ??= new PositionTryRules();
                if (result._rules.Count >= MaxRules)
                {
                    continue;
                }

                var decls = new List<(string, string)>();
                foreach (CssNode d in node.Declarations)
                {
                    if (decls.Count >= MaxDeclarations)
                    {
                        break;
                    }

                    // 6.4: !important makes the property invalid, but not the rule.
                    if (d.IsImportant)
                    {
                        continue;
                    }

                    decls.Add((d.Name, d.ValueText.Trim().ToString()));
                }

                // A rule in a later layer, or in none, wins over one in an earlier layer; within a layer the last one wins (CSS Cascade 5 §6.4.1).
                if (!ranks.TryGetValue(name, out int[]? held) || LayerOrder.Compare(layer, held) >= 0)
                {
                    ranks[name] = layer;
                    result._rules[name] = new PositionTryRule(name, decls);
                }
            }
        }

        return result;
    }
}

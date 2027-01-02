using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Runtime;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Selectors;

namespace RecursiveAI.OneHtml.Css;

/// <summary>A declaration competing for a property, with the cascade keys that order it (CSS Cascade 5 §6.1).</summary>
internal struct Cand
{
    public StyleValue? V;
    public StyleRule? Rule;

    /// <summary>Origin and importance tier, element-attached flag, layer: the part of the sort that precedes specificity.</summary>
    public long K1;

    /// <summary>Specificity packed as A, B, C of 20 bits each.</summary>
    public long K2;

    /// <summary>Scope proximity, negated so that the nearer root wins; a rule without a scoping root is infinitely far (CSS Cascade 6 section 3.5).</summary>
    public int Near;

    /// <summary>Order of appearance: rule order, then position in the rule.</summary>
    public long K3;

    public readonly int Tier => (int)(K1 >> TierShift);

    /// <summary>Bit of the tier field: below it, 20 bits of tree context (CSS Cascade 5 §6.1), the element-attached flag and the layer.</summary>
    public const int TierShift = 54;

    public readonly bool IsElementAttached => (K1 & (1L << 33)) != 0;

    public readonly int LayerKey => (int)(K1 & 0x7FFFFFFF);

    public static int Compare(in Cand a, in Cand b)
    {
        if (a.K1 != b.K1)
        {
            return a.K1 < b.K1 ? -1 : 1;
        }

        if (a.K2 != b.K2)
        {
            return a.K2 < b.K2 ? -1 : 1;
        }

        if (a.Near != b.Near)
        {
            return a.Near < b.Near ? -1 : 1;
        }

        return a.K3 < b.K3 ? -1 : a.K3 > b.K3 ? 1 : 0;
    }
}

/// <summary>Per-thread working storage for one element's cascade.</summary>
internal sealed class CascadeScratch
{
    /// <summary>Whether a value offered holds a substitution, and whether one is or became a rollback keyword: else neither pass has work.</summary>
    public bool MaySubstitute, MayRollBack;

    public readonly Cand[] Best = new Cand[PropertyIds.Count];
    public readonly int[] Stamp = new int[PropertyIds.Count];
    public int Epoch;

    /// <summary>True while a starting style is cascaded, when the rules of <c>@starting-style</c> apply.</summary>
    public bool Starting;

    /// <summary>Set when such a rule applied.</summary>
    public bool SawStarting;

    /// <summary>True while the style is cascaded as if no author-origin rules were there, which is what <c>revert</c> in a keyframe stands for.</summary>
    public bool NoAuthor;
    public readonly List<int> Touched = [];

    /// <summary>The element's custom properties as a substitution that looks for a CSS-wide keyword reads them; null until one does.</summary>
    public IReadOnlyDictionary<string, string>? KeywordCustom;

    /// <summary>The custom properties declared for the element being cascaded; empty it with <see cref="ClearCustom"/>.</summary>
    public Dictionary<string, Cand> Custom = new(StringComparer.Ordinal);

    /// <summary>The bucket table size up to which emptying <see cref="Custom"/> is cheaper than making another one.</summary>
    internal const int KeptCustomCapacity = 512;

    /// <summary>For a rule that matched through <c>::part()</c>: the host its selector matched. An <c>attr()</c> in such a rule reads the host's attribute (CSS Values 5 section 8.7).</summary>
    public readonly Dictionary<int, int> AttrHost = [];
    public readonly List<RuleSel> Candidates = [];

    /// <summary>The rule index buckets that hold the current element's candidates.</summary>
    public readonly List<List<RuleSel>> Buckets = [];
    public readonly List<RuleSel> Matched = [];
    public readonly List<RuleSel> DynamicMatched = [];

    /// <summary>The count of the element being cascaded, when the work is limited.</summary>
    public MatchMeter? Meter;
    public readonly List<(StyleRule Rule, long Spec)> Sources = [];
    public int[] RuleStamp = [];
    public int[] RuleSlot = [];

    /// <summary>By rule id, the distance to the scoping root of a matched rule inside <c>@scope</c>.</summary>
    public int[] RuleHops = [];

    /// <summary>A matched rule is inside <c>@scope</c>, so equal sources can still differ in what wins.</summary>
    public bool Scoped;

    /// <summary>The context ranks of the matched rules of shadow trees' sheets, by rule id: the lowest and the highest.</summary>
    public int[] RankLo = [], RankHi = [];

    /// <summary>The ranks of the rules that matched from another tree than the element's, by rule id.</summary>
    public readonly Dictionary<int, (int Lo, int Hi)> CrossRanks = [];

    /// <summary>Whether a matched rule counts for another context than the element's.</summary>
    public bool MixedRanks;
    public int RuleEpoch;

    /// <summary>The custom properties of the element being cascaded when already known from the rules that declare them; <see cref="Custom"/> then stays empty.</summary>
    public CustomWinners? Winners;

    /// <summary>Whether to remember the custom properties found for the element being cascaded, under <see cref="WinnersHash"/>.</summary>
    public bool RememberWinners;

    public int WinnersHash;

    /// <summary>The options of the cascade being run: its container queries read sizes and ancestor styles through them.</summary>
    public SelectorMatchOptions? Options;

    /// <summary>True while a pseudo-element is cascaded: its originating element can be its query container.</summary>
    public bool ContainerInclusive;

    /// <summary>The answers of container conditions already evaluated for the element being cascaded.</summary>
    public readonly Dictionary<ContainerCondition, bool> CondMemo = new(ReferenceEqualityComparer.Instance);

    /// <summary>The rank of the tree the element being cascaded is in (see <see cref="RuleDatabase.ContextRanks"/>); element-attached declarations belong to it.</summary>
    public int ElCtx;

    /// <summary>Candidates and matches of the shadow-scoped passes (<c>:host</c>, <c>::slotted()</c>, <c>::part()</c>).</summary>
    public readonly List<RuleSel> Extra = [];
    public readonly List<RuleSel> ExtraMatched = [];

    /// <summary>Reused buffers for the key of the style being finished, so finding an existing shared style allocates nothing.</summary>
    public readonly int[] KeyIds = new int[PropertyIds.Count];

    public readonly StyleValue[] KeyVals = new StyleValue[PropertyIds.Count];
    public string[] KeyCNames = new string[8];
    public StyleValue[] KeyCVals = new StyleValue[8];

    /// <summary>
    /// The candidates of the current element grouped by cascade slot (and by custom property name), built the first time a
    /// rollback needs them. Without it every rolled-back property re-reads every declaration of every source, which for
    /// <c>all: revert-layer</c> repeated in many rules is properties times declarations.
    /// </summary>
    public Dictionary<int, List<Cand>>? SlotBuckets;
    public Dictionary<string, List<Cand>>? CustomBuckets;
    public int BucketMode = -1;

    // Lists and exclusions kept between rollbacks, so a rolled-back cascade allocates nothing once they have grown.
    public readonly List<List<Cand>> ListPool = [];
    public int ListsInUse;
    public readonly Exclusions Ex = new();
    public readonly List<string> DropKeys = [];
    public readonly List<KeyValuePair<string, Cand>> ReplaceKeys = [];

    public List<Cand> TakeList()
    {
        if (ListsInUse == ListPool.Count)
        {
            ListPool.Add([]);
        }

        List<Cand> l = ListPool[ListsInUse++];
        l.Clear();
        return l;
    }

    /// <summary>Lets go of what the thread's last engine put here: a slot no later element writes would keep its document's sheets.</summary>
    public void Forget()
    {
        Array.Clear(Best);
        Array.Clear(KeyVals);
        Array.Clear(KeyCVals);
        Custom.Clear();
        Candidates.Clear();
        Buckets.Clear();
        Matched.Clear();
        DynamicMatched.Clear();
        Sources.Clear();
        CondMemo.Clear();
        Extra.Clear();
        ExtraMatched.Clear();
        SlotBuckets = null;
        CustomBuckets = null;
        BucketMode = -1;
        ListPool.Clear();
        ListsInUse = 0;
        ReplaceKeys.Clear();
        Array.Clear(_declaredValues);
        Array.Clear(_declaredRules);
        Winners = null;
        Options = null;
    }

    public bool Has(int id) => Stamp[id] == Epoch;

    /// <summary>
    /// Empties <see cref="Custom"/>. Clearing a dictionary zeroes its whole bucket table, which stays as large as the largest set it ever held
    /// (thousands of names on a root element with design tokens), so a large one that the last element barely used is dropped instead.
    /// </summary>
    public void ClearCustom()
    {
        int used = Custom.Count;
        if (used == 0)
        {
            return;
        }

        int capacity = Custom.EnsureCapacity(0);
        if (capacity > KeptCustomCapacity && used < capacity / 8)
        {
            Custom = new Dictionary<string, Cand>(StringComparer.Ordinal);
        }
        else
        {
            Custom.Clear();
        }
    }

    private string[] _seenNames = [];
    private string[] _sortedNames = [];
    private int _seenCount;

    // For each ordinal position, the position in Custom's own order of the name that sorts there.
    private int[] _order = [];
    private StyleValue[] _declaredValues = [];
    private StyleRule?[] _declaredRules = [];
    private string[]? _copiedInto;

    /// <summary>
    /// Puts the custom property names of the element in <see cref="KeyCNames"/> in ordinal order; <see cref="SortedCustom"/> then gives what
    /// won for each. Neighbouring elements mostly declare the same names in the same order (a utility framework declares dozens on
    /// <c>*</c>), so the last answer is kept: no name is compared or looked up again.
    /// </summary>
    public void SortCustomNames()
    {
        int n = Custom.Count;
        if (_seenNames.Length < n)
        {
            _seenNames = new string[n * 2];
            _sortedNames = new string[n * 2];
            _order = new int[n * 2];
            _declaredValues = new StyleValue[n * 2];
            _declaredRules = new StyleRule?[n * 2];
            _seenCount = 0;
        }

        bool same = n == _seenCount;
        int at = 0;
        foreach (KeyValuePair<string, Cand> kv in Custom)
        {
            if (!same || !ReferenceEquals(_seenNames[at], kv.Key))
            {
                same = false;
                _seenNames[at] = kv.Key;
            }

            _declaredValues[at] = kv.Value.V!;
            _declaredRules[at] = kv.Value.Rule;
            at++;
        }

        if (!same)
        {
            _seenCount = n;
            Array.Copy(_seenNames, _sortedNames, n);
            for (int i = 0; i < n; i++)
            {
                _order[i] = i;
            }

            StyleEngine.SortNames(_sortedNames, _order, n);
        }

        if (!same || !ReferenceEquals(_copiedInto, KeyCNames))
        {
            Array.Copy(_sortedNames, KeyCNames, n);
            _copiedInto = KeyCNames;
        }
    }

    /// <summary>The value and rule that won for <c>KeyCNames[i]</c>, after <see cref="SortCustomNames"/>.</summary>
    public (StyleValue Value, StyleRule? Rule) SortedCustom(int i)
    {
        int at = _order[i];
        return (_declaredValues[at], _declaredRules[at]);
    }
}

/// <summary>Which rules are set aside when a rolled-back cascade is evaluated again (CSS Cascade 5 §7.3 and §7.4).</summary>
internal sealed class Exclusions
{
    public int OriginClasses;
    public int AttachedClasses;
    public readonly List<(int Tier, int LayerKey)> Layers = [];
    public readonly List<(int Class, int NormalRank)> LayerCuts = [];
    public LayerTree? Tree;
    public readonly List<StyleRule> Rules = [];
    // The !important declarations among those a revert-rule set aside.
    public readonly List<Cand> ImportantReverts = [];

    public void Reset()
    {
        OriginClasses = 0;
        AttachedClasses = 0;
        Layers.Clear();
        LayerCuts.Clear();
        Tree = null;
        Rules.Clear();
        ImportantReverts.Clear();
    }

    // CSS Cascade 5 section 7.3: revert-layer rolls back to the earlier layers at both importances, so it lands again on an !important
    // revert-rule of an earlier layer that had rolled back to it. Such a cycle leaves the property unset.
    public bool ReturnsToImportantRevert(in Cand layer)
    {
        foreach (Cand c in ImportantReverts)
        {
            if (ClassOf(c.Tier) == ClassOf(layer.Tier) && NormalRank(c) < NormalRank(layer))
            {
                return true;
            }
        }

        return false;
    }

    public int NormalRank(in Cand c)
    {
        bool important = c.Tier >= 4;
        StyleOrigin o = ClassOf(c.Tier) == 0 ? StyleOrigin.UserAgent : ClassOf(c.Tier) == 1 ? StyleOrigin.User : StyleOrigin.Author;
        return important ? Tree!.MaxRank(o) - c.LayerKey : c.LayerKey;
    }

    public static int ClassOf(int tier) => tier is 0 or 6 ? 0 : tier is 1 or 5 ? 1 : 2;

    public bool Excludes(in Cand c)
    {
        if (((OriginClasses | (c.IsElementAttached ? AttachedClasses : 0)) & (1 << ClassOf(c.Tier))) != 0)
        {
            return true;
        }

        foreach ((int tier, int layerKey) in Layers)
        {
            if (c.Tier == tier && c.LayerKey == layerKey)
            {
                return true;
            }
        }

        // revert-layer in a layered origin: the current layer and every later layer go, at both importances
        // (CSS Cascade 5 §7.3.5: "or between its normal and important levels").
        foreach ((int cls, int cut) in LayerCuts)
        {
            if (!c.IsElementAttached && c.Tier is >= 0 and <= 6 && c.Tier != 2 && ClassOf(c.Tier) == cls && NormalRank(c) >= cut)
            {
                return true;
            }
        }

        foreach (StyleRule r in Rules)
        {
            if (ReferenceEquals(c.Rule, r))
            {
                return true;
            }
        }

        return false;
    }
}

/// <summary>Computes and shares element styles for one document, rule database and media state.</summary>
internal sealed partial class StyleEngine
{
    // The parses of var() substitution results, which repeat from element to element.
    private readonly BoundedCache<string, CssTree> _substituted;

    // Computed forms of registered property values, for the registry.
    private readonly BoundedCache<(string Syntax, string Text, LengthContext Context), string?> _computedValues;

    // Custom property sets by what they were computed from, with the context registered values were computed against.
    private readonly BoundedCache<CustomKey, (CustomProps Result, LengthContext? Context)> _custom;

    [ThreadStatic]
    private static ScratchSlot? t_scratch;

    // A thread's working storage, with the engines that used it last. What is in it reaches that engine's rules and document, so the thread
    // holds it only through the engine: it goes when the engine goes, and another engine takes it over while both are there. There are two,
    // because a restyle after a sheet changed asks the old engine and the new one about each element in turn.
    private sealed class ScratchSlot
    {
        private DependentHandle _handle;
        private DependentHandle _earlier;

        ~ScratchSlot()
        {
            _handle.Dispose();
            _earlier.Dispose();
        }

        public CascadeScratch For(StyleEngine engine)
        {
            (object? owner, object? held) = _handle.IsAllocated ? _handle.TargetAndDependent : default;
            if (ReferenceEquals(owner, engine))
            {
                return (CascadeScratch)held!;
            }

            (owner, held) = _earlier.IsAllocated ? _earlier.TargetAndDependent : default;
            (_handle, _earlier) = (_earlier, _handle);
            if (ReferenceEquals(owner, engine))
            {
                return (CascadeScratch)held!;
            }

            CascadeScratch s = held as CascadeScratch ?? new CascadeScratch();
            s.Forget();
            int rules = engine.Db.NextRuleId;
            if (s.RuleStamp.Length < rules)
            {
                // With room to grow: sheets arrive one by one, and each brings an engine with a few rules more.
                rules = (int)System.Numerics.BitOperations.RoundUpToPowerOf2((uint)rules);
                s.RuleStamp = new int[rules];
                s.RankLo = new int[rules];
                s.RankHi = new int[rules];
                s.RuleSlot = new int[rules];
                s.RuleHops = new int[rules];
                s.RuleEpoch = 0;
            }

            _handle.Dispose();
            _handle = new DependentHandle(engine, s);
            return s;
        }
    }

    private static readonly StyleValue?[] NoInherited = new StyleValue?[PropertyIds.InheritedIds.Length];

    private readonly SharedStyles _styles;
    private readonly KnownStyles? _known;

    // The rules of style attributes and presentational hints by their text, held for as long as an element or a style uses one (a style's
    // values refer back to their rule), so elements written alike share a style. Texts that give no rule are remembered apart.
    private readonly WeakCache<string, StyleRule> _inlineRules = new(StringComparer.Ordinal);
    private readonly BoundedCache<string, bool> _noRule = new(1024, StringComparer.Ordinal);
    private readonly CssParseOptions _parse;
    private readonly DeclarationValidator? _validator;
    // Shared with the engines this one follows or is followed by, so ids stay unique among styles kept across a change of rules.
    private readonly StrongBox<int> _styleCounter;

    // The styles numbered up to here were made by engines before this one, from their rules.
    private readonly int _stylesBefore;
    private readonly RollbackCache _rollbacks;

    // The presentational-hint rule and the style-attribute rule of each element. A document never changes, so each is found once
    // per element; the engine is shared between a document and the edited documents restyled from it, hence one table per document.
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<Document, InlineRules> _inline = new();

    private sealed class InlineRules(int count)
    {
        public readonly NodeSlots<StyleRule?> Hints = new(count);
        public readonly NodeSlots<StyleRule?> Styles = new(count);

        /// <summary>Bit 1: the hints of the element are done; bit 2: its style attribute is.</summary>
        public readonly NodeSlots<int> State = new(count);

        /// <summary>Where the rule database's shadow trees are in this document, when it is not the one that was gathered. Set before the document is styled.</summary>
        public TreeFrame? Frame;
    }

    /// <summary>An engine for one document and rule database; <paramref name="earlier"/> is the engine whose styles the new one's are mixed with, if any.</summary>
    public StyleEngine(Document doc, StyleContext context, RuleDatabase db, StyleSourceOptions options, StyleEngine? earlier = null)
    {
        _styleCounter = earlier?._styleCounter ?? new StrongBox<int>();
        _stylesBefore = _styleCounter.Value;
        _rollbacks = earlier?._rollbacks ?? new RollbackCache();
        Doc = doc;
        Context = context;
        Db = db;
        ConditionsReadMedia = earlier?.ConditionsReadMedia ?? false;
        _parse = options.ParseOptions ?? CssParseOptions.Default;
        _validator = options.DeclarationValidator;
        LengthContext baseLength = context.CreateLengthContext();
        if (options.FontMetrics is { } fonts)
        {
            baseLength = fonts.Apply(in baseLength, null, 16);
        }

        // A change of the sheets makes a new engine. What depends on text alone goes on with it; the custom property sets do not, since they are made of
        // one engine's parent sets and declarations, and would keep the old sheets alive.
        bool carry = earlier is not null && earlier._substituted.Capacity == options.ValueCacheCapacity;
        _substituted = carry ? earlier!._substituted : new(options.ValueCacheCapacity, StringComparer.Ordinal);
        _computedValues = carry ? earlier!._computedValues : new(options.ValueCacheCapacity);
        _custom = new(options.ValueCacheCapacity);
        _styles = new(options.ValueCacheCapacity);
        _known = options.ValueCacheCapacity == 0 ? null : new(options.ValueCacheCapacity);
        _winners = new(options.ValueCacheCapacity);
        Basis = new StyleBasis(baseLength, PropertyRegistry.Create(context.RegisteredProperties, db.PropertyRules, baseLength, _computedValues), context, PageColorScheme.Of(doc)) { FontMetrics = options.FontMetrics };
        RuleSummary sum = db.Summary!;
        UsesBulkCaches = sum.UsesBulkCaches;
        UsesHas = sum.UsesHas;
        UsesStructure = sum.UsesStructure;
        UsesStructureBelow = sum.UsesStructureBelow;
        StructureNeeds = sum.Needs;
    }

    /// <summary>What the rules say about the selectors they use, so the rules shared by every document are inspected once.</summary>
    internal sealed class RuleSummary
    {
        public bool UsesBulkCaches;
        public bool UsesHas;
        public bool UsesStructure;
        public bool UsesStructureBelow;
        public StructureNeeds Needs;

        public RuleSummary Clone() => new()
        {
            UsesBulkCaches = UsesBulkCaches,
            UsesHas = UsesHas,
            UsesStructure = UsesStructure,
            UsesStructureBelow = UsesStructureBelow,
            Needs = Needs,
        };

        public void Add(RuleSummary other)
        {
            UsesBulkCaches |= other.UsesBulkCaches;
            UsesHas |= other.UsesHas;
            UsesStructure |= other.UsesStructure;
            UsesStructureBelow |= other.UsesStructureBelow;
            Needs |= other.Needs;
        }
    }

    internal static RuleSummary Summarize(IReadOnlyList<StyleRule> rules, int start, RuleSummary sum)
    {
        for (int i = start; i < rules.Count; i++)
        {
            StyleRule r = rules[i];
            SelectorDependencies deps = r.Selectors!.Dependencies;
            sum.UsesHas |= (deps & SelectorDependencies.Has) != 0;
            sum.UsesStructure |= (deps & (SelectorDependencies.Structural | SelectorDependencies.SiblingCombinator | SelectorDependencies.Empty | SelectorDependencies.Has)) != 0;
            sum.UsesBulkCaches |= (deps & (SelectorDependencies.Has | SelectorDependencies.Structural | SelectorDependencies.SiblingCombinator)) != 0;
            if ((deps & PositionDeps) != 0)
            {
                foreach (ComplexSelector cs in r.Selectors.Items)
                {
                    sum.Needs |= NeedsOf(cs);
                }
            }

            if (!sum.UsesStructureBelow)
            {
                foreach (ComplexSelector cs in r.Selectors.Items)
                {
                    if (StructureReachesBelow(cs))
                    {
                        sum.UsesStructureBelow = true;
                        break;
                    }
                }
            }
        }

        return sum;
    }

    private const SelectorDependencies PositionDeps = SelectorDependencies.Structural | SelectorDependencies.SiblingCombinator | SelectorDependencies.Empty;

    // A selector like "li:last-child a" or "li + li > a" reads the position of an element it then reaches below; inserting or
    // removing a sibling changes what the descendants of the siblings match, not just what the siblings match. A position
    // test on the subject alone ("li:last-child") has no such reach. Nested selector arguments count (":is(li + li a)").
    // Which neighbours an element added, removed or moved among its siblings can change the match of (Selectors 4 sections 14 and 16): the
    // first/last/only pseudo-classes read only the end of the list, "+" the next element, and "~" and the nth-* family every element on one side.
    // Arguments of :is(), :not(), :has() and "of S" count, since they are matched on the same siblings.
    internal static StructureNeeds NeedsOf(ComplexSelector cs, bool outer = false)
    {
        StructureNeeds needs = StructureNeeds.None;
        foreach (Combinator comb in cs.Combs)
        {
            if (comb == Combinator.NextSibling)
            {
                needs |= StructureNeeds.Next;
            }
            else if (comb == Combinator.SubsequentSibling)
            {
                needs |= StructureNeeds.Later;
            }
        }

        for (int j = 0; j < cs.Compounds.Length; j++)
        {
            // An :empty that is not on the subject changes what the siblings after it and the elements below it match.
            bool nonSubject = outer || j < cs.Compounds.Length - 1;
            foreach (Simple part in cs.Compounds[j].Parts)
            {
                if (part.Kind == SimpleKind.PseudoClass)
                {
                    needs |= part.Pseudo switch
                    {
                        PseudoKind.FirstChild or PseudoKind.LastChild or PseudoKind.OnlyChild => StructureNeeds.Edge,
                        PseudoKind.FirstOfType or PseudoKind.LastOfType or PseudoKind.OnlyOfType => StructureNeeds.EdgeOfType,
                        PseudoKind.Empty => nonSubject ? StructureNeeds.Empty | StructureNeeds.EmptyReach : StructureNeeds.Empty,
                        _ => StructureNeeds.None,
                    };
                }
                else if (part.Kind == SimpleKind.Nth)
                {
                    needs |= part.Nth is NthKind.Child or NthKind.OfType ? StructureNeeds.Later : StructureNeeds.Earlier;
                }

                if (part.Sub is { } sub)
                {
                    foreach (ComplexSelector item in sub.Items)
                    {
                        needs |= NeedsOf(item, nonSubject);
                    }
                }
            }
        }

        // Where the element before a "+" or "~" reads its own place ("a + b + c", ":first-child + p"), the subject is further from
        // the change than the neighbours: every later sibling is looked at. A last or only element of a type can stand before the
        // change, with the elements that follow it, so those before are looked at too.
        for (int j = 0; j < cs.Combs.Length; j++)
        {
            if (cs.Combs[j] is not (Combinator.NextSibling or Combinator.SubsequentSibling))
            {
                continue;
            }

            bool after = j > 0 && cs.Combs[j - 1] is Combinator.NextSibling or Combinator.SubsequentSibling;
            StructureNeeds own = OwnPlace(cs.Compounds[j]);
            if (after || own != StructureNeeds.None)
            {
                needs |= StructureNeeds.Later;
            }

            if ((own & StructureNeeds.EdgeOfType) != 0)
            {
                needs |= StructureNeeds.Earlier;
            }
        }

        // A position dependency this walk does not know by name is treated as reading everything.
        if (needs == StructureNeeds.None && (cs.Deps & PositionDeps) != 0)
        {
            needs = StructureNeeds.All;
        }

        return needs;
    }

    // What a compound reads of its own element's place: by a pseudo-class, or by the selectors of a list in it. Selector nesting
    // is bounded by the parser's limit.
    private static StructureNeeds OwnPlace(Compound compound)
    {
        StructureNeeds needs = StructureNeeds.None;
        foreach (Simple part in compound.Parts)
        {
            if (part.Sub is { } sub)
            {
                foreach (ComplexSelector item in sub.Items)
                {
                    needs |= NeedsOf(item);
                }
            }

            if (part.Kind == SimpleKind.Nth)
            {
                needs |= StructureNeeds.Later;
            }
            else if (part.Kind == SimpleKind.PseudoClass)
            {
                needs |= part.Pseudo switch
                {
                    PseudoKind.FirstChild or PseudoKind.LastChild or PseudoKind.OnlyChild => StructureNeeds.Edge,
                    PseudoKind.FirstOfType or PseudoKind.LastOfType or PseudoKind.OnlyOfType => StructureNeeds.EdgeOfType,
                    PseudoKind.Empty => StructureNeeds.Empty,
                    _ => StructureNeeds.None,
                };
            }
        }

        return needs;
    }

    private static bool StructureReachesBelow(ComplexSelector cs)
    {
        if ((cs.Deps & PositionDeps) == 0)
        {
            return false;
        }

        if (cs.Compounds.Length > 1)
        {
            return true;
        }

        foreach (Compound c in cs.Compounds)
        {
            foreach (Simple part in c.Parts)
            {
                if (part.Sub is { } sub)
                {
                    foreach (ComplexSelector item in sub.Items)
                    {
                        if (StructureReachesBelow(item))
                        {
                            return true;
                        }
                    }
                }
            }
        }

        return false;
    }

    public Document Doc { get; }

    public StyleContext Context { get; }

    // Set once an if() has asked for a media feature; several threads can only set it.
    internal bool ConditionsReadMedia;

    public RuleDatabase Db { get; }

    /// <summary>What a computed style needs to read its values, apart from the engine: a style kept across a change of rules must not keep the old rules alive.</summary>
    public StyleBasis Basis { get; }

    public LengthContext BaseLength => Basis.BaseLength;

    public PropertyRegistry? Registry => Basis.Registry;

    internal static readonly int ColorSchemeId = PropertyIds.Get("color-scheme");

    /// <summary>The used color scheme of an element being built: its own <c>color-scheme</c> declaration when it has a plain one, else what it inherits.</summary>
    internal bool UsedDarkFor(ComputedStyle? parent, int[] ids, StyleValue[] vals)
    {
        bool inherited = parent?.UsedDarkScheme ?? Basis.UsedDark("normal");
        int at = Array.IndexOf(ids, ColorSchemeId);
        if (at < 0)
        {
            return inherited;
        }

        StyleValue v = vals[at];
        return v.Keyword switch
        {
            CssWideKeyword.None => VarSubstitution.ContainsVar(v.Tokens) ? inherited : Basis.UsedDark(v.Text),
            CssWideKeyword.Initial => Basis.UsedDark("normal"),
            _ => inherited,
        };
    }

    /// <summary>True when some selector uses <c>:has()</c> or position pseudo-classes, so matching shares bulk caches under a lock.</summary>
    public bool UsesBulkCaches { get; }

    /// <summary>True when some selector uses <c>:has()</c>.</summary>
    public bool UsesHas { get; }

    /// <summary>True when some selector reads siblings, positions, emptiness or descendants, so a change of the tree shape reaches neighbours.</summary>
    public bool UsesStructure { get; }

    /// <summary>True when some selector reads positions or siblings and then reaches below the element, so a change of the tree shape can change what the descendants of neighbours match.</summary>
    public bool UsesStructureBelow { get; }

    /// <summary>What the rules read of an element's place among its siblings.</summary>
    internal StructureNeeds StructureNeeds { get; }

    public int StyleCount => _styles.Published;

    public int NextStyleId() => Interlocked.Increment(ref _styleCounter.Value);

    /// <summary>False for a style kept from before the sheets last changed.</summary>
    public bool Made(ComputedStyle style) => style.Id > _stylesBefore;

    private CascadeScratch GetScratch() => (t_scratch ??= new ScratchSlot()).For(this);

    // ---- matching ----

    /// <summary>Appends the rules whose selectors match the element (each once, with its highest matching specificity) to <paramref name="s"/>.</summary>
    private void MatchRules(Node el, SelectorMatchOptions? options, CascadeScratch s, NodeSlots<RuleSel[]?>? staticMatches)
    {
        s.Buckets.Clear();
        s.Matched.Clear();
        s.CrossRanks.Clear();
        s.MixedRanks = false;
        s.Scoped = false;
        bool userAgentOnly = s.Meter is { UserAgentOnly: true };
        bool scoped = !userAgentOnly && Db.HasScopedRules && el.Document!.Shadow.HasRoots;
        if (staticMatches is not null && !userAgentOnly)
        {
            MatchRulesSplit(el, options, s, staticMatches);
        }
        else
        {
            (userAgentOnly ? Db.Index.Shared ?? Db.Index : Db.Index).Collect(el, s.Buckets);
            if (s.Buckets.Count == 0 && !scoped)
            {
                return;
            }

            if (s.Buckets.Count > 0)
            {
                FilterLocked(el, options, s);
            }
        }

        if (scoped)
        {
            ScopedPasses(el, options, s, null);
        }

        if (++s.RuleEpoch == int.MaxValue)
        {
            Array.Clear(s.RuleStamp);
            s.RuleEpoch = 1;
        }

        foreach (RuleSel m in s.Matched)
        {
            long spec = Pack(m.Spec);
            int rid = m.Rule.Id;
            if (m.Rule.ScopeRoot >= 0)
            {
                Rank(el, s, m, s.RuleStamp[rid] != s.RuleEpoch);
            }

            if (s.RuleStamp[rid] == s.RuleEpoch)
            {
                int slot = s.RuleSlot[rid];
                long held = s.Sources[slot].Spec;
                if (m.Rule.CssScope is not null && (spec > held || spec == held && m.Hops < s.RuleHops[rid]))
                {
                    s.RuleHops[rid] = m.Hops;
                }

                if (spec > held)
                {
                    s.Sources[slot] = (m.Rule, spec);
                }
            }
            else
            {
                s.RuleStamp[rid] = s.RuleEpoch;
                s.RuleSlot[rid] = s.Sources.Count;
                s.Sources.Add((m.Rule, spec));
                if (m.Rule.CssScope is not null)
                {
                    s.RuleHops[rid] = m.Hops;
                    s.Scoped = true;
                }
            }
        }
    }

    /// <summary>
    /// Adds the matches of the rules that style an element from another tree than the one it is in: the <c>:host</c> rules of its own shadow root, the
    /// <c>::slotted()</c> rules of the trees whose slots it is assigned to (through nested slots), and the <c>::part()</c> rules of the trees its
    /// part names reach (through <c>exportparts</c>). With <paramref name="pseudo"/> the rules go on to that pseudo-element and style its box.
    /// </summary>
    private void ScopedPasses(Node el, SelectorMatchOptions? options, CascadeScratch s, string? pseudo)
    {
        Document doc = el.Document!;
        Arena a = doc.Arena;
        int e = el.Index;
        if (pseudo is null && a.Aux[e] >= 0 && a.Kind[a.Aux[e]] == (byte)NodeKind.ShadowRoot && ScopedList(Db.HostRules, Db.ScopeOf(KeyOf(doc, a.Aux[e]))) is { } hostRules)
        {
            s.Extra.Clear();
            s.Extra.AddRange(hostRules);
            using (var lease = new MatchLease(options))
            {
                SelectorMatcher.FilterMatching(el, s.Extra, lease.Options, s.Matched, s.Meter);
            }
        }

        // ::slotted() does not match a slot element: the slot's own assigned nodes stand in for it in the flat tree (CSS Scoping 1 §3.3).
        for (int slot = el.IsSlot ? -1 : doc.Shadow.AssignedSlot(e), guard = 0; slot >= 0 && guard < 4096; slot = doc.Shadow.AssignedSlot(slot), guard++)
        {
            int tree = KeyOf(doc, Node.RootIndex(a, slot)), root = Db.ScopeOf(tree);
            if ((pseudo is null ? ScopedList(Db.SlottedRules, root) : ScopedPseudoList(root, pseudo, false)) is { } list)
            {
                int before = s.Matched.Count;
                SelectorMatcher.FilterSlotted(el, slot, list, options, s.Matched, s.Meter);
                RankFromTree(s, before, tree);
            }
        }

        string[] names = PartNames(el);
        int cur = e;
        for (int guard = 0; names.Length > 0 && guard < 4096; guard++)
        {
            int root = Node.RootIndex(a, cur);
            if (a.Kind[root] != (byte)NodeKind.ShadowRoot)
            {
                break;
            }

            int host = a.Aux[root];
            int hostTree = Node.RootIndex(a, host);
            hostTree = a.Kind[hostTree] == (byte)NodeKind.ShadowRoot ? hostTree : -1;
            foreach (int treeRoot in (ReadOnlySpan<int>)[hostTree, root])
            {
                int tree = treeRoot < 0 ? -1 : KeyOf(doc, treeRoot), scope = Db.ScopeOf(tree);
                if ((pseudo is null ? ScopedList(Db.PartRules, scope) : ScopedPseudoList(scope, pseudo, true)) is { } list)
                {
                    int before = s.Matched.Count;
                    SelectorMatcher.FilterPart(el, host, treeRoot, names, list, options, s.Matched, s.Meter);
                    RankFromTree(s, before, tree);
                    for (int k = before; k < s.Matched.Count; k++)
                    {
                        s.AttrHost[s.Matched[k].Rule.Id] = host;
                    }
                }
            }

            names = ForwardNames(names, new Node(doc, host));
            cur = host;
        }
    }

    /// <summary>The scoped rules (<c>:host</c>, <c>::slotted()</c>, <c>::part()</c>) that match an element, in a fixed order; used to find what a change or a state change restyles.</summary>
    public void ScopedMatches(Node el, SelectorMatchOptions? options, List<RuleSel> into, bool dynamicOnly, string? pseudo = null)
    {
        into.Clear();
        if (!Db.HasScopedRules || !el.Document!.Shadow.HasRoots)
        {
            return;
        }

        CascadeScratch s = GetScratch();
        s.Matched.Clear();
        s.Candidates.Clear();
        using (var lease = new MatchLease(options))
        {
            ScopedPasses(el, lease.Options, s, pseudo);
        }

        foreach (RuleSel m in s.Matched)
        {
            if (!dynamicOnly || m.Rule.Dynamic)
            {
                into.Add(m);
            }
        }

        s.Matched.Clear();
    }

    private static readonly string[] NoNames = [];

    // The part and exportparts attributes are read for every element of every shadow tree that is cascaded, and a page repeats few
    // values: each thread keeps what it has parsed, up to a bound.
    private const int ParsedValues = 512;

    [ThreadStatic]
    private static Dictionary<string, string[]>? t_partNames;

    [ThreadStatic]
    private static Dictionary<string, (string Inner, string Outer)[]>? t_exports;

    // The whitespace-separated tokens of the part attribute (CSS Shadow Parts 1 §3: the element's part name list). The array is shared.
    private static string[] PartNames(Node el)
    {
        if (!el.TryGetAttributeValue("part", out ReadOnlySpan<char> v) || v.IsWhiteSpace())
        {
            return NoNames;
        }

        Dictionary<string, string[]> parsed = t_partNames ??= new(StringComparer.Ordinal);
        if (parsed.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(v, out string[]? names))
        {
            return names;
        }

        string value = v.ToString();
        names = value.Split([' ', '\t', '\n', '\r', '\f'], StringSplitOptions.RemoveEmptyEntries);
        if (parsed.Count == ParsedValues)
        {
            parsed.Clear();
        }

        return parsed[value] = names;
    }

    // CSS Shadow Parts 1 §4 "exportparts": a comma-separated list of <ident> or <ident>:<ident>. A name the host forwards is visible outside
    // under the second ident (or the same one).
    private static string[] ForwardNames(string[] names, Node host)
    {
        if (!host.TryGetAttributeValue("exportparts", out ReadOnlySpan<char> v) || v.IsWhiteSpace())
        {
            return NoNames;
        }

        Dictionary<string, (string Inner, string Outer)[]> parsed = t_exports ??= new(StringComparer.Ordinal);
        if (!parsed.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(v, out (string Inner, string Outer)[]? exports))
        {
            string value = v.ToString();
            exports = ParseExports(value);
            if (parsed.Count == ParsedValues)
            {
                parsed.Clear();
            }

            parsed[value] = exports;
        }

        List<string>? result = null;
        foreach ((string inner, string outer) in exports)
        {
            if (Array.IndexOf(names, inner) >= 0 && result?.Contains(outer) != true)
            {
                (result ??= []).Add(outer);
            }
        }

        return result is null ? NoNames : [.. result];
    }

    private static (string Inner, string Outer)[] ParseExports(string value)
    {
        var result = new List<(string, string)>();
        foreach (string item in value.Split(','))
        {
            string t = item.Trim();
            if (t.Length == 0)
            {
                continue;
            }

            int colon = t.IndexOf(':', StringComparison.Ordinal);
            string inner = (colon < 0 ? t : t[..colon]).Trim();
            string outer = (colon < 0 ? t : t[(colon + 1)..]).Trim();
            if (inner.Length > 0 && outer.Length > 0 && !inner.Contains(' ', StringComparison.Ordinal) && !outer.Contains(' ', StringComparison.Ordinal))
            {
                result.Add((inner, outer));
            }
        }

        return [.. result];
    }

    // The selectors a tree's scope files under one heading, its own and those of the sheets it reads from scopes of their own.
    private List<RuleSel>? ScopedList(Dictionary<int, List<RuleSel>> map, int scope)
    {
        map.TryGetValue(scope, out List<RuleSel>? list);
        if (Db.Borrowed.Count == 0 || !Db.Borrowed.TryGetValue(scope, out int[]? from))
        {
            return list;
        }

        List<RuleSel>? all = null;
        foreach (int other in from)
        {
            if (other > 0 && map.TryGetValue(other, out List<RuleSel>? more))
            {
                (all ??= list is null ? [] : [.. list]).AddRange(more);
            }
        }

        return all ?? list;
    }

    private List<RuleSel>? ScopedPseudoList(int scope, string pseudo, bool part)
    {
        Db.ScopedPseudoRules.TryGetValue((part ? -1000 - scope : scope, pseudo), out List<RuleSel>? list);
        if (Db.Borrowed.Count == 0 || !Db.Borrowed.TryGetValue(scope, out int[]? from))
        {
            return list;
        }

        List<RuleSel>? all = null;
        foreach (int other in from)
        {
            if (other > 0 && Db.ScopedPseudoRules.TryGetValue((part ? -1000 - other : other, pseudo), out List<RuleSel>? more))
            {
                (all ??= list is null ? [] : [.. list]).AddRange(more);
            }
        }

        return all ?? list;
    }

    // The rules just matched belong to the sheets of this tree, whatever tree the element is in.
    private void RankFromTree(CascadeScratch s, int from, int tree)
    {
        int rank = Db.RankOfTree(tree);
        for (int k = from; k < s.Matched.Count; k++)
        {
            int id = s.Matched[k].Rule.Id;
            s.CrossRanks[id] = s.CrossRanks.TryGetValue(id, out (int Lo, int Hi) had) ? (Math.Min(had.Lo, rank), Math.Max(had.Hi, rank)) : (rank, rank);
        }
    }

    // The context ranks of a matched rule of a shadow tree's sheet. Several trees can read one rule, so the tree it counts for comes from how it
    // matched: from another tree (::slotted() and ::part()), from the element's own shadow tree (:host), or else from the element's tree. An
    // outer context wins among normal declarations and an inner one among important ones, so both ends are kept.
    private void Rank(Node el, CascadeScratch s, RuleSel m, bool first)
    {
        int rid = m.Rule.Id;
        ComplexSelector selector = m.Rule.Selectors!.Items[m.Sel];
        Compound subject = selector.Compounds[^1];
        int lo = s.ElCtx, hi = s.ElCtx;
        if ((subject.Slotted ?? subject.Part) is not null && s.CrossRanks.TryGetValue(rid, out (int Lo, int Hi) cross))
        {
            (lo, hi) = cross;
        }
        else if (selector.SubjectMentionsHost)
        {
            Document doc = el.Document!;
            int own = doc.Arena.Aux[el.Index];
            if (own >= 0 && doc.Arena.Kind[own] == (byte)NodeKind.ShadowRoot && KeyOf(doc, own) is int tree && Db.Reads(Db.ScopeOf(tree), m.Rule.ScopeRoot))
            {
                lo = hi = Db.RankOfTree(tree);
            }
        }

        s.MixedRanks |= lo != s.ElCtx || hi != s.ElCtx;
        s.RankLo[rid] = first ? lo : Math.Min(s.RankLo[rid], lo);
        s.RankHi[rid] = first ? hi : Math.Max(s.RankHi[rid], hi);
    }

    private int ContextOf(Node el)
    {
        if (Db.ContextRanks.Count == 0)
        {
            return 0;
        }

        Arena a = el.Document!.Arena;
        int r = Node.RootIndex(a, el.Index);
        if (a.Kind[r] != (byte)NodeKind.ShadowRoot)
        {
            return 0;
        }

        // A tree taken in without a gather holds no sheet, and its host is in the document tree: it is inside every tree whose rules reach it.
        int key = KeyOf(el.Document!, r);
        return Db.ContextRanks.TryGetValue(key, out int rank) ? rank : key >= Db.NextTreeId ? 1 : 0;
    }

    private static void FilterLocked(Node el, SelectorMatchOptions? options, CascadeScratch s, bool skipDynamic = false)
    {
        using var lease = new MatchLease(options);
        SelectorMatcher.FilterMatching(el, s.Buckets, lease.Options, s.Matched, skipDynamic, s.Meter);
    }

    // The rules that do not read an interaction state match an element the same way under every state of the document, so their
    // matches are found once per element and kept; only the rules that do read state are matched again. This is what makes
    // re-cascading an element after a state change cheap on pages with thousands of rules.
    private void MatchRulesSplit(Node el, SelectorMatchOptions? options, CascadeScratch s, NodeSlots<RuleSel[]?> staticMatches)
    {
        RuleSel[]? kept = staticMatches[el.Index];
        if (kept is null)
        {
            s.Buckets.Clear();
            Db.Index.Collect(el, s.Buckets);
            if (s.Buckets.Count > 0)
            {
                FilterLocked(el, options, s, skipDynamic: true);
            }

            kept = s.Matched.Count == 0 ? [] : s.Matched.ToArray();
            if (s.Meter is not { Over: true })
            {
                // A search that gave up is not the element's matches.
                staticMatches[el.Index] = kept;
            }

            s.Matched.Clear();
        }

        s.Matched.AddRange(kept);
        MatchSet(el, Db.DynamicIndex, options, s.Buckets, s.DynamicMatched, meter: s.Meter);
        s.Matched.AddRange(s.DynamicMatched);
    }

    /// <summary>The selectors of a rule set that match an element, as (rule id, selector index) pairs; used by overlay and restyle to see which rules a state change reaches.</summary>
    public static void MatchSet(Node el, RuleIndex index, SelectorMatchOptions? options, List<List<RuleSel>> candidates, List<RuleSel> matched, bool pseudo = false, MatchMeter? meter = null)
    {
        candidates.Clear();
        matched.Clear();
        index.Collect(el, candidates);
        if (candidates.Count == 0)
        {
            return;
        }

        using var lease = new MatchLease(options);
        Filter(el, candidates, lease.Options, matched, pseudo, meter);
    }

    /// <summary>
    /// <see cref="MatchSet"/> for an index that files selectors with and without a pseudo-element: the element's candidates are collected once
    /// and each kind that has a list is matched into it. A null list leaves that kind unasked.
    /// </summary>
    public static void MatchBoth(Node el, RuleIndex index, SelectorMatchOptions? options, List<List<RuleSel>> candidates, List<RuleSel>? elements, List<RuleSel>? pseudos)
    {
        candidates.Clear();
        elements?.Clear();
        pseudos?.Clear();
        index.Collect(el, candidates);
        if (candidates.Count == 0)
        {
            return;
        }

        using var lease = new MatchLease(options);
        if (elements is not null)
        {
            SelectorMatcher.FilterMatching(el, candidates, lease.Options, elements);
        }

        if (pseudos is not null)
        {
            SelectorMatcher.FilterMatchingPseudo(el, candidates, lease.Options, pseudos, pseudoOnly: true);
        }
    }

    // A pseudo-element selector matches when everything before the pseudo-element matches the originating element.
    private static void Filter(Node el, List<List<RuleSel>> candidates, SelectorMatchOptions? options, List<RuleSel> matched, bool pseudo, MatchMeter? meter)
    {
        if (pseudo)
        {
            SelectorMatcher.FilterMatchingPseudo(el, candidates, options, matched, meter: meter);
        }
        else
        {
            SelectorMatcher.FilterMatching(el, candidates, options, matched, meter: meter);
        }
    }

    internal static long Pack(Specificity sp) =>
        ((long)Math.Min(sp.A, 0xFFFFF) << 40) | ((long)Math.Min(sp.B, 0xFFFFF) << 20) | (long)Math.Min(sp.C, 0xFFFFF);

    // ---- ranking ----

    private long KeyOne(StyleRule r, bool important, CascadeScratch s)
    {
        int tier;
        int layerKey;
        long styleFlag = 0;
        switch (r.Kind)
        {
            case DeclarationKind.InlineStyle:
                tier = important ? 4 : 3;
                layerKey = important ? 0 : Db.Layers.MaxRank(StyleOrigin.Author);
                styleFlag = 1;
                break;
            case DeclarationKind.PresentationalHint:
                tier = 2;
                layerKey = 0;
                break;
            default:
            {
                StyleOrigin o = r.Origin;
                tier = important ? (o == StyleOrigin.UserAgent ? 6 : o == StyleOrigin.User ? 5 : 4) : (o == StyleOrigin.UserAgent ? 0 : o == StyleOrigin.User ? 1 : 3);
                int rank = Db.Layers.RankOf(r.Layer);
                layerKey = important ? Db.Layers.MaxRank(o) - rank : rank;
                break;
            }
        }

        // Context sits between the origin and importance tier and the element-attached flag (Cascade 5 §6.1). For a normal declaration the earlier
        // tree wins, so its rank is stored inverted; for an important one the later tree wins.
        int matched = r.Kind != DeclarationKind.Sheet ? s.ElCtx : r.ScopeRoot < 0 ? 0 : important ? s.RankHi[r.Id] : s.RankLo[r.Id];
        int ctx = Math.Min(matched, MaxContext);
        long ctxKey = important ? ctx : MaxContext - ctx;
        return ((long)tier << Cand.TierShift) | (ctxKey << 34) | (styleFlag << 33) | (uint)layerKey;
    }

    private const int MaxContext = (1 << 20) - 1;

    private Cand MakeCand(CascadeScratch s, StyleRule rule, long spec, ParsedDeclaration d, StyleValue? v) => new()
    {
        V = v,
        Rule = rule,
        K1 = spec >= BaseSelectSpecificity && !d.Important ? AboveUserSheets(KeyOne(rule, false, s)) : KeyOne(rule, d.Important, s),
        K2 = spec,
        Near = rule.CssScope is null ? int.MinValue : -s.RuleHops[rule.Id],
        K3 = (Db.OrderOf(rule) << 24) | (long)Math.Min(d.Index, 0xFFFFFF),
    };

    private static int SlotOf(int id, int mode)
    {
        int p = LogicalMap.Physical(id, mode);
        return p >= 0 ? p : id;
    }

    // ---- inline style and presentational hints ----

    private static volatile bool s_styleAttributesNameTargetGroup;

    /// <summary>Whether any style attribute parsed in this process declared <c>scroll-target-group</c>. Never cleared: a hint that saves a walk.</summary>
    internal static bool StyleAttributesNameTargetGroup => s_styleAttributesNameTargetGroup;

    private StyleRule? InlineRule(string text, DeclarationKind kind)
    {
        // DeclarationKind.Sheet is a block of user-agent declarations the caller supplies.
        bool userAgent = kind == DeclarationKind.Sheet;
        string key = (userAgent ? "u" : kind == DeclarationKind.InlineStyle ? "s" : "h") + text;
        if (_inlineRules.TryGet(key, out StyleRule cached))
        {
            return cached;
        }

        if (_noRule.TryGet(key, out _))
        {
            return null;
        }

        StyleRule? rule = null;
        try
        {
            CssTree tree = CssTree.ParseDeclarationList(text, _parse);
            var decls = new List<CssNode>();
            foreach (CssNode n in tree.Nodes)
            {
                if (n.Kind == CssNodeKind.Declaration)
                {
                    decls.Add(n);
                    if (kind == DeclarationKind.InlineStyle && n.Name.Equals("scroll-target-group", StringComparison.OrdinalIgnoreCase))
                    {
                        s_styleAttributesNameTargetGroup = true;
                    }
                }
            }

            if (decls.Count > 0)
            {
                rule = new StyleRule
                {
                    Id = -1,
                    Kind = kind,
                    Origin = userAgent ? StyleOrigin.UserAgent : StyleOrigin.Author,
                    DeclNodes = decls,
                    DeclTree = tree,
                    Layer = LayerTree.RootOf(userAgent ? StyleOrigin.UserAgent : StyleOrigin.Author),
                    Layers = null,
                    Order = kind == DeclarationKind.InlineStyle ? int.MaxValue >> 8 : 0,
                    Validator = _validator,
                    // Presentational hints are the library's own text, written with units.
                    Quirks = Db.Quirks && kind == DeclarationKind.InlineStyle,
                };
            }
        }
        catch (CssLimitExceededException)
        {
            rule = null;
        }

        if (rule is null)
        {
            _noRule.Add(key, true);
            return null;
        }

        return _inlineRules.GetOrAdd(key, rule);
    }

    // The table of the document asked about last: an engine nearly always serves one document, and looking it up in the weak table
    // for every element (twice) was a visible part of a cold cascade.
    // The document is held weakly: the engine of a live page outlives the snapshots it is asked about.
    private sealed class LastInline(Document doc, InlineRules rules)
    {
        public readonly WeakReference<Document> Doc = new(doc);
        public readonly InlineRules Rules = rules;
    }

    private LastInline? _lastInline;

    private InlineRules InlineFor(Document doc)
    {
        LastInline? last = Volatile.Read(ref _lastInline);
        if (last is not null && last.Doc.TryGetTarget(out Document? known) && ReferenceEquals(known, doc))
        {
            return last.Rules;
        }

        if (!_inline.TryGetValue(doc, out InlineRules? t))
        {
            lock (_inline)
            {
                if (!_inline.TryGetValue(doc, out t))
                {
                    t = new InlineRules(doc.NodeCount);
                    _inline.Add(doc, t);
                }
            }
        }

        Volatile.Write(ref _lastInline, new LastInline(doc, t));
        return t;
    }

    /// <summary>Where the database's shadow trees are in <paramref name="doc"/>; null when it has none.</summary>
    public TreeFrame? FrameOf(Document doc) => doc.Shadow.HasRoots ? InlineFor(doc).Frame ?? Db.Frame : null;

    public void SetFrame(Document doc, TreeFrame? frame)
    {
        if (frame is not null)
        {
            InlineFor(doc).Frame = frame;
        }
    }

    /// <summary>The key the database knows the tree rooted at <paramref name="root"/> by.</summary>
    private int KeyOf(Document doc, int root) => FrameOf(doc) is { } frame ? frame.KeyOf(root) : root;

    private StyleRule? HintRule(Node el)
    {
        InlineRules t = InlineFor(el.Document!);
        int i = el.Index;
        if ((Volatile.Read(ref t.State.Slot(i)) & 1) == 0)
        {
            t.Hints[i] = el.Namespace == ElementNamespace.Svg ? SvgHintRule(el)
                : PresentationalHints.For(el) is { } hints ? InlineRule(hints, DeclarationKind.PresentationalHint) : null;
            Interlocked.Or(ref t.State.Slot(i), 1);
        }

        return t.Hints[i];
    }

    // The hints of an SVG element follow from its name and its presentation attributes alone. Every version of a document asks again, and
    // writing a long path's data out only to find the rule made from that text allocates far more than comparing the attributes does.
    private const int MaxSvgHints = 2048, MaxSvgHintLength = 8192;

    private readonly BoundedCache<int, SvgHint> _svgHints = new(MaxSvgHints);

    private sealed record SvgHint(string Tag, (string Name, string Value)[] Attributes, StyleRule? Rule);

    private StyleRule? SvgHintRule(Node el)
    {
        if (!el.HasAttributes)
        {
            return null;
        }

        string tag = el.LocalName;
        var hash = new HashCode();
        hash.Add(tag, StringComparer.Ordinal);
        int count = 0, length = 0;
        foreach (Attr a in el.Attributes)
        {
            if (a.Namespace == AttributeNamespace.None && SvgPresentationAttributes.Maps(tag, a.LocalName))
            {
                hash.Add(a.LocalName, StringComparer.Ordinal);
                hash.Add(string.GetHashCode(a.Value));
                count++;
                length += a.Value.Length;
            }
        }

        if (count == 0)
        {
            return null;
        }

        int key = hash.ToHashCode();
        if (_svgHints.TryGet(key, out SvgHint known) && SameHintSource(known, el, tag, count))
        {
            return known.Rule;
        }

        StyleRule? rule = NewSvgHintRule(el, tag, count);
        if (length <= MaxSvgHintLength)
        {
            var attributes = new (string, string)[count];
            int n = 0;
            foreach (Attr a in el.Attributes)
            {
                if (a.Namespace == AttributeNamespace.None && SvgPresentationAttributes.Maps(tag, a.LocalName))
                {
                    attributes[n++] = (a.LocalName, a.Value.ToString());
                }
            }

            _svgHints.Set(key, new SvgHint(tag, attributes, rule));
        }

        return rule;
    }

    // Charts and drawings give each element its own coordinates and repeat the colours, widths and classes around them, so the
    // declarations are read and checked one by one and kept: a rule is put together from those already made. A declaration is kept
    // with its place among the element's, which orders it against the others of its rule.
    private const int MaxSvgDeclarations = 4096, MaxSvgDeclarationLength = 64;

    private readonly BoundedCache<(string Property, string Value, int Index), SvgDeclaration> _svgDeclarations = new(MaxSvgDeclarations);

    // A kept declaration belongs to many rules, so it names this one as its own. What is read of a declaration's rule (its source, quirks
    // and address) comes from fields that every rule made by NewHintRuleShell has alike, so it reads the same as from the rule carrying it.
    private StyleRule? _svgDeclarationRule;

    private sealed record SvgDeclaration(CssNode Node, bool Accepted, ParsedDeclaration? Parsed);

    private StyleRule NewHintRuleShell() => new()
    {
        Id = -1,
        Kind = DeclarationKind.PresentationalHint,
        Origin = StyleOrigin.Author,
        Layer = LayerTree.RootOf(StyleOrigin.Author),
        Layers = null,
        Validator = _validator,
    };

    private StyleRule? NewSvgHintRule(Node el, string tag, int count)
    {
        var declarations = new (string Property, string Value)[count];
        int n = 0;
        foreach (Attr a in el.Attributes)
        {
            if (a.Namespace == AttributeNamespace.None && SvgPresentationAttributes.TryMap(tag, a, out string property, out string value))
            {
                declarations[n++] = (property, value);
            }
        }

        var made = new SvgDeclaration?[n];
        bool unread = false;
        for (int i = 0; i < n; i++)
        {
            (string property, string value) = declarations[i];
            if (!MayRepeat(property, value) || !_svgDeclarations.TryGet((property, value, i), out made[i]!))
            {
                unread = true;
            }
        }

        if (unread && !ReadSvgDeclarations(declarations.AsSpan(0, n), made))
        {
            return null;
        }

        var nodes = new List<CssNode>(n);
        var parsed = new List<ParsedDeclaration>(n);
        foreach (SvgDeclaration? d in made)
        {
            if (d is { Accepted: true })
            {
                nodes.Add(d.Node);
                if (d.Parsed is not null)
                {
                    parsed.Add(d.Parsed);
                }
            }
        }

        if (nodes.Count == 0)
        {
            return null;
        }

        StyleRule rule = NewHintRuleShell();
        rule.DeclNodes = nodes;
        rule.SetParsed([.. parsed]);
        return rule;
    }

    // Positions, path data and transforms differ from element to element nearly always: keeping them would only push out what does
    // repeat.
    private static bool MayRepeat(string property, string value) =>
        value.Length <= MaxSvgDeclarationLength && property is not ("x" or "y" or "cx" or "cy" or "d" or "transform");

    // Reads the declarations not found made and fills their places. They are parsed in one text while each comes out as the
    // declaration written; a value that does not (a quote the tokenizer ends elsewhere) would shift the ones after it, so then each is
    // parsed by itself and none is kept.
    private bool ReadSvgDeclarations(ReadOnlySpan<(string Property, string Value)> declarations, SvgDeclaration?[] made)
    {
        var text = new StringBuilder();
        var expected = new List<(int Place, int Start, int End)>(made.Length);
        for (int i = 0; i < made.Length; i++)
        {
            if (made[i] is null)
            {
                int start = text.Length;
                text.Append(declarations[i].Property).Append(": ").Append(declarations[i].Value).Append(';');
                expected.Add((i, start, text.Length));
                text.Append(' ');
            }
        }

        var nodes = new List<CssNode>(expected.Count);
        bool together;
        try
        {
            foreach (CssNode node in CssTree.ParseDeclarationList(text.ToString(), _parse).Nodes)
            {
                nodes.Add(node);
            }

            together = nodes.Count == expected.Count;
            for (int k = 0; together && k < nodes.Count; k++)
            {
                together = IsDeclarationAt(nodes[k], expected[k].Start, expected[k].End);
            }

            StyleRule shell = _svgDeclarationRule ??= NewHintRuleShell();
            for (int k = 0; k < expected.Count; k++)
            {
                int i = expected[k].Place;
                (string property, string value) = declarations[i];
                CssNode node;
                if (together)
                {
                    node = nodes[k];
                }
                else
                {
                    string alone = property + ": " + value + ";";
                    CssNode? only = null;
                    int count = 0;
                    foreach (CssNode n in CssTree.ParseDeclarationList(alone, _parse).Nodes)
                    {
                        only = n;
                        count++;
                    }

                    if (count != 1 || !IsDeclarationAt(only!.Value, 0, alone.Length))
                    {
                        continue;
                    }

                    node = only.Value;
                }

                SvgDeclaration d;
                if (SvgPresentationAttributes.IsValidAsMade(property, value))
                {
                    d = new(node, true, ParsedDeclaration.CreateValid(node, shell, i, PropertyIds.Get(property)));
                }
                else
                {
                    // SVG 2 section 6.6: an attribute whose value does not parse as its property's value is ignored, like an invalid declaration.
                    d = DeclarationSupport.IsSupported(node.Name, node.Value) ? new(node, true, ParsedDeclaration.Create(node, shell, i)) : new(node, false, null);
                }

                made[i] = d;
                if (together && MayRepeat(property, value))
                {
                    _svgDeclarations.Add((property, value, i), d);
                }
            }
        }
        catch (CssLimitExceededException)
        {
            return false;
        }

        return true;
    }

    private static bool IsDeclarationAt(CssNode node, int start, int end) =>
        node.Kind == CssNodeKind.Declaration && node.Range.Start == start && node.Range.End == end;

    // The same presentation attributes in the same order: the order of the declarations is theirs.
    private static bool SameHintSource(SvgHint known, Node el, string tag, int count)
    {
        if (known.Tag != tag || known.Attributes.Length != count)
        {
            return false;
        }

        int n = 0;
        foreach (Attr a in el.Attributes)
        {
            if (a.Namespace == AttributeNamespace.None && SvgPresentationAttributes.Maps(tag, a.LocalName))
            {
                (string name, string value) = known.Attributes[n++];
                if (a.LocalName != name || !a.Value.SequenceEqual(value))
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>The declarations an element brings itself: its presentational hints and its style attribute.</summary>
    internal (StyleRule? Hints, StyleRule? Style) OwnRules(Node el) => (HintRule(el), StyleAttributeRule(el));

    private StyleRule? StyleAttributeRule(Node el)
    {
        InlineRules t = InlineFor(el.Document!);
        int i = el.Index;
        if ((Volatile.Read(ref t.State.Slot(i)) & 2) == 0)
        {
            t.Styles[i] = el.GetAttribute("style") is { Length: > 0 } text && !el.IsStyleAttributeIgnored ? InlineRule(text, DeclarationKind.InlineStyle) : null;
            Interlocked.Or(ref t.State.Slot(i), 2);
        }

        return t.Styles[i];
    }

    // ---- the cascade for one element ----

    /// <summary>
    /// The style an element would have without any author-origin rule, presentational hint or style attribute, inheriting from
    /// <paramref name="parent"/> (CSS Cascade 5 section 7.3.4: what <c>revert</c> in the animation origin rolls back to).
    /// </summary>
    public ComputedStyle ComputeReverted(Node el, ComputedStyle? parent, SelectorMatchOptions options)
    {
        CascadeScratch s = GetScratch();
        s.NoAuthor = true;
        try
        {
            return Compute(el, parent, options);
        }
        finally
        {
            s.NoAuthor = false;
        }
    }

    /// <summary>
    /// The starting style (CSS Transitions 2 §3.2) of an element, or of its pseudo-element when <paramref name="pseudo"/> names one: the
    /// cascade with the rules of <c>@starting-style</c> blocks, inheriting from <paramref name="parent"/>. Null when none of those rules
    /// matches, found without a cascade when the sheets have no such block.
    /// </summary>
    public ComputedStyle? ComputeStarting(Node el, string? pseudo, ComputedStyle? parent, SelectorMatchOptions options)
    {
        if (!Db.HasStartingRules)
        {
            return null;
        }

        CascadeScratch s = GetScratch();
        s.Starting = true;
        s.SawStarting = false;
        try
        {
            ComputedStyle? style = pseudo is null ? Compute(el, parent, options) : ComputePseudo(el, pseudo, parent!, options, false, null, false, out _);
            return s.SawStarting ? style : null;
        }
        finally
        {
            s.Starting = false;
        }
    }

    /// <summary>Computes (or finds the shared) style of an element, given its parent element's style.</summary>
    public ComputedStyle Compute(Node el, ComputedStyle? parent, SelectorMatchOptions? options, NodeSlots<RuleSel[]?>? staticMatches = null, List<(StyleValue Value, bool Transition)>? overrides = null) =>
        options?.Budget is { } budget
            ? ComputeLimited(budget, el, parent, options, staticMatches, overrides)
            : CascadeElement(el, parent, options, staticMatches, overrides, -1);

    // Apart from Compute, so that a cascade without a limit allocates no closure.
    private ComputedStyle ComputeLimited(MatchBudget budget, Node el, ComputedStyle? parent, SelectorMatchOptions options, NodeSlots<RuleSel[]?>? staticMatches, List<(StyleValue Value, bool Transition)>? overrides) =>
        Limited(budget, (string.Empty, el.Index), () => CascadeElement(el, parent, options, staticMatches, overrides, -1));

    // Cascades one element or pseudo-element and charges it. When that would pass the limit, throws, or cascades it again with the
    // user-agent sheet's rules alone, which is what every element and pseudo-element not charged before then gets.
    private T Limited<T>(MatchBudget budget, (object, long) key, Func<T> cascade)
    {
        CascadeScratch s = GetScratch();
        var meter = new MatchMeter(budget, key);
        bool charged = budget.IsCharged(key);
        meter.UserAgentOnly = !charged && budget.Exceeded;
        meter.Allowance = charged || meter.UserAgentOnly ? long.MaxValue : budget.Max - budget.Spent;
        if (meter.UserAgentOnly && budget.Throws)
        {
            throw new CssLimitExceededException(CssLimit.MatchSteps, budget.Max);
        }

        MatchMeter? outer = s.Meter;
        s.Meter = meter;
        try
        {
            T result = cascade();
            if (meter.UserAgentOnly || (!meter.Over && budget.TryCharge(key, meter.Steps)))
            {
                return result;
            }

            if (budget.IsCharged(key))
            {
                // Another thread charged it meanwhile, so it keeps its rules.
                meter.Allowance = long.MaxValue;
                meter.Over = false;
                return cascade();
            }

            budget.Exceed();
            if (budget.Throws)
            {
                throw new CssLimitExceededException(CssLimit.MatchSteps, budget.Max);
            }

            meter.UserAgentOnly = true;
            meter.Allowance = long.MaxValue;
            meter.Over = false;
            return cascade();
        }
        finally
        {
            s.Meter = outer;
        }
    }

    // Told the selectors that matched each element it cascades.
    internal Action<Node, List<RuleSel>>? Matched;

    /// <summary>
    /// The <c>details</c> element whose <c>::details-content</c> box holds this element, or the null node: a child in the flat tree that is not
    /// the first <c>summary</c> child (HTML §15.5.5).
    /// </summary>
    private static Node DetailsOfContent(Node el)
    {
        Node up = el.Document!.Shadow.HasRoots ? el.FlatParent : el.Parent;
        if (up.IsNull || !up.IsElement || !ElementState.IsDetails(up) || up.IsShadowHost)
        {
            return default;
        }

        // Only a summary can be the first summary, and it is when none comes before it. Looking backwards keeps the sum over all children of
        // a details element linear: a later summary stops at the one before it.
        if (!IsSummary(el))
        {
            return up;
        }

        for (Node c = el.FlatPreviousSibling; !c.IsNull; c = c.FlatPreviousSibling)
        {
            if (IsSummary(c))
            {
                return up;
            }
        }

        return default;
    }

    private static bool IsSummary(Node n) => n.IsElement && n.Namespace == ElementNamespace.Html && n.LocalName == "summary";

    /// <summary>
    /// Whether the element's style inherits from a <c>::details-content</c> style rather than its parent element's: rules style that box
    /// somewhere and the element is in one. Such a style is not moved to a new parent style without a cascade.
    /// </summary>
    public bool InheritsFromDetailsContent(Node el) => !NoRuleStyles(PseudoElementKind.DetailsContent) && !DetailsOfContent(el).IsNull;

    // knownMode is the element's writing mode when a first pass had to work it out from var(), else -1.
    private ComputedStyle CascadeElement(Node el, ComputedStyle? parent, SelectorMatchOptions? options, NodeSlots<RuleSel[]?>? staticMatches, List<(StyleValue Value, bool Transition)>? overrides, int knownMode)
    {
        // CSS Pseudo-Elements 4 section 4.3: a details element's content inherits through its ::details-content box.
        if (parent is not null && options is not null && !NoRuleStyles(PseudoElementKind.DetailsContent) && DetailsOfContent(el) is { IsNull: false } details)
        {
            parent = CascadePseudo(details, "details-content", parent, options, false, null, false, false, -1, out _, out _) ?? parent;
        }

        // The picker of a drop-down select is what holds its options in the flat tree, so they inherit through it.
        if (parent is not null && options is not null && PickerHolding(el, parent, options) is { } picker)
        {
            parent = picker;
        }

        ComputedStyle style = CascadeRules(el, parent, options, staticMatches, overrides, knownMode, false);
        string? legacy = LegacyJustificationInstead(parent, style);
        bool baseSelect = HasBaseSelectAppearance(el, style) || IsBaseSelectOption(el, parent, options);
        return baseSelect || legacy is not null
            ? CascadeRules(el, parent, options, staticMatches, overrides, knownMode, baseSelect, legacy) : style;
    }

    private ComputedStyle CascadeRules(Node el, ComputedStyle? parent, SelectorMatchOptions? options, NodeSlots<RuleSel[]?>? staticMatches, List<(StyleValue Value, bool Transition)>? overrides, int knownMode, bool baseSelect, string? legacy = null)
    {
        CascadeScratch s = GetScratch();
        if (++s.Epoch == int.MaxValue)
        {
            Array.Clear(s.Stamp);
            s.Epoch = 1;
        }

        s.Touched.Clear();
        s.MaySubstitute = s.MayRollBack = false;
        s.ClearCustom();
        s.Sources.Clear();
        s.AttrHost.Clear();
        s.BucketMode = -1;
        s.ElCtx = ContextOf(el);
        s.Options = options;
        s.ContainerInclusive = false;

        // Sources of declarations: presentational hints, matching rules, then the style attribute.
        if (HintRule(el) is { } hr)
        {
            s.Sources.Add((hr, 0));
        }

        MatchRules(el, options, s, staticMatches);
        if (overrides is null && !baseSelect && legacy is null && !s.NoAuthor && options is not { InstanceRootPlusOne: > 0 })
        {
            Matched?.Invoke(el, s.Matched);
        }

        if (Db.HasContainerRules)
        {
            FilterContainers(el, options, s, false);
        }

        if (StyleAttributeRule(el) is { } ir)
        {
            s.Sources.Add((ir, 0));
        }

        if (baseSelect)
        {
            AddBaseSelectRules(el, options, s.Sources);
        }

        if (legacy is not null)
        {
            // Added only where `legacy` won, which it then replaces whatever declared it: an important user-agent declaration outranks all.
            s.Sources.Add((InlineRule("justify-items: " + legacy + " !important", DeclarationKind.Sheet)!, 0));
        }

        // A cascade with declarations that depend on more than the rules: nothing of it is shared or remembered by them.
        bool second = baseSelect || legacy is not null;

        if (s.NoAuthor)
        {
            s.Sources.RemoveAll(static source => source.Rule.Origin == StyleOrigin.Author);
        }

        if (s.Meter is { UserAgentOnly: false } meter)
        {
            foreach ((StyleRule rule, long _) in s.Sources)
            {
                meter.Steps += rule.MatchSteps;
            }
        }

        // CSS Positioned Layout 4 section 3: an element in the top layer with `display: contents` computes to `block` (Chrome 156 does).
        bool topLayer = options?.State?.FormState is { HasFullscreen: true } form && FormStateOverrides.FullscreenOf(form.Get(el.Index));

        // An element whose parent style and rules are those of one cascaded before has its style. Not where the answer reads the element or
        // its tree, such as for a rule that counts for another tree (see Remember for the rest). The root is one of a kind.
        bool shares = _known is not null && parent is not null && options is not { InstanceRootPlusOne: > 0 } && overrides is null && knownMode < 0 && !second && !s.MixedRanks && !s.Scoped;
        int flags = 0, hash = 0;
        if (shares)
        {
            flags = (s.ElCtx << 2) | (topLayer ? 2 : 0) | (el.Namespace == ElementNamespace.Svg && !IsOutermostSvg(el) ? 1 : 0);
            hash = KnownStyles.Hash(parent!, s.Sources, flags);
            if (_known!.Find(hash, parent!, s.Sources, flags) is { } held)
            {
                RestyleWork.Known++;
                s.Options = null;
                return held;
            }
        }

        // 1. Offer every declaration to its property. The custom ones are left out when the rules that declare them have been cascaded before.
        // Remembered winners are found again by the rules alone, so not where one rule counts for another tree than the element's.
        FindWinners(s, overrides is null && !second && !s.MixedRanks && !s.Scoped);
        bool known = s.Winners is not null;
        int offered = 0;
        foreach ((StyleRule rule, long spec) in s.Sources)
        {
            if ((++offered & 255) == 0)
            {
                CallerStop.Token.ThrowIfCancellationRequested();
            }

            if (known && (rule.Contents & RuleContents.Standard) == 0)
            {
                continue;
            }

            foreach (ParsedDeclaration d in rule.Parsed)
            {
                // One place in the cascade for the whole declaration: a shorthand has many values.
                Cand cand = MakeCand(s, rule, spec, d, null);
                foreach (StyleValue v in d.Values)
                {
                    if (!known || v.CustomName is null)
                    {
                        cand.V = v;
                        Offer(s, cand);
                    }
                }
            }
        }

        // 2. Writing mode and direction decide how logical properties map to physical ones.
        int mode = knownMode >= 0 ? knownMode : ComputeMode(el, s, parent);

        // 3. A logical declaration and its physical partner compete as one property (Cascade 5 §6.4).
        MergeLogical(s, mode);

        // 4. Roll back where a winner is revert, revert-layer or revert-rule.
        SubstitutedKeywords(el, s, parent);
        ResolveRollbacks(el, s, parent, mode);

        if (overrides is not null)
        {
            ApplyOverrides(s, overrides);
        }

        s.Touched.Sort();
        if (knownMode < 0 && SubstitutedMode(el, s, parent, mode) is var substituted && substituted != mode)
        {
            // The logical declarations were merged under the wrong mode: cascade the element again.
            int before = _styles.Published;
            ComputedStyle again = CascadeRules(el, parent, options, staticMatches, overrides, substituted, baseSelect, legacy);
            if (shares && _styles.Published != before)
            {
                Remember(hash, parent!, s, flags, again);
            }

            s.Options = null;
            return again;
        }

        // Remembered when the style is new: once every style is built, a restyle puts nothing here and so allocates nothing.
        int built = _styles.Published;
        ComputedStyle style = Finish(el, s, parent, mode, topLayer);
        if (shares && _styles.Published != built)
        {
            Remember(hash, parent!, s, flags, style);
        }

        // The options reach the document being styled; the thread's storage must not hold it until the next cascade.
        s.Options = null;
        return style;
    }

    private void Remember(int hash, ComputedStyle parent, CascadeScratch s, int flags, ComputedStyle style)
    {
        // The same rules give another style when env() or a container unit reads another value.
        if (style.UsesEnvironment || style.UsesContainerUnits)
        {
            return;
        }

        foreach ((StyleRule rule, long _) in s.Sources)
        {
            if ((rule.Contents & RuleContents.Attr) != 0)
            {
                return;
            }

            // Where trees have their own @keyframes, an animation-name of a sheet's rule means the sheet's, and one the element brings
            // itself means its tree's, which the rules do not tell.
            if (Db.HasScopedKeyframes && rule.Kind != DeclarationKind.Sheet && Declares(rule, AnimationNameId))
            {
                return;
            }
        }

        _known!.Add(hash, parent, s.Sources, flags, style);
    }

    private static bool Declares(StyleRule rule, int property)
    {
        foreach (ParsedDeclaration d in rule.Parsed)
        {
            foreach (StyleValue v in d.Values)
            {
                if (v.PropertyId == property)
                {
                    return true;
                }
            }
        }

        return false;
    }

    // Caller-supplied custom property values sit in the animation and transition origins (CSS Cascade 5 section 6.4): the animation origin beats every
    // normal declaration but loses to an important one of any origin, the transition origin beats everything.
    private static void ApplyOverrides(CascadeScratch s, List<(StyleValue Value, bool Transition)> overrides)
    {
        for (int pass = 0; pass < 2; pass++)
        {
            foreach ((StyleValue v, bool transition) in overrides)
            {
                if (transition != (pass == 1))
                {
                    continue;
                }

                string name = v.CustomName!;
                if (!transition && s.Custom.TryGetValue(name, out Cand won) && won.Tier >= 4)
                {
                    continue;
                }

                s.Custom[name] = new Cand { V = v };
            }
        }
    }

    // The rule index of each generated-box kind, looked up once instead of by name on every element. An engine is made only for a database
    // that is completely gathered, and nothing writes PseudoIndex or ScopedPseudoRules afterwards, so the table is built once.
    private sealed class KindRules
    {
        public readonly RuleIndex?[] Index = new RuleIndex?[(int)PseudoElementKind.PickerBackdrop + 1];

        /// <summary>For each <c>::scroll-button()</c> kind, whether a rule of a shadow tree that styles an element of another tree names it.</summary>
        public readonly bool[] Scoped = new bool[(int)PseudoElementKind.PickerBackdrop + 1];

        /// <summary>Whether any rule can give an element a <c>::scroll-button()</c> box.</summary>
        public bool ScrollButtonBoxes;
    }

    private KindRules? _kindRules;

    private RuleIndex? PseudoRulesOf(PseudoElementKind kind)
    {
        KindRules? k = Volatile.Read(ref _kindRules);
        if (k is null)
        {
            k = new KindRules();
            for (int i = 0; i < k.Index.Length; i++)
            {
                string name = PseudoNames.Of((PseudoElementKind)i);
                Db.PseudoIndex.TryGetValue(name, out k.Index[i]);
                if (PseudoNames.IsScrollButton((PseudoElementKind)i))
                {
                    foreach ((int _, string pseudo) in Db.ScopedPseudoRules.Keys)
                    {
                        k.Scoped[i] |= pseudo == name;
                    }

                    k.ScrollButtonBoxes |= k.Scoped[i] || (k.Index[i]?.Any(DeclaresContent) ?? false);
                }
            }

            Volatile.Write(ref _kindRules, k);
        }

        if ((uint)kind >= (uint)k.Index.Length)
        {
            // Not a kind: the name lookup says so, as it always has.
            _ = PseudoNames.Of(kind);
            return null;
        }

        return k.Index[(int)kind];
    }

    /// <summary>
    /// False when no element of the document can have a <c>::scroll-button()</c> box: a button needs a rule that gives it <c>content</c>,
    /// whatever else styles it. The renderer asks this before computing the buttons' styles for every element it builds.
    /// </summary>
    public bool MayHaveScrollButtons
    {
        get
        {
            _ = PseudoRulesOf(PseudoElementKind.ScrollButtonUp);
            return Volatile.Read(ref _kindRules)!.ScrollButtonBoxes;
        }
    }

    /// <summary>
    /// True when no rule can give an element a style for this generated box, so the answer is null whatever the element: no rule names it, or
    /// it is a <c>::scroll-button()</c> that only the user-agent sheet styles, which never gives one a box of its own (see
    /// <see cref="ComputePseudo(Node, string, ComputedStyle, SelectorMatchOptions?, bool, ComputedStyle?, bool)"/>). Decided once per kind from the rule set, not per element.
    /// </summary>
    public bool NoRuleStyles(PseudoElementKind kind)
    {
        RuleIndex? index = PseudoRulesOf(kind);
        if (!PseudoNames.IsScrollButton(kind))
        {
            return index is null;
        }

        // A directional name is one button with another name, which only the element's writing mode says: any directional rule may style it.
        KindRules k = Volatile.Read(ref _kindRules)!;
        if (kind <= PseudoElementKind.ScrollButtonInlineEnd)
        {
            for (PseudoElementKind other = PseudoElementKind.ScrollButtonUp; other <= PseudoElementKind.ScrollButtonInlineEnd; other++)
            {
                if (k.Index[(int)other] is { HasOwnSelectors: true } || k.Scoped[(int)other])
                {
                    return false;
                }
            }

            return true;
        }

        return index is null || (!index.HasOwnSelectors && !k.Scoped[(int)kind]);
    }

    // CSS Overflow 5 section 3.2: the physical and the flow-relative name of one direction are one scroll button, so the rules of both cascade
    // together. The index name of the other one, or null when the kind has none.
    private static string? ScrollButtonTwin(PseudoElementKind kind, ComputedStyle element)
    {
        if (kind > PseudoElementKind.ScrollButtonInlineEnd)
        {
            return null;
        }

        string mode = element.GetPropertyValue("writing-mode");
        bool rtl = element.GetPropertyValue("direction") == "rtl";
        bool vertical = mode.StartsWith("vertical", StringComparison.Ordinal) || mode.StartsWith("sideways", StringComparison.Ordinal);
        bool fromLeft = mode is "vertical-lr" or "sideways-lr";

        // CSS Writing Modes 4 section 6.3: inline text runs upwards under sideways-lr left to right, and under the other vertical modes right to left.
        bool upwards = rtl != (mode == "sideways-lr");

        // The physical names of block-start, block-end, inline-start and inline-end, in the order of their kinds.
        ReadOnlySpan<PseudoElementKind> physical = !vertical
            ? [PseudoElementKind.ScrollButtonUp, PseudoElementKind.ScrollButtonDown,
                rtl ? PseudoElementKind.ScrollButtonRight : PseudoElementKind.ScrollButtonLeft,
                rtl ? PseudoElementKind.ScrollButtonLeft : PseudoElementKind.ScrollButtonRight]
            : [fromLeft ? PseudoElementKind.ScrollButtonLeft : PseudoElementKind.ScrollButtonRight,
                fromLeft ? PseudoElementKind.ScrollButtonRight : PseudoElementKind.ScrollButtonLeft,
                upwards ? PseudoElementKind.ScrollButtonDown : PseudoElementKind.ScrollButtonUp,
                upwards ? PseudoElementKind.ScrollButtonUp : PseudoElementKind.ScrollButtonDown];
        PseudoElementKind other = kind >= PseudoElementKind.ScrollButtonBlockStart
            ? physical[kind - PseudoElementKind.ScrollButtonBlockStart]
            : (PseudoElementKind)((int)PseudoElementKind.ScrollButtonBlockStart + physical.IndexOf(kind));
        return PseudoNames.Of(other);
    }

    /// <summary>
    /// Computes the style of a generated box (<c>::before</c>, <c>::after</c>, <c>::marker</c>) of an element: the declarations
    /// of the rules whose selector ends in that pseudo-element and whose rest matches the element, inheriting from the
    /// element's own style (CSS Pseudo-Elements 4 section 3). Returns null when no rule applies.
    /// </summary>
    public ComputedStyle? ComputePseudo(Node el, string pseudo, ComputedStyle elementStyle, SelectorMatchOptions? options, bool highlight = false, ComputedStyle? highlightParent = null, bool force = false) =>
        ComputePseudo(el, pseudo, elementStyle, options, highlight, highlightParent, force, out _);

    // Apart, so that the closure is made for view transitions only.
    private static void KeepSelecting(List<RuleSel> matched, ViewTransitionPseudoElement pseudo) => matched.RemoveAll(m => !pseudo.Selects(m.Rule.Selectors!.Items[m.Sel]));

    /// <summary>The style of a view transition's pseudo-element: the author rules that select it over <paramref name="userAgentDeclarations"/>.</summary>
    public ComputedStyle ComputeViewTransition(Node root, ViewTransitionPseudoElement pseudo, ComputedStyle parent, SelectorMatchOptions? options, string userAgentDeclarations)
    {
        StyleRule? userAgent = userAgentDeclarations.Length > 0 ? InlineRule(userAgentDeclarations, DeclarationKind.Sheet) : null;
        return CascadePseudo(root, pseudo.IndexName, parent, options, false, null, true, false, -1, out _, out _, (pseudo, userAgent))!;
    }

    public static Node DocumentElementOf(Document document)
    {
        for (Node n = document.Root.FirstChild; !n.IsNull; n = n.NextSibling)
        {
            if (n.IsElement)
            {
                return n;
            }
        }

        throw new ArgumentException("The document has no document element.");
    }

    // What makes a pseudo-element's style depend on more than the rules, the document and the element's own style.
    private const SelectorDependencies ContextDeps = SelectorDependencies.Hover | SelectorDependencies.Active | SelectorDependencies.Focus | SelectorDependencies.FocusWithin
        | SelectorDependencies.Target | SelectorDependencies.ScriptFormState | SelectorDependencies.HostState | SelectorDependencies.CustomState | SelectorDependencies.LangOrDir;

    /// <summary>
    /// As above. <paramref name="contextual"/> says whether the answer, a style or none, can be different for the same element and element style:
    /// a rule that could match reads interaction, form or custom element state or sits in a container query, shadow tree rules can reach the
    /// element, or the style reads container units or <c>env()</c>.
    /// </summary>
    public ComputedStyle? ComputePseudo(Node el, string pseudo, ComputedStyle elementStyle, SelectorMatchOptions? options, bool highlight, ComputedStyle? highlightParent, bool force, out bool contextual) =>
        ComputePseudo(el, pseudo, elementStyle, options, highlight, highlightParent, force, false, -1, out contextual, out _);

    /// <summary>
    /// The style of a <c>::before</c> or <c>::after</c> that may generate a box. When no matching rule declares <c>content</c> it is <c>normal</c>
    /// (the property does not inherit), so no style is computed: <paramref name="boxless"/> is set and null returned. That answer depends on the
    /// matching alone, so <paramref name="contextual"/> speaks for it as it does for a style.
    /// </summary>
    public ComputedStyle? ComputeGeneratedBox(Node el, string pseudo, ComputedStyle elementStyle, SelectorMatchOptions? options, out bool contextual, out bool boxless) =>
        ComputePseudo(el, pseudo, elementStyle, options, false, null, false, true, -1, out contextual, out boxless);

    private ComputedStyle? ComputePseudo(Node el, string pseudo, ComputedStyle elementStyle, SelectorMatchOptions? options, bool highlight, ComputedStyle? highlightParent, bool force, bool boxOnly, int knownMode, out bool contextual, out bool boxless)
    {
        if (options?.Budget is { } budget)
        {
            return ComputePseudoLimited(budget, el, pseudo, elementStyle, options, highlight, highlightParent, force, boxOnly, out contextual, out boxless);
        }

        return CascadePseudo(el, pseudo, elementStyle, options, highlight, highlightParent, force, boxOnly, knownMode, out contextual, out boxless);
    }

    private ComputedStyle? ComputePseudoLimited(MatchBudget budget, Node el, string pseudo, ComputedStyle elementStyle, SelectorMatchOptions options, bool highlight, ComputedStyle? highlightParent, bool force, bool boxOnly, out bool contextual, out bool boxless)
    {
        object owner = boxOnly ? (pseudo, boxOnly) : pseudo;
        (ComputedStyle? Style, bool Contextual, bool Boxless) made = Limited(budget, (owner, (uint)el.Index | (long)options.Scrollbar << 32), () =>
        {
            ComputedStyle? style = CascadePseudo(el, pseudo, elementStyle, options, highlight, highlightParent, force, boxOnly, -1, out bool reads, out bool none);
            return (style, reads, none);
        });
        contextual = made.Contextual;
        boxless = made.Boxless;
        return made.Style;
    }

    private ComputedStyle? CascadePseudo(Node el, string pseudo, ComputedStyle elementStyle, SelectorMatchOptions? options, bool highlight, ComputedStyle? highlightParent, bool force, bool boxOnly, int knownMode, out bool contextual, out bool boxless,
        (ViewTransitionPseudoElement Pseudo, StyleRule? UserAgent)? transition = null)
    {
        contextual = false;
        boxless = false;
        // With force the style exists even when no rule styles this pseudo-element anywhere: the default highlight style of a name no rule uses.
        int buttonKind = PseudoNames.ScrollButtonKindOf(pseudo);
        string? twinName = buttonKind < 0 ? null : ScrollButtonTwin((PseudoElementKind)buttonKind, elementStyle);
        RuleIndex? twin = twinName is null ? null : Db.PseudoIndex.GetValueOrDefault(twinName);
        if (!Db.PseudoIndex.TryGetValue(pseudo, out RuleIndex? index) && twin is null && !force)
        {
            return null;
        }

        // A highlight style also exists when only an ancestor's does (highlight inheritance), with no rule of its own.
        bool inherits = highlight && (highlightParent is not null || force);

        // ::first-line and ::first-letter take a limited set of properties.
        int formatted = pseudo is "first-line" or "details-content::first-line" ? 1 : pseudo is "first-letter" or "details-content::first-letter" ? 2 : 0;
        CascadeScratch s = GetScratch();
        s.Buckets.Clear();
        s.Matched.Clear();
        s.AttrHost.Clear();
        bool userAgentOnly = s.Meter is { UserAgentOnly: true };
        (userAgentOnly ? index?.Shared ?? index : index)?.Collect(el, s.Buckets);
        (userAgentOnly ? twin?.Shared ?? twin : twin)?.Collect(el, s.Buckets);
        bool scopedPseudo = !userAgentOnly && Db.HasScopedRules && el.Document!.Shadow.HasRoots;
        contextual = PseudoNames.InShadowScope(el.Document!, el.Index) || ReadsContext(el, s.Buckets, options, PseudoNames.ScrollButtonKindOf(pseudo) >= 0);
        if (s.Buckets.Count == 0 && !inherits && !force && !scopedPseudo && transition is null)
        {
            return null;
        }

        s.CrossRanks.Clear();
        s.MixedRanks = false;
        s.Scoped = false;
        s.ElCtx = ContextOf(el);

        RestyleWork.PseudoMatched++;
        using (var lease = new MatchLease(options))
        {
            SelectorMatcher.FilterMatchingPseudo(el, s.Buckets, lease.Options, s.Matched, PseudoNames.ScrollPartKindOf(pseudo), s.Meter);
        }

        if (transition is not null)
        {
            KeepSelecting(s.Matched, transition.Value.Pseudo);
        }

        if (scopedPseudo)
        {
            ScopedPasses(el, options, s, pseudo);
            if (twinName is not null)
            {
                ScopedPasses(el, options, s, twinName);
            }
        }

        if (s.Meter is { UserAgentOnly: false } meter)
        {
            foreach (RuleSel m in s.Matched)
            {
                meter.Steps += m.Rule.MatchSteps;
            }
        }

        if (s.Matched.Count == 0 && !inherits && !force && transition is null)
        {
            return null;
        }

        // A scroll button has a box only when a rule gives it `content`, and the user-agent sheet never does: with nothing but the button defaults
        // matching, no rule styles it, as for ::before.
        if (!inherits && PseudoNames.ScrollButtonKindOf(pseudo) >= 0 && s.Matched.TrueForAll(static m => m.Rule.Origin == StyleOrigin.UserAgent))
        {
            return null;
        }

        if (boxOnly && !s.Matched.Exists(static m => (m.Rule.Contents & RuleContents.Content) != 0))
        {
            boxless = true;
            return null;
        }

        if (++s.Epoch == int.MaxValue)
        {
            Array.Clear(s.Stamp);
            s.Epoch = 1;
        }

        s.Touched.Clear();
        s.MaySubstitute = s.MayRollBack = false;
        s.ClearCustom();
        s.Sources.Clear();
        s.BucketMode = -1;
        if (++s.RuleEpoch == int.MaxValue)
        {
            Array.Clear(s.RuleStamp);
            s.RuleEpoch = 1;
        }

        foreach (RuleSel m in s.Matched)
        {
            long spec = Pack(m.Spec);
            int rid = m.Rule.Id;
            if (m.Rule.ScopeRoot >= 0)
            {
                Rank(el, s, m, s.RuleStamp[rid] != s.RuleEpoch);
            }

            if (s.RuleStamp[rid] == s.RuleEpoch)
            {
                int slot = s.RuleSlot[rid];
                long held = s.Sources[slot].Spec;
                if (m.Rule.CssScope is not null && (spec > held || spec == held && m.Hops < s.RuleHops[rid]))
                {
                    s.RuleHops[rid] = m.Hops;
                }

                if (spec > held)
                {
                    s.Sources[slot] = (m.Rule, spec);
                }
            }
            else
            {
                s.RuleStamp[rid] = s.RuleEpoch;
                s.RuleSlot[rid] = s.Sources.Count;
                s.Sources.Add((m.Rule, spec));
                if (m.Rule.CssScope is not null)
                {
                    s.RuleHops[rid] = m.Hops;
                    s.Scoped = true;
                }
            }
        }

        if (transition is { UserAgent: { } userAgent })
        {
            s.Sources.Add((userAgent, 0));
        }

        s.Options = options;
        // A scroll marker group and the scroll buttons are boxes beside their originating element's, so that element is not their query container;
        // the root's are inside its box (CSS Overflow 5 sections 3.2 and 3.4).
        s.ContainerInclusive = (pseudo != "scroll-marker-group" && PseudoNames.ScrollButtonKindOf(pseudo) < 0) || el.Equals(el.Document!.DocumentElement);
        if (Db.HasContainerRules)
        {
            FilterContainers(el, options, s, s.ContainerInclusive, beside: pseudo == "scroll-marker-group");
            if (s.Sources.Count == 0 && !inherits && !force && transition is null)
            {
                s.Options = null;
                return null;
            }
        }

        // Highlights and formatted parts drop declarations of their own, so they are not looked up by rules.
        FindWinners(s, !highlight && formatted == 0 && !s.Scoped);
        bool known = s.Winners is not null;
        int offered = 0;
        foreach ((StyleRule rule, long spec) in s.Sources)
        {
            if ((++offered & 255) == 0)
            {
                CallerStop.Token.ThrowIfCancellationRequested();
            }

            if (known && (rule.Contents & RuleContents.Standard) == 0)
            {
                continue;
            }

            foreach (ParsedDeclaration d in rule.Parsed)
            {
                Cand cand = MakeCand(s, rule, spec, d, null);
                foreach (StyleValue v in d.Values)
                {
                    if ((!known || v.CustomName is null) && (!highlight || HighlightProperties.Applies(v)) && (formatted == 0 || FormattedPartProperties.Applies(v, formatted == 2)))
                    {
                        cand.V = v;
                        Offer(s, cand);
                    }
                }
            }
        }

        contextual |= OfferPartState(el, pseudo, options, s);

        if (inherits)
        {
            // Highlight inheritance (CSS Pseudo-Elements 4 section 3.2): what no rule sets comes from the parent's highlight style, even for
            // properties that do not inherit (background-color, text-decoration-line), at the lowest priority. A value the parent's highlight
            // only took from its own element is not passed on: color stays the originating element's (currentColor).
            foreach (int id in HighlightProperties.Ids)
            {
                if (highlightParent is not null && s.Stamp[id] != s.Epoch && highlightParent.IsDeclared(id) && highlightParent.Get(id) is { IsInitial: false } inheritedValue)
                {
                    Offer(s, new Cand { V = FromHighlightParent(highlightParent, id, inheritedValue) });
                }
            }
        }

        int mode = knownMode >= 0 ? knownMode : ComputeMode(el, s, elementStyle);
        MergeLogical(s, mode);
        SubstitutedKeywords(el, s, elementStyle);
        ResolveRollbacks(el, s, elementStyle, mode);
        s.Touched.Sort();
        if (knownMode < 0 && SubstitutedMode(el, s, elementStyle, mode) is var substituted && substituted != mode)
        {
            return CascadePseudo(el, pseudo, elementStyle, options, highlight, highlightParent, force, boxOnly, substituted, out contextual, out boxless, transition);
        }

        ComputedStyle built = Finish(el, s, elementStyle, mode);
        contextual |= built.UsesContainerUnits || built.UsesEnvironment;
        s.Options = null;
        return built;
    }

    // A highlight inherits computed values too. For a property that inherits anyway the parent's table for children holds them; for the others the value is
    // made here, once per distinct text, so that styles built from it can still be shared.
    private StyleValue FromHighlightParent(ComputedStyle parent, int id, StyleValue value)
    {
        if (PropertyIds.InheritedSlot[id] is var slot && slot >= 0)
        {
            return parent.InheritedByChildren[slot] ?? value;
        }

        StyleValue finished = parent.Finished(id, value);
        if (ReferenceEquals(finished, value))
        {
            return value;
        }

        if (!_highlightLengths.TryGet((value, finished.Text), out StyleValue? known))
        {
            _highlightLengths.Add((value, finished.Text), known = finished);
        }

        return known;
    }

    private readonly BoundedCache<(StyleValue From, string Text), StyleValue> _highlightLengths = new(1024);

    private static bool ReadsContext(Node el, List<List<RuleSel>> candidates, SelectorMatchOptions? options, bool scrollButton)
    {
        foreach (List<RuleSel> bucket in candidates)
        {
            foreach (RuleSel m in bucket)
            {
                // The user-agent rule for a disabled scroll button reads the host's disabled set, which its caches follow per button.
                ComplexSelector selector = m.Rule.Selectors!.Items[m.Sel];
                if ((m.Rule.Container is not null || ((selector.Deps & ContextDeps) != 0 && !(scrollButton && m.Rule.Origin == StyleOrigin.UserAgent)))
                    && SelectorMatcher.SubjectCouldMatch(el, selector, options))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>
    /// The style of an element's <c>::selection</c> (CSS Pseudo-Elements 4 section 3): the highlight properties from the matching rules,
    /// else from the parent element's highlight style, else from the element's own style. Null when neither the element nor an ancestor has
    /// a matching rule. Parents are computed first with an explicit loop, so depth never recurses; every step is cached in <paramref name="cache"/>.
    /// </summary>
    public ComputedStyle? ComputeHighlight(Node el, PseudoElementKind kind, Func<int, ComputedStyle> styleOf, PseudoStyleCache cache, SelectorMatchOptions? options)
    {
        Arena a = el.Document!.Arena;
        var chain = new List<int>();
        for (int i = el.Index; i >= 0 && a.Kind[i] == (byte)NodeKind.Element; i = a.Parent[i])
        {
            chain.Add(i);
        }

        string name = PseudoNames.Of(kind);
        ComputedStyle? parent = null;
        for (int k = chain.Count - 1; k >= 0; k--)
        {
            int idx = chain[k];
            long key = PseudoNames.Key(idx, kind);
            if (!cache.TryGetValue(key, out ComputedStyle? own))
            {
                own = cache.GetOrAdd(key, ComputePseudo(new Node(el.Document, idx), name, styleOf(idx), options, true, parent));
            }

            parent = own;
        }

        return parent;
    }

    /// <summary>
    /// The style of an element's highlight pseudo-element by its index name (<c>selection</c>, <c>spelling-error</c>, <c>grammar-error</c>, <c>target-text</c> or
    /// <c>highlight(name)</c>), as <see cref="ComputeHighlight"/> but never null: with no rule on the element or an ancestor it is the default highlight style,
    /// the element's own inherited values with every highlight property at its initial value. <paramref name="keyOf"/> gives the cache key of an element's
    /// highlight; its lowest bit must be clear, which <paramref name="cache"/> uses to keep the default under the key with the bit set.
    /// </summary>
    public ComputedStyle ComputeNamedHighlight(Node el, string name, Func<int, long> keyOf, Func<int, ComputedStyle> styleOf, ConcurrentDictionary<long, ComputedStyle?> cache, SelectorMatchOptions? options)
    {
        Arena a = el.Document!.Arena;
        // Highlights inherit along the flat tree, as elements do (CSS Scoping 1 section 2.2, CSS Pseudo-Elements 4 section 3.3).
        bool flat = el.Document.Shadow.HasRoots;
        var chain = new List<int>();
        for (int i = el.Index; i >= 0 && a.Kind[i] == (byte)NodeKind.Element; i = flat ? el.Document.Shadow.FlatParent(a, i) : a.Parent[i])
        {
            chain.Add(i);
        }

        ComputedStyle? parent = null;
        for (int k = chain.Count - 1; k >= 0; k--)
        {
            int idx = chain[k];
            long key = keyOf(idx);
            if (!cache.TryGetValue(key, out ComputedStyle? own))
            {
                own = cache.GetOrAdd(key, ComputePseudo(new Node(el.Document, idx), name, styleOf(idx), options, true, parent));
            }

            parent = own;
        }

        if (parent is not null)
        {
            return parent;
        }

        long defaultKey = keyOf(el.Index) | 1;
        if (!cache.TryGetValue(defaultKey, out ComputedStyle? def))
        {
            def = cache.GetOrAdd(defaultKey, ComputePseudo(el, name, styleOf(el.Index), options, true, null, true));
        }

        return def!;
    }

    // Drops the sources whose enclosing @container conditions are not true for the element (CSS Conditional 5 §5.4: a rule applies only when its
    // condition is true; unknown, which includes having no size or no container, does not apply it).
    private static void FilterContainers(Node el, SelectorMatchOptions? options, CascadeScratch s, bool inclusive, bool beside = false)
    {
        ContainerEnv? env = options?.Containers;
        MatchMeter? meter = s.Meter;
        s.CondMemo.Clear();
        int w = 0;
        for (int i = 0; i < s.Sources.Count; i++)
        {
            (StyleRule rule, long spec) = s.Sources[i];
            if (rule.Container is not { } condition)
            {
                s.Sources[w++] = (rule, spec);
                continue;
            }

            // A rule of @starting-style is part of the starting style only. The mark alone needs no container environment.
            bool starting = condition.NeedsStarting;
            if (starting && !s.Starting)
            {
                continue;
            }

            if (condition is { Starting: true, Outer: null }
                || (env is not null && ContainerEvaluator.Holds(condition, el.Index, inclusive, env, s.CondMemo, meter, beside)))
            {
                s.Sources[w++] = (rule, spec);
                s.SawStarting |= starting;
            }
        }

        s.Sources.RemoveRange(w, s.Sources.Count - w);
    }

    // The nearest query container of each physical axis for the cq units of an element (CSS Conditional 5 §7): an ancestor that accepts size queries on
    // that axis. When it has no size from the caller the axis, like one with no container, falls back to the small viewport.
    private static ContainerBox? ContainerBoxFor(Node el, CascadeScratch s)
    {
        if (s.Options?.Containers is not { } env)
        {
            return null;
        }

        return ContainerBoxAbove(s.ContainerInclusive ? el.Index : env.ParentElement(el.Index), env);
    }

    /// <summary>The query containers of each physical axis for container units, searched from <paramref name="a"/> upward.</summary>
    internal static ContainerBox? ContainerBoxAbove(int a, ContainerEnv env)
    {
        var box = new ContainerBox();
        bool doneW = false, doneH = false;
        for (int guard = 0; a >= 0 && !(doneW && doneH) && guard < (1 << 20); a = env.ParentElement(a), guard++)
        {
            ComputedStyle? style = env.StyleOf(a);
            if (style is null || style.ContainerTraits.Type == 0)
            {
                continue;
            }

            if (!doneW && ContainerEvaluator.Eligible(style.ContainerTraits, style.Mode, ContainerNeed.Width))
            {
                doneW = true;
                if (env.Sizes.TryGet(a, out ContainerSize size))
                {
                    box.Width = size.Width;
                    box.HasWidth = true;
                }
            }

            if (!doneH && ContainerEvaluator.Eligible(style.ContainerTraits, style.Mode, ContainerNeed.Height))
            {
                doneH = true;
                if (env.Sizes.TryGet(a, out ContainerSize size))
                {
                    box.Height = size.Height;
                    box.HasHeight = true;
                }
            }
        }

        return box.HasWidth || box.HasHeight ? box : null;
    }

    private static void Offer(CascadeScratch s, in Cand c)
    {
        StyleValue v = c.V!;
        if (v.CustomName is { } name)
        {
            ref Cand cur = ref CollectionsMarshal.GetValueRefOrAddDefault(s.Custom, name, out bool held);
            if (!held || Cand.Compare(c, cur) > 0)
            {
                cur = c;
            }

            return;
        }

        s.MaySubstitute |= v.Pending || v.NeedsAttrs;
        s.MayRollBack |= IsRollback(v.Keyword);
        int id = v.PropertyId;
        if (s.Stamp[id] != s.Epoch)
        {
            s.Stamp[id] = s.Epoch;
            s.Best[id] = c;
            s.Touched.Add(id);
        }
        else if (Cand.Compare(c, s.Best[id]) > 0)
        {
            s.Best[id] = c;
        }
    }

    private int ComputeMode(Node el, CascadeScratch s, ComputedStyle? parent)
    {
        if (!s.Has(PropertyIds.WritingMode) && !s.Has(PropertyIds.Direction) && !s.Has(PropertyIds.TextOrientation))
        {
            // The three properties are inherited and nothing declares them: the element has its parent's writing mode and direction (the initial
            // ones, horizontal-tb and ltr, under the root).
            return parent?.Mode ?? 0;
        }

        string wm = ModeKeyword(el, s, PropertyIds.WritingMode, parent);
        string dir = ModeKeyword(el, s, PropertyIds.Direction, parent);
        return LogicalMap.ModeIndex(wm, dir == "rtl", ModeKeyword(el, s, PropertyIds.TextOrientation, parent));
    }

    // The writing mode of an element that writes writing-mode, direction or text-orientation with var(). The custom properties they read do
    // not depend on the mode, so they are worked out from the finished cascade; any other element keeps the mode it has.
    private int SubstitutedMode(Node el, CascadeScratch s, ComputedStyle? parent, int mode)
    {
        if (!IsPending(s, PropertyIds.WritingMode) && !IsPending(s, PropertyIds.Direction) && !IsPending(s, PropertyIds.TextOrientation))
        {
            return mode;
        }

        int n = s.Touched.Count;
        for (int i = 0; i < n; i++)
        {
            s.KeyIds[i] = s.Touched[i];
            StyleValue v = s.Best[s.KeyIds[i]].V!;
            s.KeyVals[i] = v.NeedsAttrs && v.AttrElement.IsNull ? BindAttrs(el, AttrOwner(el, s, s.Best[s.KeyIds[i]].Rule), s.Best[s.KeyIds[i]].Rule, s, v) : v;
        }

        int[] ids = s.KeyIds.AsSpan(0, n).ToArray();
        StyleValue[] vals = s.KeyVals.AsSpan(0, n).ToArray();
        CustomWinners? winners = s.Winners ?? SortWinners(el, s);
        string[] names = winners?.Names ?? s.KeyCNames.AsSpan(0, s.Custom.Count).ToArray();
        StyleValue[] values = winners?.Values ?? s.KeyCVals.AsSpan(0, s.Custom.Count).ToArray();
        EnvironmentValues? previous = EnvironmentVariables.Enter(s.Options?.Environment);
        ElementConditions.Element outer = ElementConditions.Enter(this, parent, ids, vals);
        try
        {
            CustomProps custom = CustomFor(parent, ids, vals, names, values, winners?.ValuesHash ?? HashOfCustom(values));
            Dictionary<ParsedDeclaration, ShorthandExpansion?>? expansions = null;

            string Keyword(int id)
            {
                int at = Array.BinarySearch(ids, id);
                StyleValue? v = at < 0 ? null : ResolveValue(id, vals[at], parent, custom, ref expansions);
                return v?.Text.AsciiLower() ?? (parent is null ? ComputedStyle.InitialOf(id).Text : parent.Get(id).Text);
            }

            string wm = Keyword(PropertyIds.WritingMode);
            bool rtl = Keyword(PropertyIds.Direction) == "rtl";
            return LogicalMap.ModeIndex(wm, rtl, Keyword(PropertyIds.TextOrientation));
        }
        finally
        {
            EnvironmentVariables.Leave(previous);
            ElementConditions.Leave(outer);
        }
    }

    private static bool IsPending(CascadeScratch s, int id) => s.Has(id) && s.Best[id].V!.Pending;

    /// <summary>The keyword of a small keyword property (inherited) at this point of the cascade, with inheritance applied.</summary>
    private string ModeKeyword(Node el, CascadeScratch s, int id, ComputedStyle? parent)
    {
        Cand? best = s.Has(id) ? s.Best[id] : null;
        if (best is { } b && IsRollback(b.V!.Keyword))
        {
            best = Rescan(el, s, parent, id, null, 0, b);
        }

        string fallback = parent is null ? ComputedStyle.InitialOf(id).Text : parent.Get(id).Text;
        if (best is not { } w)
        {
            return fallback;
        }

        StyleValue v = w.V!;
        if (v.Keyword is CssWideKeyword.Inherit or CssWideKeyword.Unset || v.Pending)
        {
            return fallback;
        }

        if (v.Keyword == CssWideKeyword.Initial)
        {
            return ComputedStyle.InitialOf(id).Text;
        }

        return v.Text.AsciiLower();
    }

    private static bool IsRollback(CssWideKeyword k) => k is CssWideKeyword.Revert or CssWideKeyword.RevertLayer or CssWideKeyword.RevertRule;

    private static void MergeLogical(CascadeScratch s, int mode)
    {
        int count = s.Touched.Count;
        for (int i = 0; i < count; i++)
        {
            int id = s.Touched[i];
            int phys = LogicalMap.Physical(id, mode);
            if (phys < 0)
            {
                continue;
            }

            Cand c = s.Best[id];
            if (s.Stamp[phys] != s.Epoch)
            {
                s.Stamp[phys] = s.Epoch;
                s.Best[phys] = c;
                s.Touched.Add(phys);
            }
            else if (Cand.Compare(c, s.Best[phys]) > 0)
            {
                s.Best[phys] = c;
            }

            s.Stamp[id] = 0;
        }

        // Drop the logical ids that were merged away.
        DropUnstamped(s);
    }

    // Removes the touched ids whose slot was cleared, keeping the order of the rest.
    private static void DropUnstamped(CascadeScratch s)
    {
        int w = 0;
        for (int r = 0; r < s.Touched.Count; r++)
        {
            int id = s.Touched[r];
            if (s.Stamp[id] == s.Epoch)
            {
                s.Touched[w++] = id;
            }
        }

        s.Touched.RemoveRange(w, s.Touched.Count - w);
    }

    private void ResolveRollbacks(Node el, CascadeScratch s, ComputedStyle? parent, int mode)
    {
        for (int i = 0; s.MayRollBack && i < s.Touched.Count; i++)
        {
            int id = s.Touched[i];
            if (IsRollback(s.Best[id].V!.Keyword))
            {
                Cand c = s.Best[id];
                Cand? r = Rescan(el, s, parent, id, null, mode, c);
                if (r is { } rc)
                {
                    // The winner is the declaration the rollback fell back to; the value remembers the keyword for ComputedStyle.GetSpecified.
                    rc.V = _rollbacks.Get(rc.V!, c.V!);
                    s.Best[id] = rc;
                }
                else
                {
                    // Nothing left to fall back to: the property is unset, which the value says while remembering the keyword.
                    c.V = _rollbacks.Get(c.V!, c.V!);
                    s.Best[id] = c;
                }
            }
        }

        DropUnstamped(s);

        List<string> drop = s.DropKeys;
        List<KeyValuePair<string, Cand>> replace = s.ReplaceKeys;
        drop.Clear();
        replace.Clear();
        foreach (KeyValuePair<string, Cand> kv in s.Custom)
        {
            if (IsRollback(kv.Value.V!.Keyword))
            {
                Cand? r = Rescan(el, s, parent, -1, kv.Key, mode, kv.Value);
                if (r is { } rc)
                {
                    replace.Add(new KeyValuePair<string, Cand>(kv.Key, rc));
                }
                else
                {
                    drop.Add(kv.Key);
                }
            }
        }

        foreach (string k in drop)
        {
            s.Custom.Remove(k);
        }

        foreach (KeyValuePair<string, Cand> kv in replace)
        {
            s.Custom[kv.Key] = kv.Value;
        }

        s.KeywordCustom = null;
    }

    /// <summary>
    /// Evaluates the cascade for one property again with the declarations a rollback sets aside left out, repeating while
    /// the new winner is a rollback too. Null means nothing is left: the property then takes its default.
    /// </summary>
    private Cand? Rescan(Node el, CascadeScratch s, ComputedStyle? parent, int slot, string? custom, int mode, Cand first)
    {
        Exclusions ex = s.Ex;
        ex.Reset();
        Cand cur = first;

        // The candidates in cascade order, strongest first. Every rollback only adds exclusions, so a candidate skipped as
        // excluded stays excluded: one walk down the list finds each next winner instead of re-reading the whole list.
        List<Cand>? bucket = Bucket(s, custom, slot, mode);
        bucket?.Sort(static (x, y) => Cand.Compare(y, x));
        int pos = 0;
        for (int guard = 0; guard < 64; guard++)
        {
            switch (cur.V!.Keyword)
            {
                case CssWideKeyword.Revert:
                    ex.OriginClasses |= 1 << Exclusions.ClassOf(cur.Tier);
                    break;
                case CssWideKeyword.RevertLayer:
                    // Element-attached declarations (a style attribute) are a layer of their own (CSS Cascade 5 section 6.4).
                    if (cur.IsElementAttached)
                    {
                        ex.AttachedClasses |= 1 << Exclusions.ClassOf(cur.Tier);
                    }
                    else if (cur.Tier == 2)
                    {
                        ex.Layers.Add((cur.Tier, cur.LayerKey));
                    }
                    else
                    {
                        ex.Tree = Db.Layers;
                        ex.LayerCuts.Add((Exclusions.ClassOf(cur.Tier), ex.NormalRank(cur)));
                        if (ex.ReturnsToImportantRevert(cur))
                        {
                            return null;
                        }
                    }

                    break;
                case CssWideKeyword.RevertRule:
                    ex.Rules.Add(cur.Rule!);
                    if (cur.Tier >= 4 && cur.Tier != 2 && !cur.IsElementAttached)
                    {
                        ex.ImportantReverts.Add(cur);
                    }

                    break;
                default:
                    return cur;
            }

            bool found = false;
            Cand best = default;
            while (bucket is not null && pos < bucket.Count)
            {
                Cand c = bucket[pos++];
                if (!ex.Excludes(c))
                {
                    Keyworded(el, s, parent, ref c);
                    best = c;
                    found = true;
                    break;
                }
            }

            if (!found)
            {
                return null;
            }

            cur = best;
        }

        return null;
    }

    private List<Cand>? Bucket(CascadeScratch s, string? custom, int slot, int mode)
    {
        if (s.BucketMode != mode || s.SlotBuckets is null)
        {
            s.SlotBuckets ??= [];
            s.CustomBuckets ??= new Dictionary<string, List<Cand>>(StringComparer.Ordinal);
            s.SlotBuckets.Clear();
            s.CustomBuckets.Clear();
            s.ListsInUse = 0;
            s.BucketMode = mode;
            foreach ((StyleRule rule, long spec) in s.Sources)
            {
                foreach (ParsedDeclaration d in rule.Parsed)
                {
                    foreach (StyleValue v in d.Values)
                    {
                        Cand c = MakeCand(s, rule, spec, d, v);
                        if (v.CustomName is { } name)
                        {
                            if (!s.CustomBuckets.TryGetValue(name, out List<Cand>? cl))
                            {
                                s.CustomBuckets[name] = cl = s.TakeList();
                            }

                            cl.Add(c);
                        }
                        else
                        {
                            int key = SlotOf(v.PropertyId, mode);
                            if (!s.SlotBuckets.TryGetValue(key, out List<Cand>? sl))
                            {
                                s.SlotBuckets[key] = sl = s.TakeList();
                            }

                            sl.Add(c);
                        }
                    }
                }
            }
        }

        if (custom is not null)
        {
            return s.CustomBuckets!.GetValueOrDefault(custom);
        }

        return s.SlotBuckets.GetValueOrDefault(slot);
    }

    // ---- attr() (CSS Values 5 section 8.7) ----

    // A value made for an element: the element's attribute values are part of what the style is a function of, so values are interned by them and elements
    // that read the same attribute values still share one style.
    // They are held weakly: the styles that use one keep it, and an attribute that keeps changing leaves none behind.
    private readonly WeakCache<(StyleValue, string), StyleValue> _attrBound = new();

    // The common value reads one attribute (the user-agent sheet's `size` is one): it is looked up by the attribute's text as a span, so a restyle that
    // finds the value already bound allocates nothing. Values that read several attributes, or an attribute that holds an attr() of its own, take the
    // signature string.
    private sealed class SingleAttrBinds
    {
        public readonly WeakCache<string, StyleValue> ByValue = new(StringComparer.Ordinal);
        public StyleValue? Absent;
    }

    // Weak in the value too: one from a style attribute goes with its rule.
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<StyleValue, SingleAttrBinds> _attrBoundSingle = [];

    /// <summary>
    /// True once a style read <c>sibling-index()</c> or <c>sibling-count()</c>: from then on a change of an element's children restyles the children.
    /// </summary>
    internal bool CountsTree => Volatile.Read(ref _countsTree) || Db.ContainersCountTree;

    private bool _countsTree;

    // Some custom property was written with sibling-index() or sibling-count(). An unregistered one keeps the function as text (CSS Values 5,
    // tree counting), so from then on a value that reads var() is made for its element.
    private bool _customCountsTree;

    private bool _keepsRandom;

    // Each parent's element children are numbered once per document, so a long list costs one walk and not one for every child.
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<Document, System.Collections.Concurrent.ConcurrentDictionary<int, (int Index, int Count)>> _positions = [];

    private (int Index, int Count) PositionOf(Node el)
    {
        System.Collections.Concurrent.ConcurrentDictionary<int, (int Index, int Count)> known = _positions.GetValue(el.Document!, static _ => new());
        if (known.TryGetValue(el.Index, out (int Index, int Count) position))
        {
            return position;
        }

        Node parent = el.Parent;
        if (parent.IsNull)
        {
            return (1, 1);
        }

        var children = new List<int>();
        for (Node child = parent.FirstChild; !child.IsNull; child = child.NextSibling)
        {
            if (child.IsElement)
            {
                children.Add(child.Index);
            }
        }

        for (int i = 0; i < children.Count; i++)
        {
            known[children[i]] = (i + 1, children.Count);
        }

        return known.TryGetValue(el.Index, out position) ? position : (1, 1);
    }

    private void BindCountingVars(Node el, CascadeScratch s, ReadOnlySpan<int> ids, Span<StyleValue> vals)
    {
        (int Index, int Count)? at = null;
        for (int i = 0; i < vals.Length; i++)
        {
            StyleValue v = vals[i];
            if (!v.Pending || v.CustomName is not null || !v.AttrElement.IsNull || !VarSubstitution.ContainsVar(v.Tokens))
            {
                continue;
            }

            (int index, int count) = at ??= AttrOwner(el, s, s.Best[ids[i]].Rule) == el ? PositionOf(el) : (1, 1);
            (StyleValue, string) key = (v, "$" + index.ToString(System.Globalization.CultureInfo.InvariantCulture) + "/" + count.ToString(System.Globalization.CultureInfo.InvariantCulture));
            vals[i] = _attrBound.TryGet(key, out StyleValue made) ? made : _attrBound.GetOrAdd(key, v.ForCounting(el, index, count));
        }
    }

    // el is the element styled, owner the one whose attributes are read.
    private StyleValue BindAttrs(Node el, Node owner, StyleRule? rule, CascadeScratch s, StyleValue v)
    {
        if (v.CallsFunction)
        {
            return BindCall(el, owner, rule, s, v);
        }

        if (v.CountsTree)
        {
            Volatile.Write(ref _countsTree, true);
            // A rule of an outer tree reaching in through ::part() learns nothing of the shadow tree's shape: both functions give 1.
            (int index, int count) = owner == el ? PositionOf(el) : (1, 1);
            (StyleValue, string) counted = (v, AttrSignature(owner, v) + "#" + index + "/" + count);
            return _attrBound.TryGet(counted, out StyleValue made) ? made : _attrBound.GetOrAdd(counted, v.ForElement(owner, index, count));
        }

        el = owner;
        if (v.AttrNames is { Length: 1 } one && !v.DrawsRandom)
        {
            SingleAttrBinds binds = _attrBoundSingle.GetValue(v, static _ => new SingleAttrBinds());
            if (!el.TryGetAttributeValue(one[0], out ReadOnlySpan<char> text))
            {
                return binds.Absent ??= v.ForElement(el);
            }

            if (!text.Contains("attr(", StringComparison.OrdinalIgnoreCase))
            {
                if (binds.ByValue.TryGetAlternate(text, out StyleValue hit))
                {
                    return hit;
                }

                return binds.ByValue.GetOrAdd(text.ToString(), v.ForElement(el));
            }
        }

        (StyleValue, string) key = (v, AttrSignature(el, v));
        return _attrBound.TryGet(key, out StyleValue bound) ? bound : _attrBound.GetOrAdd(key, v.ForElement(el));
    }

    // A custom function's name is looked up from the tree of the rule that writes the call, and its body may read the element itself, so
    // what such a value is made for is the tree, and the element too where some function reads one.
    private StyleValue BindCall(Node el, Node owner, StyleRule? rule, CascadeScratch s, StyleValue v)
    {
        // A sheet on its own stands for no tree: its rule reads names from the tree it was matched in.
        int tree = rule is null ? TreeScopeOf(owner)
            : Db.SharedScopes.Contains(rule.ScopeRoot) && Db.TreeOfRank.TryGetValue(s.RankLo[rule.Id], out int matched) ? Db.ScopeOf(matched)
            : Math.Max(rule.ScopeRoot, -1);
        int index = 0, count = 0;
        string read = string.Empty;
        if (Db.FunctionsReadElement || v.CountsTree)
        {
            Volatile.Write(ref _countsTree, true);
            (index, count) = owner == el ? PositionOf(el) : (1, 1);
            var sb = new StringBuilder().Append(owner.Index).Append('#').Append(index).Append('/').Append(count);

            // A body names its attributes where the value does not, so all of them are part of what the value is made for.
            foreach (Attr a in owner.Attributes)
            {
                ReadOnlySpan<char> text = a.Value;
                sb.Append(a.LocalName.Length).Append(':').Append(a.LocalName).Append(text.Length).Append(':').Append(text);
            }

            read = sb.ToString();
        }

        // The @container rules of function bodies are asked here, and which of them hold is part of what the value is made for.
        HashSet<ContainerCondition>? held = null;
        string answers = string.Empty;
        if (Db.FunctionContainers.Count > 0 && s.Options?.Containers is { } env)
        {
            held = [];
            var memo = new Dictionary<ContainerCondition, bool>(ReferenceEqualityComparer.Instance);
            foreach (ContainerCondition condition in Db.FunctionContainers)
            {
                if (ContainerEvaluator.Holds(condition, el.Index, s.ContainerInclusive, env, memo, s.Meter))
                {
                    held.Add(condition);
                    answers += condition.Id + ",";
                }
            }
        }

        (StyleValue, string) key = (v, "@" + tree + "/" + read + "|" + answers + "|" + AttrSignature(owner, v));
        return _attrBound.TryGet(key, out StyleValue made) ? made : _attrBound.GetOrAdd(key, v.ForElement(owner, index, count, tree, held));
    }

    // The scope number of the tree an element is in: -1 for the document.
    private int TreeScopeOf(Node el)
    {
        Arena a = el.Document!.Arena;
        int root = Node.RootIndex(a, el.Index);
        return a.Kind[root] == (byte)NodeKind.ShadowRoot && KeyOf(el.Document!, root) is int tree ? Db.ScopeOf(tree) : -1;
    }

    // The attribute values an attr() in the value can read, as one string: the named attributes (the lengths keep one value from running into the next), or
    // every attribute when the names are not known from the tokens or an attribute value holds an attr() of its own, which can name any other.
    private static string AttrSignature(Node el, StyleValue v)
    {
        var sb = new StringBuilder();
        if (v.DrawsRandom)
        {
            // An element-scoped value is the element's own.
            sb.Append("#r").Append(el.Index).Append(';');
        }

        string[]? names = v.AttrNames;
        if (names is not null)
        {
            bool all = false;
            foreach (string n in names)
            {
                if (el.GetAttribute(n) is { } val)
                {
                    sb.Append(val.Length).Append(':').Append(val);
                    all |= val.Contains("attr(", StringComparison.OrdinalIgnoreCase);
                }
                else
                {
                    sb.Append('-');
                }

                sb.Append(';');
            }

            if (!all)
            {
                return sb.ToString();
            }

            sb.Clear();
        }

        sb.Append('*');
        foreach (Attr a in el.Attributes)
        {
            string name = a.LocalName;
            ReadOnlySpan<char> val = a.Value;
            sb.Append(name.Length).Append(':').Append(name).Append(val.Length).Append(':').Append(val).Append(';');
        }

        return sb.ToString();
    }

    // The element an attr() in a declaration reads: the one the style is for, except that a rule that matched through ::part() reads the host its selector matched.
    private static Node AttrOwner(Node el, CascadeScratch s, StyleRule? rule) =>
        rule is not null && s.AttrHost.Count > 0 && s.AttrHost.TryGetValue(rule.Id, out int host) ? new Node(el.Document!, host) : el;

    // One copy of a declared value for each keyword its attr() has given, since a style is shared by the values it was built from. Weak in the
    // declared value: the copies go with the declaration.
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<StyleValue, StyleValue?[]> _keyworded = [];

    private StyleValue WithKeyword(StyleValue v, CssWideKeyword keyword)
    {
        StyleValue?[] copies = _keyworded.GetValue(v, static _ => new StyleValue?[(int)CssWideKeyword.RevertRule + 1]);
        ref StyleValue? copy = ref copies[(int)keyword];
        return Volatile.Read(ref copy) ?? Interlocked.CompareExchange(ref copy, v.WithKeyword(keyword), null) ?? copy!;
    }

    // ---- building the style ----

    private ComputedStyle Finish(Node el, CascadeScratch s, ComputedStyle? parent, int mode, bool topLayer = false)
    {
        // The key: everything the resolved style is a function of (the parent style and the winning declarations). It is built
        // in the scratch buffers; arrays are made only when no shared style has this key.
        int n = s.Touched.Count;
        int[] ids = s.KeyIds;
        StyleValue[] vals = s.KeyVals;
        bool svgChild = el.Namespace == ElementNamespace.Svg && !IsOutermostSvg(el);
        bool blockify = false;
        int displayAt = -1;

        // A random() kept in an unregistered custom property is drawn where var() puts it, so once a page has one, every var() value is the element's own.
        bool kept = Volatile.Read(ref _keepsRandom);
        if (!kept && s.Custom.Count > 0)
        {
            foreach (KeyValuePair<string, Cand> custom in s.Custom)
            {
                if (custom.Value.V!.DrawsRandom)
                {
                    Volatile.Write(ref _keepsRandom, kept = true);
                    break;
                }
            }
        }

        // The same for a tree-counting function, which var() carries to the element that uses it.
        if (!Volatile.Read(ref _customCountsTree) && s.Custom.Count > 0)
        {
            foreach (KeyValuePair<string, Cand> custom in s.Custom)
            {
                if (custom.Value.V!.CountsTree)
                {
                    Volatile.Write(ref _countsTree, true);
                    Volatile.Write(ref _customCountsTree, true);
                    break;
                }
            }
        }

        for (int i = 0; i < n; i++)
        {
            ids[i] = s.Touched[i];
            vals[i] = s.Best[ids[i]].V!;
            if (vals[i].NeedsAttrs && vals[i].AttrElement.IsNull)
            {
                vals[i] = BindAttrs(el, AttrOwner(el, s, s.Best[ids[i]].Rule), s.Best[ids[i]].Rule, s, vals[i]);
            }
            else if (kept && vals[i].Pending && !vals[i].NeedsAttrs && vals[i].AttrElement.IsNull)
            {
                (StyleValue, string) drawn = (vals[i], "#v" + el.Index.ToString(System.Globalization.CultureInfo.InvariantCulture));
                vals[i] = _attrBound.TryGet(drawn, out StyleValue made) ? made : _attrBound.GetOrAdd(drawn, vals[i].ForDraws(el));
            }

            if (svgChild && ids[i] == PositionId)
            {
                // Only the outermost svg element of a fragment is a CSS box that can be positioned; inside it SVG's own rules place shapes, and Chrome
                // (black-box, 156) reports `position: static` for every other SVG element, including a nested svg and foreignObject. Its display
                // is still blockified for the position it was given (CSS Display 3 section 2.7), so that is settled here, before the value is replaced.
                blockify = vals[i].Text.Trim() is { } t && (t.Equals("absolute", StringComparison.OrdinalIgnoreCase) || t.Equals("fixed", StringComparison.OrdinalIgnoreCase));
                vals[i] = ComputedStyle.InitialOf(PositionId);
            }
            else if (ids[i] == DisplayId)
            {
                displayAt = i;
            }
        }

        if (Volatile.Read(ref _customCountsTree))
        {
            BindCountingVars(el, s, ids.AsSpan(0, n), vals.AsSpan(0, n));
        }

        // MathML Core section 2.2.2: `display: contents` computes to `none` on a MathML element.
        bool unboxes = el.Namespace == ElementNamespace.MathMl;
        if ((topLayer || unboxes) && displayAt >= 0 && DisplayValue.TryParse(vals[displayAt].Tokens, out DisplayValue shown) && shown.Kind == DisplayKind.Contents)
        {
            vals[displayAt] = unboxes ? Unboxed : Block(shown);
        }

        if (blockify)
        {
            StyleValue? current = displayAt >= 0 ? vals[displayAt] : null;
            if (BlockifiedDisplay(current) is { } blocked)
            {
                if (displayAt >= 0)
                {
                    vals[displayAt] = blocked;
                }
                else
                {
                    // The key is sorted by property id.
                    int at = 0;
                    while (at < n && ids[at] < DisplayId)
                    {
                        at++;
                    }

                    for (int j = n; j > at; j--)
                    {
                        ids[j] = ids[j - 1];
                        vals[j] = vals[j - 1];
                    }

                    ids[at] = DisplayId;
                    vals[at] = blocked;
                    n++;
                }
            }
        }

        CustomWinners? winners = s.Winners ?? SortWinners(el, s);
        ReadOnlySpan<string> cNames = winners is null ? s.KeyCNames.AsSpan(0, s.Custom.Count) : winners.Names;
        ReadOnlySpan<StyleValue> cVals = winners is null ? s.KeyCVals.AsSpan(0, s.Custom.Count) : winners.Values;
        int customHash = winners?.ValuesHash ?? HashOfCustom(cVals);

        int animScope = AnimationScopeOf(el, s);
        int hash = KeyHash(parent, ids.AsSpan(0, n), vals.AsSpan(0, n), customHash) ^ unchecked(animScope * -1640531535);

        if (_styles.Find(hash, parent, ids.AsSpan(0, n), vals.AsSpan(0, n), cNames, cVals, animScope) is { } shared)
        {
            return shared;
        }

        int[] keyIds = ids.AsSpan(0, n).ToArray();
        StyleValue[] keyVals = vals.AsSpan(0, n).ToArray();
        string[] keyNames = winners?.Names ?? (cNames.IsEmpty ? [] : cNames.ToArray());
        StyleValue[] keyCVals = winners?.Values ?? (cVals.IsEmpty ? [] : cVals.ToArray());
        ComputedStyle built = BuildWithEnvironment(s.Options, parent, keyIds, keyVals, keyNames, keyCVals, customHash, mode);
        built.AnimationScope = animScope;
        if (built.UsesContainerUnits)
        {
            // The same text is another length under another query container, so this style belongs to one element and is not looked up again.
            built.Container = ContainerBoxFor(el, s);
            return built;
        }

        if (built.UsesEnvironment)
        {
            // The same text is another value under other environment values, so this style is not shared either.
            return built;
        }

        return _styles.Publish(hash, built, parent, keyIds, keyVals, keyNames, keyCVals, animScope);
    }

    private static readonly int AnimationNameId = PropertyIds.Get("animation-name");
    private static readonly int PositionId = PropertyIds.Get("position");
    private static readonly int DisplayId = PropertyIds.Get("display");

    // The blockified values, one object for each, since a style is shared by the values it was built from. There are only as many as there are
    // block-level display values, and they refer to nothing of a document.
    private static readonly ConcurrentDictionary<DisplayValue, StyleValue> Blockified = new();

    private static StyleValue Block(DisplayValue contents) => Blockified.GetOrAdd(contents, static _ =>
        new StyleValue(DisplayId, null, CssTree.ParseComponentValueList("block").Values.Trimmed(), CssWideKeyword.None, null, false, null));

    private static readonly StyleValue Unboxed = new(DisplayId, null, CssTree.ParseComponentValueList("none").Values.Trimmed(), CssWideKeyword.None, null, false, null);

    // The display value an absolutely positioned or floated box computes to (CSS Display 3 section 2.7), or null when it already is block-level.
    private static StyleValue? BlockifiedDisplay(StyleValue? current)
    {
        DisplayValue d = default;
        bool parsed = current is not null && DisplayValue.TryParse(current.Tokens, out d);
        if (!parsed)
        {
            if (current is not null && current.Keyword != CssWideKeyword.None)
            {
                return null;
            }

            d = new DisplayValue(DisplayKind.Box, DisplayOutside.Inline, DisplayInside.Flow, false, null);
        }

        if (!(d.Kind == DisplayKind.Box && d.Outside != DisplayOutside.Block || d.Kind == DisplayKind.Internal))
        {
            return null;
        }

        return Blockified.GetOrAdd(d.Blockified(), static value =>
            new StyleValue(DisplayId, null, CssTree.ParseComponentValueList(value.ToCss()).Values.Trimmed(), CssWideKeyword.None, null, false, null));
    }

    // The svg element whose parent is not an SVG element: the root of an SVG fragment inside HTML (or the document element of an SVG document).
    private static bool IsOutermostSvg(Node el)
    {
        if (el.LocalName != "svg")
        {
            return false;
        }

        Node p = el.Parent;
        // SVG 2 §13.5: the content of a foreignObject is a CSS box context again, so an svg directly in it is the outermost of its own fragment.
        return p.IsNull || !p.IsElement || p.Namespace != ElementNamespace.Svg || p.LocalName == "foreignObject";
    }

    // The tree whose @keyframes the animation-name of this element resolves in: the tree of the rule whose declaration won (CSS Scoping 1 §3.5),
    // for a style attribute the element's own tree. -1 (the document, and everything that is not scoped) when there is no animation-name.
    private int AnimationScopeOf(Node el, CascadeScratch s)
    {
        if (!Db.HasScopedKeyframes || AnimationNameId < 0 || s.Stamp[AnimationNameId] != s.Epoch)
        {
            return -1;
        }

        StyleRule? rule = s.Best[AnimationNameId].Rule;
        if (rule is null)
        {
            return -1;
        }

        if (rule.Kind == DeclarationKind.Sheet)
        {
            return rule.ScopeRoot >= 0 && Db.TreeOfRank.TryGetValue(s.RankLo[rule.Id], out int tree) ? tree : -1;
        }

        Arena a = el.Document!.Arena;
        int r = Node.RootIndex(a, el.Index);
        return a.Kind[r] == (byte)NodeKind.ShadowRoot ? KeyOf(el.Document!, r) : -1;
    }

    private static int KeyHash(ComputedStyle? parent, ReadOnlySpan<int> ids, ReadOnlySpan<StyleValue> vals, int customHash)
    {
        // Mixed cheaply here and scrambled once at the end: this runs for every property of every element, and a hit is compared in full.
        int hash = parent?.Id ?? 0;
        for (int i = 0; i < ids.Length; i++)
        {
            hash = unchecked((((hash * -1521134295) + ids[i]) * -1521134295) + RuntimeHelpers.GetHashCode(vals[i]));
        }

        return HashCode.Combine(hash, customHash);
    }

    // A custom property's value object is its declaration's, so it stands for the name too; KeyMatches compares both.
    private static int HashOfCustom(ReadOnlySpan<StyleValue> values)
    {
        int hash = 0;
        foreach (StyleValue v in values)
        {
            hash = HashCode.Combine(hash, RuntimeHelpers.GetHashCode(v));
        }

        return hash;
    }

    /// <summary>
    /// The style an element has under a new parent style when the declarations that win for it are the same ones: the rules matching it
    /// and its style attribute did not change, only what it inherits did. Skips matching and ranking, which dominate <see cref="Compute"/>, and
    /// finds the shared style by the old style's key. Returns null when the new parent could change how logical properties map
    /// (its writing mode or direction differs from the old parent's, or the element writes its own with <c>var()</c>), so the caller must run
    /// <see cref="Compute"/>.
    /// </summary>
    public ComputedStyle? Reparent(ComputedStyle old, ComputedStyle parent, SelectorMatchOptions? options = null)
    {
        if (old.Parent is not { } before || before.Mode != parent.Mode || old.UsesContainerUnits || old.UsesEnvironment || !SameModeValues(before, parent))
        {
            return null;
        }

        old.GetKey(out int[] ids, out StyleValue[] vals, out string[] cNames, out StyleValue[] cVals);
        for (int i = 0; i < ids.Length; i++)
        {
            // Its own writing mode or direction read from var() can change with what it inherits, and with it how its logical properties map.
            if (vals[i].Pending && (ids[i] == PropertyIds.WritingMode || ids[i] == PropertyIds.Direction || ids[i] == PropertyIds.TextOrientation))
            {
                return null;
            }
        }

        int hash = KeyHash(parent, ids, vals, HashOfCustom(cVals)) ^ unchecked(old.AnimationScope * -1640531535);
        if (_styles.Find(hash, parent, ids, vals, cNames, cVals, old.AnimationScope) is { } shared)
        {
            return shared;
        }

        // Where no declaration has to be resolved again, only the custom properties are made anew: a page that gains custom properties on its
        // root gives every element a new style, and resolving their declarations again for that is most of the work.
        ComputedStyle built = BuildWithEnvironment(options, parent, ids, vals, cNames, cVals, HashOfCustom(cVals), old.Mode, old.ResolvesAlikeBelowAnyParent ? old : null);
        built.AnimationScope = old.AnimationScope;
        if (built.UsesContainerUnits)
        {
            // An inherited custom property can bring in cq units; they are resolved for one element, which only the cascade knows.
            return null;
        }

        if (built.UsesEnvironment)
        {
            return built;
        }

        return _styles.Publish(hash, built, parent, ids, vals, cNames, cVals, old.AnimationScope);
    }

    // A style of its own for an element whose values and declarations stay, below the parent style given: not the shared one.
    public ComputedStyle Again(Node element, ComputedStyle old, ComputedStyle parent, SelectorMatchOptions options)
    {
        old.GetKey(out int[] ids, out StyleValue[] vals, out string[] cNames, out StyleValue[] cVals);
        ComputedStyle built = BuildWithEnvironment(options, parent, ids, vals, cNames, cVals, HashOfCustom(cVals), old.Mode);
        built.AnimationScope = old.AnimationScope;

        // Container units are resolved for one element, which only the cascade knows.
        return built.UsesContainerUnits ? Compute(element, parent, options) : built;
    }

    // An element that writes one of these with var() takes it from the parent's computed value, which the parent's mode does not follow.
    private static bool SameModeValues(ComputedStyle a, ComputedStyle b) =>
        a.Get(PropertyIds.WritingMode).Text == b.Get(PropertyIds.WritingMode).Text && a.Get(PropertyIds.Direction).Text == b.Get(PropertyIds.Direction).Text
        && a.Get(PropertyIds.TextOrientation).Text == b.Get(PropertyIds.TextOrientation).Text;

    // Ordinal sort of the first n names, moving <c>order</c> with them, without the delegate that Array.Sort with a comparer allocates (a shell sort: no recursion, no buffer).
    internal static void SortNames(string[] names, int[] order, int n)
    {
        for (int gap = n / 2; gap > 0; gap /= 2)
        {
            for (int i = gap; i < n; i++)
            {
                string t = names[i];
                int from = order[i];
                int j = i;
                while (j >= gap && string.CompareOrdinal(names[j - gap], t) > 0)
                {
                    names[j] = names[j - gap];
                    order[j] = order[j - gap];
                    j -= gap;
                }

                names[j] = t;
                order[j] = from;
            }
        }
    }

    /// <summary>True once any style built by this engine evaluated an <c>env()</c>; until then a change of the environment values cannot change a style.</summary>
    internal bool EnvironmentUsed => Volatile.Read(ref _environmentUsed);

    private bool _environmentUsed;

    // Builds with the context's environment values in reach of env(), and marks the style when a substitution read one.
    private ComputedStyle BuildWithEnvironment(SelectorMatchOptions? options, ComputedStyle? parent, int[] ids, StyleValue[] vals, string[] cNames, StyleValue[] cVals, int customHash, int mode, ComputedStyle? alike = null)
    {
        EnvironmentValues? previous = EnvironmentVariables.Enter(options?.Environment);
        int reads = EnvironmentVariables.Reads;
        ElementConditions.Element outer = ElementConditions.Enter(this, parent, ids, vals);
        ComputedStyle built;
        try
        {
            built = alike is null
                ? Build(parent, ids, vals, cNames, cVals, customHash, mode)
                : alike.Below(this, parent!, CustomFor(parent, ids, vals, cNames, cVals, customHash));
        }
        finally
        {
            EnvironmentVariables.Leave(previous);
            ElementConditions.Leave(outer);
        }

        if (EnvironmentVariables.Reads != reads)
        {
            built.UsesEnvironment = true;
            Volatile.Write(ref _environmentUsed, true);
        }

        return built;
    }

    private ComputedStyle Build(ComputedStyle? parent, int[] ids, StyleValue[] vals, string[] cNames, StyleValue[] cVals, int customHash, int mode)
    {
        // Custom properties first: var() in ordinary properties reads them.
        CustomProps custom = CustomFor(parent, ids, vals, cNames, cVals, customHash);

        var ownIds = new List<int>(ids.Length);
        var ownVals = new List<StyleValue>(ids.Length);
        StyleValue?[]? inherited = null;
        StyleValue?[] parentInherited = parent?.InheritedByChildren ?? NoInherited;
        Dictionary<ParsedDeclaration, ShorthandExpansion?>? expansions = null;
        int declared = 0;
        bool usesContainerUnits = false;
        bool spacing = false;
        bool relative = false;

        for (int i = 0; i < ids.Length; i++)
        {
            int slot = ids[i];
            StyleValue v = vals[i];
            spacing |= slot == PropertyIds.BorderHorizontalSpacing || slot == PropertyIds.BorderVerticalSpacing;
            bool isInherited = PropertyIds.Inherited[slot];
            StyleValue? resolved = ResolveValue(slot, v, parent, custom, ref expansions);
            if (resolved is not null && ReadsParentFont(slot, resolved))
            {
                resolved = ComputedStyle.OfParentFont(slot, resolved, parent, InitialFontLengths());
            }

            usesContainerUnits |= resolved is not null && resolved.UsesContainerUnits;
            // resolved == null means "unset by default": inherit if the property inherits, else the initial value.
            if (resolved is null)
            {
                if (isInherited)
                {
                    SetInherited(ref inherited, parentInherited, slot, parentInherited[PropertyIds.InheritedSlot[slot]]);
                }

                continue;
            }

            if (slot == PropertyIds.TextAlign)
            {
                resolved = ComputedTextAlign(resolved, parent);
            }

            if (v.Keyword is not (CssWideKeyword.Inherit or CssWideKeyword.Unset))
            {
                if (slot == PropertyIds.Color)
                {
                    declared |= ComputedStyle.DeclColor;
                }
                else if (slot == PropertyIds.FontSize)
                {
                    declared |= ComputedStyle.DeclFontSize;
                }
                else if (slot == PropertyIds.FontWeight)
                {
                    declared |= ComputedStyle.DeclFontWeight;
                }
                else if (slot == PropertyIds.MathDepth)
                {
                    declared |= ComputedStyle.DeclMathDepth;
                }
            }

            if (isInherited)
            {
                SetInherited(ref inherited, parentInherited, slot, resolved);
                relative |= resolved.ReadsDifferentlyOnAChild(slot);
            }
            else if (!resolved.IsInitial)
            {
                ownIds.Add(slot);
                ownVals.Add(resolved);
            }
        }

        if (spacing)
        {
            ComposeBorderSpacing(ref inherited, parentInherited);
        }

        var style = new ComputedStyle(this, parent, [.. ownIds], [.. ownVals], inherited ?? parentInherited, custom, mode);
        style.SetKey(ids, vals, cNames, cVals);
        style.Declared = declared;
        style.UsesContainerUnits = usesContainerUnits;
        if (relative)
        {
            style.HasRelativeLengths();
        }

        return style;
    }

    private static readonly ComponentValueList StartKeyword = CssTree.ParseComponentValueList("start").Values;
    private static readonly ComponentValueList LeftKeyword = CssTree.ParseComponentValueList("left").Values;
    private static readonly ComponentValueList RightKeyword = CssTree.ParseComponentValueList("right").Values;

    // The computed value of the text-align keywords that are not their own (black-box, Chrome for Testing 156): -webkit-auto is start, and
    // match-parent and -webkit-match-parent (CSS Text 3 section 6.1) are the parent's value with start and end turned into the side they name in
    // the parent's direction. The root element has no parent and gets start.
    private static StyleValue ComputedTextAlign(StyleValue value, ComputedStyle? parent)
    {
        ReadOnlySpan<char> text = value.Text.AsSpan().Trim();
        ComponentValueList keyword;
        if (text.Equals("-webkit-auto", StringComparison.OrdinalIgnoreCase))
        {
            keyword = StartKeyword;
        }
        else if (!text.Equals("match-parent", StringComparison.OrdinalIgnoreCase) && !text.Equals("-webkit-match-parent", StringComparison.OrdinalIgnoreCase))
        {
            return value;
        }
        else if (parent is null)
        {
            keyword = StartKeyword;
        }
        else
        {
            StyleValue inherited = parent.Get(PropertyIds.TextAlign);
            ReadOnlySpan<char> side = inherited.Text.AsSpan().Trim();
            bool start = side.Equals("start", StringComparison.OrdinalIgnoreCase);
            if (!start && !side.Equals("end", StringComparison.OrdinalIgnoreCase))
            {
                return inherited;
            }

            bool rtl = parent.Get(PropertyIds.Direction).Text.AsSpan().Trim().Equals("rtl", StringComparison.OrdinalIgnoreCase);
            keyword = start != rtl ? LeftKeyword : RightKeyword;
        }

        return new StyleValue(PropertyIds.TextAlign, null, keyword, CssWideKeyword.None, value.Declaration, false, null);
    }

    private static void SetInherited(ref StyleValue?[]? table, StyleValue?[] parentTable, int id, StyleValue? value)
    {
        int k = PropertyIds.InheritedSlot[id];
        if (ReferenceEquals(parentTable[k], value) && table is null)
        {
            return;
        }

        if (table is null)
        {
            table = new StyleValue?[parentTable.Length];
            Array.Copy(parentTable, table, parentTable.Length);
        }

        table[k] = value;
    }

    // An explicit inherit takes the parent's computed value (CSS Cascade 4 section 7.2). For a property that inherits anyway that is the shared parent value;
    // for any other it is that value with the lengths the parent's font size and container made, so the child's own do not re-resolve them.
    private static StyleValue InheritFrom(ComputedStyle? parent, int slot)
    {
        if (parent is null)
        {
            return ComputedStyle.InitialOf(slot);
        }

        StyleValue pv = parent.Get(slot);
        return pv.IsInitial ? pv : parent.ForInheritKeyword(slot, pv);
    }

    /// <summary>Applies CSS-wide keywords and <c>var()</c>; null means the property takes its default (inherit or initial).</summary>
    private StyleValue? ResolveValue(int slot, StyleValue v, ComputedStyle? parent, CustomProps custom, ref Dictionary<ParsedDeclaration, ShorthandExpansion?>? expansions)
    {
        switch (v.Keyword)
        {
            case CssWideKeyword.Initial:
                return ComputedStyle.InitialOf(slot);
            case CssWideKeyword.Inherit:
                return InheritFrom(parent, slot);
            case CssWideKeyword.Unset:
            case CssWideKeyword.Revert:
            case CssWideKeyword.RevertLayer:
            case CssWideKeyword.RevertRule:
                return null;
        }

        if (!v.Pending)
        {
            return v;
        }

        // CSS Variables 1 §3.2: substitute at computed-value time; a value that is invalid then behaves as unset.
        ParsedDeclaration d = v.Declaration!;
        if (d.ShorthandName is { } shorthand)
        {
            expansions ??= [];
            if (!expansions.TryGetValue(d, out ShorthandExpansion? ex))
            {
                SubstitutionResult sub = VarSubstitution.Substitute(d.FullValue, custom.Values, null, v.NewAttrScope(), custom.Tainted, trees: _substituted);
                ComponentValueList whole = sub.Value;
                if (d.Rule.Quirks && sub.IsValid)
                {
                    QuirkyValues.Rewrite(shorthand, ref whole);
                }

                ex = sub.IsValid && !UrlTaint.Violates(sub) && !VarSubstitution.ContainsVar(whole) ? Shorthands.Expand(shorthand, whole) : null;
                if (ex is not null && ex.Status is ShorthandStatus.Invalid or ShorthandStatus.PendingSubstitution or ShorthandStatus.NotShorthand)
                {
                    ex = null;
                }

                expansions[d] = ex;
            }

            if (ex is null)
            {
                return null;
            }

            // The cascade slot of a flow-relative longhand is the physical property it maps to under the element's writing mode
            // (CSS Logical Properties 1 section 4), but the expansion names the longhand the declaration set. Match on the
            // declared longhand, v.PropertyId, which is what this value was created for.
            foreach (ExpandedLonghand l in ex.Longhands)
            {
                if (PropertyIds.Get(l.Name) == v.PropertyId)
                {
                    return l.Keyword switch
                    {
                        CssWideKeyword.Initial => ComputedStyle.InitialOf(slot),
                        CssWideKeyword.Inherit => InheritFrom(parent, slot),
                        CssWideKeyword.None => new StyleValue(slot, null, l.Value, CssWideKeyword.None, d, false, null),
                        _ => null,
                    };
                }
            }

            return null;
        }

        SubstitutionResult r = VarSubstitution.Substitute(v.Tokens, custom.Values, null, v.NewAttrScope(), custom.Tainted, trees: _substituted);

        // A tree-counting function that var() brought in from an unregistered property counts for the element that uses it.
        if (r.IsValid && v.SiblingIndex > 0 && AttrFunction.ContainsTreeCounting(r.Value) && !AttrFunction.ContainsAttr(r.Value))
        {
            r = VarSubstitution.Substitute(r.Value, custom.Values, null, v.NewAttrScope(), custom.Tainted, trees: _substituted);
        }

        if (!r.IsValid || UrlTaint.Violates(r) || (v.NeedsAttrs ? slot == PropertyIds.FontSize && ReadsFontRelativeProperty(r, custom)
                : custom.Cyclic is { } cycle && (slot == PropertyIds.FontSize || slot == PropertyIds.LineHeight) && VarNames(v.Tokens).Exists(cycle.Contains)))
        {
            return null;
        }

        ComponentValueList value = r.Value;
        bool rewritten = d.Rule.Quirks && QuirkyValues.Rewrite(PropertyIds.Info[v.PropertyId].Name, ref value);

        // A keyword that substitution produced, such as var()'s fallback, acts as written (CSS Values 5 section 8).
        CssWideKeyword kw = CssWideKeywords.Detect(value);
        if (kw != CssWideKeyword.None)
        {
            return kw == CssWideKeyword.Initial ? ComputedStyle.InitialOf(slot) : kw == CssWideKeyword.Inherit ? InheritFrom(parent, slot) : null;
        }

        if (!ParsedDeclaration.IsValidLonghand(PropertyIds.Info[slot].Name, value) && TypedOrChecked(slot))
        {
            return null;
        }

        // What an attr() produced, or a value the end of the substitution cut off, is checked against the property's full grammar: the parse-time check of untyped properties is lenient, but a value that
        // came out of an attribute has to be valid as written (CSS Values 5 section 8.7: otherwise the declaration is invalid at computed-value time).
        if ((v.NeedsAttrs || r.ClosedAtEnd) && TypedOrChecked(slot) && !DeclarationSupport.IsSupported(PropertyIds.Info[slot].Name, value))
        {
            return null;
        }

        return new StyleValue(slot, null, value, CssWideKeyword.None, d, false, rewritten || r.ClosedAtEnd ? null : r.Text);
    }

    // A font-size whose attr() leads to a registered property written in font-relative units of this element is a cycle too, though its
    // tokens do not name that property (CSS Values 5 section 8.7, CSS Properties and Values API 1 section 2.4).
    private bool ReadsFontRelativeProperty(SubstitutionResult r, CustomProps custom)
    {
        if (Registry is null || r.Used is null || custom.Winners is null)
        {
            return false;
        }

        foreach (string name in r.Used)
        {
            if (Registry.TryGet(name, out RegisteredProperty? rp) && !rp!.IsUniversal && custom.Winners.TryGetValue(name, out StyleValue? w) && UsesUnitOf(w.Tokens, true, false))
            {
                return true;
            }
        }

        return false;
    }

    // The set that records which custom properties hold attr()-tainted text, for an element that declares properties: a copy of what it inherits, and null when
    // nothing it inherits or declares can be tainted.
    private static HashSet<string>? NeedsTaintSet(CustomProps inherited, Dictionary<string, StyleValue> winners)
    {
        bool any = inherited.Tainted is not null;
        foreach (StyleValue w in winners.Values)
        {
            any |= w.NeedsAttrs || w.Tainted;
        }

        return !any ? null : inherited.Tainted is null ? [] : new HashSet<string>(inherited.Tainted, StringComparer.Ordinal);
    }

    private static bool TypedOrChecked(int slot) => !PropertyIds.Info[slot].IsShorthand;

    // Many elements have the same parent set and the same winning declarations (a universal rule, a component repeated down a list): they share one
    // result, which also lets their children share theirs. Left out: the root, which starts from nothing; a declaration with attr(), which reads its
    // element; and a result that read env(), whose values can change.
    private CustomProps CustomFor(ComputedStyle? parent, int[] ids, StyleValue[] vals, string[] names, StyleValue[] values, int valuesHash)
    {
        PropertyRegistry? registry = Registry;
        LengthContext? used = null;
        // A cycle with this element's font-size or line-height depends on those declarations, which the shared results do not tell apart.
        HashSet<string>? cyclic = registry is null ? null : UnitCycle(registry, parent, ids, vals, names, values);
        bool shared = cyclic is null && parent is not null && _custom.Capacity != 0 && (names.Length != 0 || registry is { NonInheriting.Length: > 0 });
        for (int i = 0; shared && i < values.Length; i++)
        {
            shared = !values[i].NeedsAttrs && !values[i].Tainted;
        }

        if (!shared)
        {
            return Noted(registry is null ? BuildCustom(parent, names, values) : BuildCustomRegistered(registry, parent, names, values, ids, vals, cyclic, out used));
        }

        var key = new CustomKey(parent!.Custom, names, values, valuesHash);
        if (_custom.TryGet(key, out (CustomProps Result, LengthContext? Context) known) && (known.Context is null || known.Context == RegisteredContext(parent, ids, vals)))
        {
            return Noted(known.Result);
        }

        int reads = EnvironmentVariables.Reads;
        CustomProps built = registry is null ? BuildCustom(parent, names, values) : BuildCustomRegistered(registry, parent, names, values, ids, vals, null, out used);
        if (reads == EnvironmentVariables.Reads)
        {
            _custom.Set(key, (built, used));
        }

        return Noted(built);
    }

    private CustomProps Noted(CustomProps props)
    {
        if (props.Tainted is { Count: > 0 })
        {
            Basis.MadeTaint = true;
        }

        return props;
    }

    // What a registered property's value is computed against on this element.
    private LengthContext RegisteredContext(ComputedStyle? parent, int[] ids, StyleValue[] vals) =>
        CustomLengthContext(parent, ids, vals) with { DarkScheme = UsedDarkFor(parent, ids, vals) };

    private static CustomProps BuildCustom(ComputedStyle? parent, string[] names, StyleValue[] values)
    {
        CustomProps inherited = parent?.Custom ?? CustomProps.Empty;
        if (names.Length == 0)
        {
            return inherited;
        }

        var removed = new List<string>();
        var winners = new Dictionary<string, StyleValue>(StringComparer.Ordinal);
        bool needsAttrs = false;
        for (int i = 0; i < names.Length; i++)
        {
            StyleValue v = values[i];
            switch (v.Keyword)
            {
                case CssWideKeyword.Initial:
                    removed.Add(names[i]);
                    break;
                case CssWideKeyword.None:
                    winners[names[i]] = v;
                    needsAttrs |= v.NeedsAttrs;
                    break;
                default:
                    // inherit, unset and unresolved rollbacks: the inherited value stays.
                    break;
            }
        }

        if (winners.Count == 0 && removed.Count == 0)
        {
            return inherited;
        }

        HashSet<string>? tainted = NeedsTaintSet(inherited, winners);
        Dictionary<string, string> resolved = winners.Count == 0 ? [] : VarSubstitution.ResolveCustomProperties(
            new WinnerTokens(winners), inherited.Values, null, null, needsAttrs ? AttrScopes(winners) : null, tainted, needsAttrs ? CallKeywords(winners, inherited) : null);
        var edits = new Dictionary<string, string?>(removed.Count + winners.Count, StringComparer.Ordinal);
        foreach (string r in removed)
        {
            edits[r] = null;
        }

        // One that did not resolve is guaranteed-invalid: it does not fall back to the inherited value.
        foreach (string name in winners.Keys)
        {
            edits[name] = resolved.GetValueOrDefault(name);
        }

        return new CustomProps(inherited.Values.With(edits), winners.Count == 0 ? null : winners, tainted is { Count: > 0 } ? tainted : null);
    }

    // A CSS-wide keyword that a custom function returned acts as written in the declaration.
    private static Func<string, CssWideKeyword, string, string?> CallKeywords(Dictionary<string, StyleValue> winners, CustomProps inherited) =>
        (name, keyword, text) => !winners.TryGetValue(name, out StyleValue? v) || !v.CallsFunction ? text
            : keyword == CssWideKeyword.Initial ? null
            : inherited.Values.TryGetValue(name, out string? value) ? value : null;

    // Where attr() in a winning value reads, by the property's name. Made apart, so that a set without attr() makes no closure.
    // The tree-counting functions are computed only in a registered property: an unregistered one keeps them for where it is used.
    private static Func<string, AttrScope?> AttrScopes(Dictionary<string, StyleValue> winners, PropertyRegistry? registry = null) =>
        name =>
        {
            AttrScope? scope = winners.TryGetValue(name, out StyleValue? w) ? w.NewAttrScope() : null;
            if (scope is not null && (registry is null || !registry.TryGet(name, out _)))
            {
                scope.ConditionCounts = (scope.SiblingIndex, scope.SiblingCount);
                scope.SiblingIndex = 0;
                scope.Property = null;
            }

            return scope;
        };

    // Custom properties when some are registered (CSS Properties and Values API 1 sections 2 to 5): a registered property that does not inherit
    // starts from its initial value in every element, one that is set takes the typed computed form of its value, and a value that does not match the
    // syntax (once var() is substituted) is invalid at computed-value time, so the property behaves as unset: it keeps the inherited value if it
    // inherits and takes the initial value if not.
    // usedContext is what registered values were computed against, or null when none needed computing.
    private CustomProps BuildCustomRegistered(PropertyRegistry registry, ComputedStyle? parent, string[] names, StyleValue[] values, int[] ids, StyleValue[] vals, HashSet<string>? cyclic, out LengthContext? usedContext)
    {
        usedContext = null;
        CustomProps inherited = parent?.Custom ?? CustomProps.Empty;
        CustomValues cur = inherited.Values;
        Dictionary<string, string?>? edits = null;
        bool edited = false;

        void Set(string name, string? value)
        {
            (edits ??= new(StringComparer.Ordinal))[name] = value;
            edited = true;
        }

        void Commit()
        {
            if (edits is { Count: > 0 })
            {
                cur = cur.With(edits);
                edits.Clear();
            }
        }

        foreach (RegisteredProperty rp in parent is null ? registry.All : registry.NonInheriting)
        {
            string? initial = registry.InitialOf(rp);
            bool has = cur.TryGetValue(rp.Name, out string? existing);
            if (initial is null ? has : !has || !string.Equals(existing, initial, StringComparison.Ordinal))
            {
                Set(rp.Name, initial);
            }
        }

        // The parent's cycle is not this element's, so the parent's object is not passed down.
        if (names.Length == 0)
        {
            Commit();
            return edited || inherited.Cyclic is not null ? new CustomProps(cur, inherited.Winners, inherited.Tainted) : inherited;
        }

        var winners = new Dictionary<string, StyleValue>(StringComparer.Ordinal);
        bool needsAttrs = false;
        List<string>? initialNames = null, inheritNames = null;
        for (int i = 0; i < names.Length; i++)
        {
            StyleValue v = values[i];
            switch (v.Keyword)
            {
                case CssWideKeyword.Initial:
                    (initialNames ??= []).Add(names[i]);
                    break;
                case CssWideKeyword.Inherit:
                    (inheritNames ??= []).Add(names[i]);
                    break;
                case CssWideKeyword.None:
                    winners[names[i]] = v;
                    needsAttrs |= v.NeedsAttrs;
                    break;
            }
        }

        foreach (string name in initialNames ?? [])
        {
            Set(name, registry.TryGet(name, out RegisteredProperty? rp) ? registry.InitialOf(rp!) : null);
        }

        foreach (string name in inheritNames ?? [])
        {
            // Only a property that does not inherit differs: the others already hold the parent's value.
            if (registry.TryGet(name, out RegisteredProperty? rp) && !rp!.Inherits)
            {
                Set(name, parent is not null && parent.Custom.Values.TryGetValue(name, out string? pv) ? pv : null);
            }
        }

        // A property in a cycle has no value of its own: a registered one keeps what unset gives, and an unregistered one none.
        Dictionary<string, StyleValue> resolvable = winners;
        if (cyclic is not null)
        {
            resolvable = new Dictionary<string, StyleValue>(winners, StringComparer.Ordinal);
            foreach (string name in cyclic)
            {
                resolvable.Remove(name);
                if (!registry.TryGet(name, out RegisteredProperty? r) || r!.IsUniversal)
                {
                    Set(name, null);
                }
            }
        }

        // var() in the values below reads the initial and inherited values set above.
        Commit();
        HashSet<string>? tainted = NeedsTaintSet(inherited, winners);
        if (winners.Count > 0)
        {
            LengthContext? ctx = null;
            Dictionary<string, string> resolved = VarSubstitution.ResolveCustomProperties(new WinnerTokens(resolvable), cur, null, (name, text) =>
            {
                if (!registry.TryGet(name, out RegisteredProperty? r) || r!.IsUniversal)
                {
                    return text;
                }

                LengthContext lc = ctx ??= RegisteredContext(parent, ids, vals);
                string? computed = registry.Compute(r, text, in lc);
                return computed is not null && r.MayHoldUrls && winners[name].Source?.SheetUrl is { } sheet ? RegisteredProperty.AbsoluteUrls(computed, sheet) : computed;
            }, needsAttrs ? AttrScopes(winners, registry) : null, tainted, needsAttrs ? CallKeywords(winners, inherited) : null,
            // A registered property that is cyclic or invalid computes to what unset gives, and var() reads that (CSS Properties and Values
            // API 1 section 2.5). With the universal syntax the computed value is the one an unregistered property has, so it may be the
            // guaranteed-invalid value (section 2.4).
            name => registry.TryGet(name, out RegisteredProperty? r) && !r!.IsUniversal);
            usedContext = ctx;
            foreach (string name in winners.Keys)
            {
                if (resolved.TryGetValue(name, out string? typed))
                {
                    Set(name, typed);
                }
                else if (!registry.TryGet(name, out RegisteredProperty? r) || r!.IsUniversal)
                {
                    Set(name, null);
                }

                // else: invalid at computed-value time; the value stays what unset gives (set above).
            }
        }

        if (!edited && cyclic is null && inherited.Cyclic is null)
        {
            return inherited;
        }

        Commit();
        return new CustomProps(cur, winners.Count == 0 ? inherited.Winners : winners, tainted is { Count: > 0 } ? tainted : inherited.Tainted) { Cyclic = cyclic };
    }

    // The lengths a registered property's value resolves against: this element's font-size (read from its own cascaded declaration when that is
    // a plain value, else the parent's) and the root's. A font-size that itself uses var() resolves against the parent's here.
    internal LengthContext CustomLengthContext(ComputedStyle? parent, int[] ids, StyleValue[] vals)
    {
        double parentPx = parent?.FontSizePx ?? 16;
        double rootPx = 16;
        if (parent is not null)
        {
            ComputedStyle r = parent;
            while (r.Parent is not null)
            {
                r = r.Parent;
            }

            rootPx = r.FontSizePx;
        }

        // In font-size and line-height, lh and rlh are the parent's (CSS Values 4 section 6.1.1).
        double parentLine = parent is null ? 1.2 * 16 : parent.LineHeightPx is var pl && pl >= 0 ? ComputedStyle.InContext(pl) : 1.2 * parentPx;
        double rootLine = 1.2 * rootPx;
        if (parent is not null)
        {
            ComputedStyle r = parent;
            while (r.Parent is not null)
            {
                r = r.Parent;
            }

            rootLine = r.LineHeightPx is var rl && rl >= 0 ? ComputedStyle.InContext(rl) : rootLine;
        }

        double px = parentPx;
        StyleValue? line = parent?.InheritedByChildren[PropertyIds.InheritedSlot[PropertyIds.LineHeight]];
        bool ownLine = false;
        for (int i = 0; i < ids.Length; i++)
        {
            if (ids[i] == PropertyIds.LineHeight)
            {
                StyleValue declared = vals[i];
                if (declared.Keyword == CssWideKeyword.Initial)
                {
                    line = null;
                }
                else if (declared.Keyword == CssWideKeyword.None && !VarSubstitution.ContainsVar(declared.Tokens))
                {
                    line = declared;
                    ownLine = true;
                }
            }

            if (ids[i] == PropertyIds.FontSize)
            {
                StyleValue v = vals[i];
                if (v.Keyword == CssWideKeyword.None && !VarSubstitution.ContainsVar(v.Tokens) && TypedProperties.TryParseFontSize(v.Tokens, out FontSizeValue? fs) && fs is not null)
                {
                    LengthContext ctx0 = BaseLength with { FontSize = parentPx, RootFontSize = parent is null ? 16 : rootPx, LineHeight = parentLine, RootLineHeight = rootLine };
                    px = fs.ResolvePx(in ctx0);
                }
            }
        }

        LengthContext context = BaseLength with { FontSize = px, RootFontSize = parent is null ? px : rootPx };
        double own = -1;
        if (line is not null)
        {
            // Only the element's own declaration can be in lh: what it inherits is already pixels.
            LengthContext of = ownLine ? context with { LineHeight = parentLine, RootLineHeight = rootLine } : context;
            own = ComputedStyle.LineHeightOf(line, px, in of);
        }

        return context with { LineHeight = ComputedStyle.InContext(own), RootLineHeight = parent is null ? ComputedStyle.InContext(own) : rootLine };
    }
}

/// <summary>What a rule set reads of an element's place among its siblings (see <see cref="StyleEngine.NeedsOf"/>).</summary>
[Flags]
internal enum StructureNeeds : byte
{
    None = 0,

    /// <summary><c>:first-child</c>, <c>:last-child</c>, <c>:only-child</c>.</summary>
    Edge = 1,

    /// <summary><c>:first-of-type</c>, <c>:last-of-type</c>, <c>:only-of-type</c>.</summary>
    EdgeOfType = 2,

    /// <summary>The <c>+</c> combinator.</summary>
    Next = 4,

    /// <summary>The <c>~</c> combinator, <c>:nth-child()</c> and <c>:nth-of-type()</c>: every later sibling.</summary>
    Later = 8,

    /// <summary><c>:nth-last-child()</c> and <c>:nth-last-of-type()</c>: every earlier sibling.</summary>
    Earlier = 16,

    /// <summary><c>:empty</c>.</summary>
    Empty = 32,

    /// <summary><c>:empty</c> on something other than the subject.</summary>
    EmptyReach = 64,

    All = Edge | EdgeOfType | Next | Later | Earlier | Empty | EmptyReach,
}

/// <summary>The media and registration state computed values are read against. It holds no document, rules or caches.</summary>
internal sealed class StyleBasis(LengthContext baseLength, PropertyRegistry? registry, StyleContext context, byte pageSchemes)
{
    // Set once any element computed with these has a custom property holding attr() text, and never cleared.
    public bool MadeTaint { get; set; }

    /// <summary>The page's supported color schemes (<see cref="PageColorScheme"/>).</summary>
    public byte PageSchemes { get; } = pageSchemes;

    public LengthContext BaseLength { get; } = baseLength;

    public CascadeFontMetrics? FontMetrics { get; init; }

    // Whether typed values come out the same under both, as between an engine and the one made when the sheets were gathered again.
    // Registered properties are not looked at: a change of them recomputes everything.
    public bool ComputesAs(StyleBasis other) =>
        ReferenceEquals(this, other) || (MediaDark == other.MediaDark && PageSchemes == other.PageSchemes && DefaultFontFamily == other.DefaultFontFamily && BaseLength.Equals(other.BaseLength));

    /// <summary>The computed values that were long to write, by the style that wrote them.</summary>
    public BoundedCache<(ComputedStyle Style, string Property, bool Concrete), string> LongValues { get; } = new(64);

    /// <summary>The registered custom properties (the context's, then the sheets' <c>@property</c> rules), or null when there are none.</summary>
    public PropertyRegistry? Registry { get; } = registry;

    /// <summary>Whether the context prefers a dark color scheme (the user's preference, which decides among the schemes an element's <c>color-scheme</c> allows).</summary>
    public bool MediaDark { get; } = context.Media.ColorScheme == PrefersColorScheme.Dark;

    public string DefaultFontFamily { get; } = context.DefaultFontFamily;

    public ColorParseOptions LightColors { get; } = new() { DarkScheme = false };

    public ColorParseOptions DarkColors { get; } = new() { DarkScheme = true };

    /// <summary>
    /// The used color scheme of an element (CSS Color Adjust 1 section 2.1) from its computed <c>color-scheme</c> text: a list naming one
    /// scheme uses it (<c>only</c> or not); a list naming both follows the user's preference; <c>normal</c> (or no scheme) takes the schemes the
    /// page supports (<see cref="PageColorScheme"/>), else the user agent's default, light.
    /// </summary>
    internal bool UsedDark(string colorScheme)
    {
        bool light = false, dark = false;
        foreach (string word in colorScheme.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (word.Equals("light", StringComparison.OrdinalIgnoreCase))
            {
                light = true;
            }
            else if (word.Equals("dark", StringComparison.OrdinalIgnoreCase))
            {
                dark = true;
            }
        }

        if (!light && !dark)
        {
            light = (PageSchemes & PageColorScheme.Light) != 0;
            dark = (PageSchemes & PageColorScheme.Dark) != 0;
        }

        return light && dark ? MediaDark : dark;
    }

    /// <summary>
    /// The computed values of custom properties a keyframe declares for the element whose style this is: var() is read from the element's computed
    /// custom properties, registered properties are typed against their syntax under the element's own font size, root font size and color scheme.
    /// A property that is cyclic, invalid or does not match its syntax is absent from the result.
    /// </summary>
    internal Dictionary<string, string> ResolveKeyframeCustomProperties(ComputedStyle style, IReadOnlyDictionary<string, ComponentValueList> specified, Func<string, AttrScope?> calls)
    {
        PropertyRegistry? registry = Registry;
        if (registry is null)
        {
            return VarSubstitution.ResolveCustomProperties(specified, style.Custom.Values, null, null, calls);
        }

        LengthContext? ctx = null;
        return VarSubstitution.ResolveCustomProperties(specified, style.Custom.Values, null, (name, text) =>
        {
            if (!registry.TryGet(name, out RegisteredProperty? r) || r!.IsUniversal)
            {
                return text;
            }

            if (ctx is null)
            {
                ctx = style.LengthContextFor(style.FontSizePx) with { DarkScheme = style.UsedDarkScheme };
            }

            return r.Compute(text, ctx.Value);
        }, calls);
    }
}

using System;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Parsing;
using RecursiveAI.OneHtml.Selectors;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace RecursiveAI.OneHtml.Css;

/// <summary>A complex selector of a rule, as stored in the rule index.</summary>
// A sheet holds tens of thousands of these, so what a rule inside @scope adds shares the word of the selector's index.
internal readonly record struct RuleSel(StyleRule Rule, int Packed, Specificity Spec)
{
    private const int SelBits = 24;

    /// <summary>The index of the selector in the rule's list.</summary>
    public int Sel => Packed & ((1 << SelBits) - 1);

    /// <summary>The distance from the subject up to its scoping root, at most 255; further roots count as equally near.</summary>
    public int Hops => Packed >>> SelBits;

    public RuleSel WithHops(int hops) => this with { Packed = Sel | Math.Min(hops, byte.MaxValue) << SelBits };
}

/// <summary>
/// A compound of a selector that reads keyboard focus, and whether what follows it in the selector reaches below or beside the element it matches.
/// <paramref name="MaxDepth"/> bounds how many levels below the element (or below its later siblings) the rest of the selector can reach:
/// the number of child combinators when no descendant combinator follows, otherwise unbounded.
/// </summary>
internal readonly record struct FocusAnchor(ComplexSelector Selector, Compound Compound, bool ReachesBelow, bool ReachesBeside, bool Within, bool ViaHas = false, bool HasSideways = false, int MaxDepth = int.MaxValue, int ScopeRoot = -1, bool Pseudo = false, SelectorKey Subject = default);

/// <summary>
/// One change of the rules of a database, applied to copies of an earlier one's indexes: first every leaving rule, then the coming ones,
/// in cascade order.
/// </summary>
internal sealed class IndexEdit(HashSet<StyleRule> leaving, RuleDatabase database)
{
    public readonly HashSet<List<RuleSel>> Copied = [];
    public readonly HashSet<Dictionary<string, List<RuleSel>>> CopiedMaps = [];
    public readonly List<RuleIndex> Indexes = [];

    // The buckets that lost the leaving rules, and, for those that gained selectors, how many they held before (those are in order).
    private readonly HashSet<List<RuleSel>> _purged = [];
    private readonly Dictionary<List<RuleSel>, int> _grown = [];
    private Predicate<RuleSel>? _isLeaving;

    public bool Removing { get; set; } = true;

    public void Put(List<RuleSel> bucket, RuleSel rs)
    {
        if (Removing)
        {
            if (_purged.Add(bucket))
            {
                bucket.RemoveAll(_isLeaving ??= x => leaving.Contains(x.Rule));
            }
        }
        else
        {
            _grown.TryAdd(bucket, bucket.Count);
            bucket.Add(rs);
        }
    }

    /// <summary>Merges what was added into its place and ends the edit of every index made for it.</summary>
    public void Finish()
    {
        foreach ((List<RuleSel> bucket, int held) in _grown)
        {
            Merge(bucket, held);
        }

        // A key whose last selector left is dropped, so that a page that keeps replacing its rules does not keep every name it had.
        bool emptied = false;
        foreach (List<RuleSel> bucket in _purged)
        {
            emptied |= bucket.Count == 0;
        }

        foreach (RuleIndex index in Indexes)
        {
            if (emptied)
            {
                index.DropEmptyKeys(CopiedMaps);
            }

            index.Seal();
        }
    }

    // Both runs are in cascade order, and rules that came together belong between the same two older ones, mostly at the end.
    private void Merge(List<RuleSel> bucket, int held)
    {
        if (held == 0 || held == bucket.Count || database.OrderOf(bucket[held - 1].Rule) <= database.OrderOf(bucket[held].Rule))
        {
            return;
        }

        RuleSel[] added = new RuleSel[bucket.Count - held];
        bucket.CopyTo(held, added, 0, added.Length);
        int old = held - 1, next = added.Length - 1;
        for (int to = bucket.Count - 1; next >= 0; to--)
        {
            bucket[to] = old >= 0 && database.OrderOf(bucket[old].Rule) > database.OrderOf(added[next].Rule) ? bucket[old--] : added[next--];
        }
    }
}

// Elements and Boxes index the rules inside @container by element and pseudo-element selectors; the flags say that rules for elements of
// another tree (:host, ::slotted(), ::part()) are inside one, for elements and for their pseudo-elements.
internal sealed record ContainerReaders(RuleIndex? Elements, RuleIndex? Boxes, bool ScopedElements, bool ScopedBoxes);

/// <summary>
/// The rules that took others' places, found by number: a successor keeps its predecessor's <see cref="StyleRule.Id"/>, and the ids of
/// one sheet's rules lie close together. Every selector of an index is looked up.
/// </summary>
internal sealed class Replacements
{
    private readonly int _first;
    private readonly StyleRule?[] _now;

    public Replacements(Dictionary<StyleRule, StyleRule> replaced)
    {
        int first = int.MaxValue, last = -1;
        foreach (StyleRule r in replaced.Values)
        {
            (first, last) = (Math.Min(first, r.Id), Math.Max(last, r.Id));
        }

        _first = first;
        _now = last < 0 ? [] : new StyleRule?[last - first + 1];
        foreach (StyleRule r in replaced.Values)
        {
            _now[r.Id - first] = r;
        }
    }

    /// <summary>The rule that now stands for this one, or null.</summary>
    public StyleRule? Of(StyleRule rule)
    {
        int at = rule.Id - _first;
        return (uint)at < (uint)_now.Length && _now[at] is { } now && !ReferenceEquals(now, rule) ? now : null;
    }
}

/// <summary>Rules bucketed by the id, class or type of their rightmost compound (the usual right-to-left cascade index).</summary>
internal sealed partial class RuleIndex
{
    private Dictionary<string, List<RuleSel>> _byId;
    private Dictionary<string, List<RuleSel>> _byClass;
    private Dictionary<string, List<RuleSel>> _byTag;
    private Dictionary<string, List<RuleSel>> _byAttribute;
    private List<RuleSel> _generic;
    private List<RuleSel> _documentElement;
    private readonly bool _quirks;

    // Rules shared by every document (the user-agent sheet's), consulted first so candidates stay in rule order.
    private readonly RuleIndex? _base;

    // "like" is the index this one replaces, if any: its sizes are the ones to start with.
    public RuleIndex(bool quirks, RuleIndex? shared = null, RuleIndex? like = null)
    {
        _quirks = quirks;
        _base = shared;
        _byId = MapFor(like?._byId.Count ?? 0);
        _byClass = MapFor(like?._byClass.Count ?? 0);
        _byTag = MapFor(like?._byTag.Count ?? 0);
        _byAttribute = MapFor(like?._byAttribute.Count ?? 0);
        _generic = [];
        _documentElement = [];
    }

    // Most of a document's indexes, laid over the shared rules, file nothing of their own: they have this one map, which is
    // never written, until something is filed.
    private static readonly Dictionary<string, List<RuleSel>> NoKeys = new(StringComparer.Ordinal);

    private static Dictionary<string, List<RuleSel>> MapFor(int keys) => keys == 0 ? NoKeys : new(keys, StringComparer.Ordinal);

    // An index derived from another shares its dictionaries, their buckets and its two lists, and copies each the first time it
    // changes: an edit of one rule must not cost what the page's thousands of rules do.
    private RuleIndex(RuleIndex from, IndexEdit edit)
    {
        _quirks = from._quirks;
        _base = from._base;
        _byId = from._byId;
        _byClass = from._byClass;
        _byTag = from._byTag;
        _byAttribute = from._byAttribute;
        _generic = from._generic;
        _documentElement = from._documentElement;
        OwnCount = from.OwnCount;
        _edit = edit;
    }

    private IndexEdit? _edit;

    /// <summary>
    /// A copy to change while this index stays as it is. Until <see cref="IndexEdit.Finish"/>, an added selector takes its place in the
    /// cascade order; while the edit is removing, "adding" one takes every selector of the leaving rules out of the buckets it is filed in.
    /// </summary>
    public RuleIndex Derive(IndexEdit edit)
    {
        var copy = new RuleIndex(this, edit);
        edit.Indexes.Add(copy);
        return copy;
    }

    internal void Seal() => _edit = null;

    /// <summary>The number of names the index files selectors under.</summary>
    internal int KeyCount => _byId.Count + _byClass.Count + _byTag.Count + _byAttribute.Count;

    // Only a map that was copied for the edit can have lost a selector.
    internal void DropEmptyKeys(HashSet<Dictionary<string, List<RuleSel>>> copied)
    {
        foreach (Dictionary<string, List<RuleSel>> map in (ReadOnlySpan<Dictionary<string, List<RuleSel>>>)[_byId, _byClass, _byTag, _byAttribute])
        {
            if (!copied.Contains(map))
            {
                continue;
            }

            foreach ((string key, List<RuleSel> bucket) in map)
            {
                if (bucket.Count == 0)
                {
                    map.Remove(key);
                }
            }
        }
    }

    private int Step => _edit is { Removing: true } ? -1 : 1;

    private void Put(List<RuleSel> bucket, RuleSel rs)
    {
        if (_edit is null)
        {
            bucket.Add(rs);
        }
        else
        {
            _edit.Put(bucket, rs);
        }
    }

    public int Count => OwnCount + (_base?.Count ?? 0);

    /// <summary>The index of the user-agent sheet's rules this one builds on, if it does.</summary>
    public RuleIndex? Shared => _base;

    private int OwnCount { get; set; }

    /// <summary>True when this index holds selectors of its own, apart from the shared user-agent ones it builds on.</summary>
    public bool HasOwnSelectors => OwnCount > 0;

    public void Add(RuleSel rs, SelectorKey key)
    {
        OwnCount += Step;
        switch (key.Kind)
        {
            case SelectorKeyKind.Id:
                Put(Bucket(ref _byId, _quirks ? Lower(key.Name) : key.Name), rs);
                break;
            case SelectorKeyKind.Class:
                Put(Bucket(ref _byClass, _quirks ? Lower(key.Name) : key.Name), rs);
                break;
            case SelectorKeyKind.Tag:
                Put(Bucket(ref _byTag, key.Name), rs);
                break;
            default:
                Put(Owned(ref _generic), rs);
                break;
        }
    }

    /// <summary>
    /// Adds a style rule's selector. It is filed under its id, class or type; or, when an attribute selector in the same compound is
    /// likely to rule more elements out than the type does, under that attribute; or under a key from <see cref="AddByOtherKey"/> when
    /// it has none of those. A selector that can never match (a pseudo-class that needs script, history or a top layer) is not filed.
    /// For a selector that ends in a pseudo-element, the simple selectors before it say which element it can be asked of.
    /// </summary>
    public void AddSelector(RuleSel rs, SelectorKey key)
    {
        ComplexSelector selector = rs.Rule.Selectors!.Items[rs.Sel];
        Compound subject = selector.Compounds[^1];
        ReadOnlySpan<Simple> parts = subject.Parts;
        for (int i = 0; i < parts.Length; i++)
        {
            if (parts[i].Kind == SimpleKind.PseudoElement)
            {
                // What follows reads the state of the box, not of the element.
                parts = parts[..i];
                break;
            }
        }

        // The pseudo-elements of a host are kept: their rules are asked about through this index too.
        if (!selector.HasPseudoElement || !subject.HasHostForm)
        {
            foreach (Simple p in parts)
            {
                if (p.Kind == SimpleKind.PseudoClass && p.Pseudo == PseudoKind.Never)
                {
                    OwnCount += Step;
                    return;
                }
            }
        }

        if (key.Kind == SelectorKeyKind.Tag)
        {
            // Most elements of a type have none of a given attribute: p[align=left] is a candidate only for the p elements that have an align.
            foreach (Simple p in parts)
            {
                if (p.Kind == SimpleKind.Attribute)
                {
                    OwnCount += Step;
                    Put(Bucket(ref _byAttribute, p.LowerName), rs);
                    return;
                }
            }
        }
        else if (key.Kind == SelectorKeyKind.None)
        {
            OwnCount += Step;
            if (AddByOtherKey(rs, parts))
            {
                return;
            }

            OwnCount -= Step;
        }

        Add(rs, key);
    }

    private static string Lower(string s) => s.AsciiLower();

    // The most buckets one selector is put in, and how far :is() inside :is() is read. Beyond either it is filed as matching anything.
    private const int MaxKeys = 64;
    private const int MaxKeyDepth = 8;

    private enum FileUnder
    {
        Id,
        Class,
        Tag,
        Attribute,
        DocumentElement,
    }

    /// <summary>
    /// Files a selector that has no id, class or type key under something else its rightmost compound requires, so that elements
    /// without it never see the selector as a candidate. An element that can match has at least one of the keys, so the candidates are
    /// a superset of the matches and the cascade's result does not change. Returns false when the compound requires no such key.
    /// An element with two of the keys is offered the selector twice, as one with a repeated class name is.
    /// </summary>
    private bool AddByOtherKey(RuleSel rs, ReadOnlySpan<Simple> parts)
    {
        var keys = new List<(FileUnder Under, string Name)>();
        if (!KeysOf(parts, keys, 0))
        {
            return false;
        }

        foreach ((FileUnder under, string name) in keys)
        {
            List<RuleSel> bucket = under switch
            {
                FileUnder.Id => Bucket(ref _byId, _quirks ? Lower(name) : name),
                FileUnder.Class => Bucket(ref _byClass, _quirks ? Lower(name) : name),
                FileUnder.Tag => Bucket(ref _byTag, name),
                FileUnder.Attribute => Bucket(ref _byAttribute, name),
                _ => Owned(ref _documentElement),
            };
            Put(bucket, rs);
        }

        return true;
    }

    // Adds keys of which an element matching these simple selectors has at least one; false, adding nothing, when there are none.
    private static bool KeysOf(ReadOnlySpan<Simple> parts, List<(FileUnder Under, string Name)> into, int depth)
    {
        // An id, class or type here says most (the caller has already looked for one in the compound a selector is filed by).
        SelectorKey own = default;
        foreach (Simple p in parts)
        {
            if (p.Kind == SimpleKind.Id)
            {
                own = new SelectorKey(SelectorKeyKind.Id, p.Name);
                break;
            }

            if (p.Kind == SimpleKind.Class && own.Kind != SelectorKeyKind.Class)
            {
                own = new SelectorKey(SelectorKeyKind.Class, p.Name);
            }
            else if (p.Kind == SimpleKind.Type && !p.IsUniversal && own.Kind == SelectorKeyKind.None)
            {
                own = new SelectorKey(SelectorKeyKind.Tag, p.LowerName);
            }
        }

        if (own.Kind != SelectorKeyKind.None)
        {
            return AddKey(into, own.Kind == SelectorKeyKind.Id ? FileUnder.Id : own.Kind == SelectorKeyKind.Class ? FileUnder.Class : FileUnder.Tag, own.Name);
        }

        foreach (Simple p in parts)
        {
            switch (p.Kind)
            {
                case SimpleKind.Attribute:
                    // Selectors 4 section 6: an attribute selector matches only an element that has the attribute. HTML elements compare
                    // the name in lower case, others as written; the bucket is the lower-cased name and lookups fold the element's names.
                    return AddKey(into, FileUnder.Attribute, p.LowerName);
                case SimpleKind.PseudoClass when p.Pseudo is PseudoKind.Link or PseudoKind.AnyLink or PseudoKind.Visited:
                    // HTML section 4.16.3: :link and :any-link match a and area elements that have an href attribute.
                    return AddKey(into, FileUnder.Attribute, "href");
                case SimpleKind.PseudoClass when p.Pseudo == PseudoKind.Root:
                    return AddKey(into, FileUnder.DocumentElement, string.Empty);
                case SimpleKind.Heading:
                case SimpleKind.PseudoClass when p.Pseudo == PseudoKind.HeadingAny:
                    // Selectors 5 :heading matches h1 to h6.
                    int mark = into.Count;
                    for (int level = 1; level <= 6; level++)
                    {
                        if (!AddKey(into, FileUnder.Tag, "h" + level.ToString(CultureInfo.InvariantCulture)))
                        {
                            into.RemoveRange(mark, into.Count - mark);
                            return false;
                        }
                    }

                    return true;
                case SimpleKind.Logical when p.Logical is LogicalKind.Is or LogicalKind.Where && depth < MaxKeyDepth && p.Sub is { Count: > 0 } list:
                    // Selectors 4 section 4.2: the element matches one of the arguments, so it has what that argument's last compound requires.
                    if (KeysOfAny(list, into, depth + 1))
                    {
                        return true;
                    }

                    break;
            }
        }

        return false;
    }

    private static bool KeysOfAny(SelectorList list, List<(FileUnder Under, string Name)> into, int depth)
    {
        int mark = into.Count;
        foreach (ComplexSelector argument in list.Items)
        {
            // An argument the forgiving list dropped matches nothing and requires no key.
            if (argument.Invalid)
            {
                continue;
            }

            if (argument.Compounds.Length == 0 || !KeysOf(argument.Compounds[^1].Parts, into, depth))
            {
                into.RemoveRange(mark, into.Count - mark);
                return false;
            }
        }

        return into.Count > mark;
    }

    // Lists hold at most MaxKeys entries, so looking for the key among them is cheap.
    private static bool AddKey(List<(FileUnder Under, string Name)> into, FileUnder under, string name)
    {
        if (into.Contains((under, name)))
        {
            return true;
        }

        if (into.Count == MaxKeys)
        {
            return false;
        }

        into.Add((under, name));
        return true;
    }

    private List<RuleSel> Bucket(ref Dictionary<string, List<RuleSel>> d, string k)
    {
        if (ReferenceEquals(d, NoKeys))
        {
            d = new Dictionary<string, List<RuleSel>>(StringComparer.Ordinal);
            _edit?.CopiedMaps.Add(d);
        }

        bool found = d.TryGetValue(k, out List<RuleSel>? l);
        if (_edit is { } edit)
        {
            if (found && edit.Copied.Contains(l!))
            {
                return l!;
            }

            if (!edit.CopiedMaps.Contains(d))
            {
                d = new Dictionary<string, List<RuleSel>>(d, StringComparer.Ordinal);
                edit.CopiedMaps.Add(d);
            }

            d[k] = l = found ? CopyOf(l!) : new List<RuleSel>(1);
            edit.Copied.Add(l);
        }
        else if (!found)
        {
            // Most keys (the class names of a utility or component sheet) hold one selector.
            d[k] = l = new List<RuleSel>(1);
        }

        return l!;
    }

    // The list to change: in an index derived for an edit, its own copy.
    private List<RuleSel> Owned(ref List<RuleSel> list)
    {
        if (_edit is { } edit && !edit.Copied.Contains(list))
        {
            list = CopyOf(list);
            edit.Copied.Add(list);
        }

        return list;
    }

    // Room for what a few more sheets add, so that the first addition does not double a large bucket.
    private static List<RuleSel> CopyOf(List<RuleSel> list)
    {
        var copy = new List<RuleSel>(list.Count + (list.Count >> 4) + 2);
        copy.AddRange(list);
        return copy;
    }

    /// <summary>Puts each replaced rule's successor where the rule is filed; for an index derived for an edit.</summary>
    public void Substitute(Replacements replaced)
    {
        var keys = new List<string>();
        Substitute(ref _byId, replaced, keys);
        Substitute(ref _byClass, replaced, keys);
        Substitute(ref _byTag, replaced, keys);
        Substitute(ref _byAttribute, replaced, keys);
        if (Holds(_generic, replaced))
        {
            Replace(Owned(ref _generic), replaced);
        }

        if (Holds(_documentElement, replaced))
        {
            Replace(Owned(ref _documentElement), replaced);
        }
    }

    private void Substitute(ref Dictionary<string, List<RuleSel>> buckets, Replacements replaced, List<string> keys)
    {
        keys.Clear();
        foreach ((string key, List<RuleSel> bucket) in buckets)
        {
            if (Holds(bucket, replaced))
            {
                keys.Add(key);
            }
        }

        foreach (string key in keys)
        {
            Replace(Bucket(ref buckets, key), replaced);
        }
    }

    private static bool Holds(List<RuleSel> bucket, Replacements replaced)
    {
        foreach (RuleSel rs in bucket)
        {
            if (replaced.Of(rs.Rule) is not null)
            {
                return true;
            }
        }

        return false;
    }

    private static void Replace(List<RuleSel> bucket, Replacements replaced)
    {
        for (int i = 0; i < bucket.Count; i++)
        {
            if (replaced.Of(bucket[i].Rule) is { } now)
            {
                bucket[i] = bucket[i] with { Rule = now };
            }
        }
    }

    /// <summary>Adds the candidate selectors for an element: those whose key it could satisfy. The caller still matches each. Allocation-free.</summary>
    public void Collect(Node element, List<RuleSel> into)
    {
        var sink = new Copy(into);
        Visit(element, ref sink);
    }

    /// <summary>As <see cref="Collect(Node, List{RuleSel})"/>, but adds the buckets that hold the candidates, in the same order, and copies no selector.</summary>
    public void Collect(Node element, List<List<RuleSel>> into)
    {
        var sink = new Refer(into);
        Visit(element, ref sink);
    }

    private interface ISink
    {
        void Take(List<RuleSel> bucket);
    }

    private readonly struct Copy(List<RuleSel> into) : ISink
    {
        public void Take(List<RuleSel> bucket) => into.AddRange(bucket);
    }

    private readonly struct Refer(List<List<RuleSel>> into) : ISink
    {
        public void Take(List<RuleSel> bucket)
        {
            if (bucket.Count > 0)
            {
                into.Add(bucket);
            }
        }
    }

    private void Visit<TSink>(Node element, ref TSink into)
        where TSink : struct, ISink
    {
        _base?.Visit(element, ref into);
        // By the atoms of the names: comparing each attribute's name as text costs more than the lookup, on pages with many attributes.
        if (_byId.Count > 0 && element.FindAttr(N.Id) is int at && at >= 0 && element.AttrValue(at) is { Length: > 0 } id && TryBucket(_byId, id, out List<RuleSel>? l))
        {
            into.Take(l);
        }

        if (_byClass.Count > 0 && element.TryGetStyleClass(out ReadOnlySpan<char> cls))
        {
            // A class written twice must not offer its rules twice: each time costs as much as the first. A short value is
            // looked back through, a long one remembers the buckets it has given.
            HashSet<List<RuleSel>>? given = cls.Length > MaxClassLookBack ? [] : null;
            int i = 0;
            while (i < cls.Length)
            {
                int skip = cls[i..].IndexOfAnyExcept(s_spaces);
                if (skip < 0)
                {
                    break;
                }

                int s = i + skip;
                int length = cls[s..].IndexOfAny(s_spaces);
                i = length < 0 ? cls.Length : s + length;

                if (i > s && TryBucket(_byClass, cls.Slice(s, i - s), out List<RuleSel>? l2)
                    && (given?.Add(l2) ?? !Repeats(cls[..s], cls.Slice(s, i - s))))
                {
                    into.Take(l2);
                }
            }
        }

        if (_byTag.Count > 0 && TryBucket(_byTag, element.LocalName, out List<RuleSel>? l3, true))
        {
            into.Take(l3);
        }

        if (_byAttribute.Count > 0)
        {
            CollectByAttribute(element, ref into);
        }

        if (_documentElement.Count > 0 && IsDocumentElement(element))
        {
            into.Take(_documentElement);
        }

        into.Take(_generic);
    }

    private const int MaxClassLookBack = 256;

    // Whether the class is among those before it, compared as the buckets are: ASCII case aside in quirks mode.
    private bool Repeats(ReadOnlySpan<char> before, ReadOnlySpan<char> name)
    {
        int i = 0;
        while (i < before.Length)
        {
            while (i < before.Length && IsSpace(before[i]))
            {
                i++;
            }

            int s = i;
            while (i < before.Length && !IsSpace(before[i]))
            {
                i++;
            }

            ReadOnlySpan<char> other = before[s..i];
            if (other.SequenceEqual(name) || (_quirks && System.Text.Ascii.EqualsIgnoreCase(other, name)))
            {
                return true;
            }
        }

        return false;
    }

    // As :root matches (Selectors 4 section 14.1).
    private static bool IsDocumentElement(Node element)
    {
        Arena a = element.Document!.Arena;
        int parent = a.Parent[element.Index];
        return parent >= 0 && a.Kind[parent] == (byte)NodeKind.Document;
    }

    private void CollectByAttribute<TSink>(Node element, ref TSink into)
        where TSink : struct, ISink
    {
        Document doc = element.Document!;
        Arena a = doc.Arena;
        int start = a.AttrStart[element.Index];
        int end = start + a.AttrCount[element.Index];
        for (int i = start; i < end; i++)
        {
            if (TryBucket(_byAttribute, doc.Names.NameOf(a.AName[i]), out List<RuleSel>? l, true))
            {
                into.Take(l);
            }
        }
    }

    // The bucket for a name; quirks mode (and tag names always) compare ASCII case-insensitively, by folding into a stack buffer.
    private bool TryBucket(Dictionary<string, List<RuleSel>> map, ReadOnlySpan<char> key, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out List<RuleSel>? list, bool fold = false)
    {
        var lookup = map.GetAlternateLookup<ReadOnlySpan<char>>();
        if (!(_quirks || fold) || !HasUpper(key))
        {
            return lookup.TryGetValue(key, out list);
        }

        if (key.Length <= 128)
        {
            Span<char> buf = stackalloc char[key.Length];
            for (int i = 0; i < key.Length; i++)
            {
                char c = key[i];
                buf[i] = c is >= 'A' and <= 'Z' ? (char)(c + 0x20) : c;
            }

            return lookup.TryGetValue(buf, out list);
        }

        return map.TryGetValue(key.ToString().AsciiLower(), out list);
    }

    private static bool HasUpper(ReadOnlySpan<char> s)
    {
        foreach (char c in s)
        {
            if (c is >= 'A' and <= 'Z')
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsSpace(char c) => c is ' ' or '\t' or '\n' or '\r' or '\f';

    private static readonly System.Buffers.SearchValues<char> s_spaces = System.Buffers.SearchValues.Create(" \t\n\r\f");
}

/// <summary>
/// The style rules of a document under one <see cref="StyleContext"/> media state: the user-agent, user and author sheets
/// (with imports, media, supports, layers and nesting resolved) flattened in cascade order and indexed for matching.
/// </summary>
internal sealed class RuleDatabase
{
    /// <summary>
    /// The user-agent rules, flattened and indexed once and shared by every document in the same compatibility mode; they come first in
    /// <see cref="Rules"/> and the indexes below fall back to the shared ones. Null when the document does not use the shared set.
    /// </summary>
    public RuleDatabase? Shared;

    // The simple selectors the sheets parsed into this database share.
    public readonly SelectorInterner SelectorInterner = new();

    /// <summary>The work the gather that made this database did: rules whose selectors were parsed, filed in the indexes and read for the invalidation map.</summary>
    public int RulesParsed, RulesIndexed, RulesMapped;

    /// <summary>On a shared database: what <see cref="StyleEngine.Summarize"/> found in its rules.</summary>
    public StyleEngine.RuleSummary? Summary;

    /// <summary>On a shared database: how many rules, sheets and keyframe rules came before any author source.</summary>
    public int OrderCount;

    /// <summary>One more than the largest <see cref="StyleRule.Id"/>: ids are unique but, after sheets went, not dense.</summary>
    public int NextRuleId;

    /// <summary>The source sheets of the gather, in order, without the shared user-agent ones.</summary>
    public readonly List<GatherSegment> Segments = [];

    public int NextSlot;

    /// <summary>By <see cref="GatherSegment.Slot"/>: the place in the cascade order of the segment's first rule.</summary>
    public long[] OrderBase = [];

    /// <summary>The place of a rule in the order of appearance (CSS Cascade 5 section 6.1).</summary>
    public long OrderOf(StyleRule r) => r.Slot < 0 ? r.Order : OrderBase[r.Slot] + r.Order;

    /// <summary>The media the rules were gathered under: every query answered for them.</summary>
    public MediaFeatures? GatheredMedia;

    /// <summary>What the gather was told that decides what a sheet flattens to.</summary>
    public GatherOptions? GatheredWith;

    /// <summary>Not written after the gather: one that took the same rules in the same order holds the earlier gather's list.</summary>
    public List<StyleRule> Rules = [];

    /// <summary>
    /// A number for each shadow tree, by its root's arena index, that a restyle carries to the same tree in the next document, where the
    /// root usually has another index. Styles and layer names refer to a tree by this number, so they survive the renumbering.
    /// </summary>
    public readonly Dictionary<int, int> TreeIds = [];

    /// <summary>The root index of each tree number (the reverse of <see cref="TreeIds"/>).</summary>
    public readonly Dictionary<int, int> TreeRoots = [];

    public int NextTreeId = 1;

    // Shadow trees with equal style sheets share one set of rules, filed under one scope number: the number of the first such tree, kept while
    // those sheets are in use. A tree that is not listed here reads the rules filed under its own number; scope 0 has none.
    public readonly Dictionary<int, int> ScopeOfTree = [];
    public readonly Dictionary<TreeSheets, int> ScopesBySheets = [];

    // The tree a context rank belongs to.
    public readonly Dictionary<int, int> TreeOfRank = [];

    public int ScopeOf(int tree) => tree >= 0 && ScopeOfTree.TryGetValue(tree, out int scope) ? scope : tree;

    /// <summary>
    /// A sheet that trees with different lists of sheets apply is flattened once, under a scope of its own, which those trees' scopes read
    /// beside their own rules. By such a tree scope: for each sheet of its list, the scope of its own the sheet's rules are filed in, or 0.
    /// </summary>
    public readonly Dictionary<int, int[]> Borrowed = [];

    /// <summary>The scopes of sheets on their own that some tree scope reads.</summary>
    public readonly HashSet<int> SharedScopes = [];

    /// <summary>Whether the trees of <paramref name="scope"/> read the rules filed in <paramref name="ruleScope"/>.</summary>
    public bool Reads(int scope, int ruleScope) =>
        scope == ruleScope || (Borrowed.Count != 0 && ruleScope > 0 && Borrowed.TryGetValue(scope, out int[]? from) && Array.IndexOf(from, ruleScope) >= 0);

    /// <summary>The media queries of elements, adopted sheets and imports by their text, kept for the gather after this one.</summary>
    public readonly Dictionary<string, MediaQueryList> ParsedQueries = new(StringComparer.Ordinal);

    /// <summary>The parsed text of each <c>style</c> element, so equal texts are parsed once, also by the gather after this one.</summary>
    public readonly ElementTexts ParsedSheets = new();

    /// <summary>The parsed sheets this gather got as resources (linked, imported and host-supplied ones), kept for the gather after it.</summary>
    public readonly Dictionary<SheetResourceKey, (SheetResourceKey Key, Stylesheet Sheet)> ParsedResources = [];

    /// <summary>One more than the largest container condition id.</summary>
    public int ConditionCount => _containerConditions;

    public void ContinueConditions(int from) => _containerConditions = Math.Max(_containerConditions, from);

    /// <summary>The parse limits the sheets were parsed under; a gather with other limits reuses none of them.</summary>
    public (int Input, int Tokens, int Depth) ParseLimits;

    /// <summary>The layer names of each tree (0 is the document and the sheets outside every tree), for telling whether a tree's layer order changed.</summary>
    public readonly Dictionary<int, string> LayerSignatures = [];

    /// <summary>
    /// The rank of each shadow tree in shadow-including tree order, by the tree's number (CSS Cascade 5 §6.1 "context": of two normal declarations the one
    /// from the earlier tree wins; of two important ones, the later). The document is 0 and is not listed.
    /// </summary>
    public readonly Dictionary<int, int> ContextRanks = [];

    public int RankOfTree(int tree) => tree >= 0 && ContextRanks.TryGetValue(tree, out int rank) ? rank : 0;

    /// <summary>Where the trees were in the document that was gathered; null when it had none.</summary>
    public TreeFrame? Frame;

    /// <summary>
    /// Selectors of shadow-tree style sheets that need more than the rightmost-key index, by the number of the tree the sheet belongs to (-1 for the document,
    /// for <c>::part()</c>): those whose subject mentions <c>:host</c>, those ending in <c>::slotted()</c>, and those ending in <c>::part()</c>.
    /// </summary>
    public readonly Dictionary<int, List<RuleSel>> HostRules = [];

    public readonly Dictionary<int, List<RuleSel>> SlottedRules = [];
    public readonly Dictionary<int, List<RuleSel>> PartRules = [];

    /// <summary>As <see cref="SlottedRules"/> and <see cref="PartRules"/> for a selector that goes on to a pseudo-element, by tree and the pseudo-element's canonical name.</summary>
    public readonly Dictionary<(int Root, string Pseudo), List<RuleSel>> ScopedPseudoRules = [];

    public bool HasScopedRules;

    /// <summary>True when a rule's scoping root is found from its style sheet's owner node (<c>@scope</c> without a scope-start).</summary>
    public bool HasImplicitScopes;

    /// <summary>The selector lists of rules inside <c>@scope</c>, by what each was made from, for the next gather to take over.</summary>
    public readonly Dictionary<string, SelectorList> ScopedPreludes = new(StringComparer.Ordinal);

    /// <summary>True when an <c>@container</c> rule holds style rules, so every element's rules are checked against its query containers.</summary>
    public bool HasContainerRules;

    private int _starting;

    /// <summary>True when a rule is inside <c>@starting-style</c>. Looked for on first use.</summary>
    public bool HasStartingRules
    {
        get
        {
            int known = Volatile.Read(ref _starting);
            if (known == 0)
            {
                known = 1;
                if (HasContainerRules)
                {
                    foreach (StyleRule rule in Rules)
                    {
                        if (rule.Container is { NeedsStarting: true })
                        {
                            known = 2;
                            break;
                        }
                    }
                }

                Volatile.Write(ref _starting, known);
            }

            return known == 2;
        }
    }

    /// <summary>True when an <c>@container</c> condition reads custom properties of the container: a <c>style()</c> query, or a size compared with a function.</summary>
    public bool HasContainerCustomReaders;

    /// <summary>Some container condition calls <c>sibling-index()</c> or <c>sibling-count()</c>.</summary>
    public bool ContainersCountTree;

    private ContainerAttributes? _containerAttributes;

    /// <summary>
    /// The attributes the <c>attr()</c> functions of <c>@container</c> conditions read from the query container, which no selector names:
    /// empty when none does, null when the text does not tell, so that any attribute may be read. Made on first use.
    /// </summary>
    public IReadOnlySet<string>? GetContainerAttributes() =>
        (Volatile.Read(ref _containerAttributes) ?? Interlocked.CompareExchange(ref _containerAttributes, ReadContainerAttributes(), null) ?? _containerAttributes).Names;

    private sealed record ContainerAttributes(IReadOnlySet<string>? Names);

    private ContainerAttributes ReadContainerAttributes()
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (!HasContainerCustomReaders)
        {
            return new ContainerAttributes(names);
        }

        var seen = new HashSet<ContainerCondition>();
        foreach (StyleRule rule in Rules)
        {
            for (ContainerCondition? c = rule.Container; c is not null && seen.Add(c); c = c.Outer)
            {
                string text = c.Text;
                for (int i = text.IndexOf("attr(", StringComparison.OrdinalIgnoreCase); i >= 0; i = text.IndexOf("attr(", i + 1, StringComparison.OrdinalIgnoreCase))
                {
                    int start = i + 5;
                    while (start < text.Length && text[start] is ' ' or '\t' or '\r' or '\n' or '\f')
                    {
                        start++;
                    }

                    int end = start;
                    while (end < text.Length && (char.IsAsciiLetterOrDigit(text[end]) || text[end] is '-' or '_' || text[end] >= 0x80))
                    {
                        end++;
                    }

                    // An escape, a namespace or a substitution can spell any name.
                    if (end == start || (end < text.Length && text[end] is '\\' or '(' or '|'))
                    {
                        return new ContainerAttributes(null);
                    }

                    names.Add(text[start..end]);
                }
            }
        }

        return new ContainerAttributes(names);
    }

    private ContainerReaders? _containerReaders;

    /// <summary>The selectors of the rules inside <c>@container</c>: what a container's size can change. Made on first use.</summary>
    public ContainerReaders GetContainerReaders()
    {
        if (Volatile.Read(ref _containerReaders) is { } made)
        {
            return made;
        }

        RuleIndex? elements = null, boxes = null;
        if (HasContainerRules)
        {
            foreach (StyleRule r in Rules)
            {
                if (r.Container is null || r.Selectors is null)
                {
                    continue;
                }

                for (int s = 0; s < r.Selectors.Count; s++)
                {
                    RuleIndex index = r.Selectors.HasPseudoElement(s) ? boxes ??= new RuleIndex(Quirks) : elements ??= new RuleIndex(Quirks);
                    index.Add(new RuleSel(r, s, r.Selectors.GetSpecificity(s)), r.Selectors.GetKey(s));
                }
            }
        }

        static bool Contained(IEnumerable<List<RuleSel>> lists) => lists.Any(l => l.Any(r => r.Rule.Container is not null));
        var result = new ContainerReaders(
            elements, boxes, Contained(HostRules.Values) || Contained(SlottedRules.Values) || Contained(PartRules.Values), Contained(ScopedPseudoRules.Values));
        Volatile.Write(ref _containerReaders, result);
        return result;
    }

    private int _containerConditions;

    /// <summary>The next id for a container condition (they key per-element memos).</summary>
    public int NextConditionId() => _containerConditions++;

    private int _scopedDependencies = -1;

    /// <summary>What the selectors of the <c>:host</c>, <c>::slotted()</c> and <c>::part()</c> rules read, all together.</summary>
    public SelectorDependencies ScopedDependencies
    {
        get
        {
            if (_scopedDependencies < 0)
            {
                SelectorDependencies read = SelectorDependencies.None;
                foreach (List<RuleSel> list in HostRules.Values.Concat(SlottedRules.Values).Concat(PartRules.Values).Concat(ScopedPseudoRules.Values))
                {
                    foreach (RuleSel rs in list)
                    {
                        read |= rs.Rule.Selectors!.Dependencies;
                    }
                }

                _scopedDependencies = (int)read;
            }

            return (SelectorDependencies)_scopedDependencies;
        }
    }

    private HashSet<string>? _scopedAttributes;
    private bool _scopedInScope;

    /// <summary>
    /// Whether a <c>:host</c>, <c>::slotted()</c> or <c>::part()</c> rule can match otherwise when the attribute of this name changes, for a
    /// name no pseudo-class reads (<c>style</c>, <c>data-*</c>): one of their selectors names it, or a rule stands in an <c>@scope</c> block.
    /// </summary>
    public bool ScopedRulesMayRead(string attribute)
    {
        if (_scopedAttributes is not { } names)
        {
            names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (List<RuleSel> list in HostRules.Values.Concat(SlottedRules.Values).Concat(PartRules.Values).Concat(ScopedPseudoRules.Values))
            {
                foreach (RuleSel rs in list)
                {
                    _scopedInScope |= rs.Rule.CssScope is not null;
                    AddAttributeNames(rs.Rule.Selectors!, names);
                }
            }

            _scopedAttributes = names;
        }

        return _scopedInScope || names.Contains(attribute);

        static void AddAttributeNames(SelectorList selectors, HashSet<string> into)
        {
            foreach (ComplexSelector complex in selectors.Items)
            {
                foreach (Compound compound in complex.Compounds)
                {
                    foreach (Simple s in compound.Parts)
                    {
                        if (s.Kind == SimpleKind.Attribute)
                        {
                            into.Add(s.LowerName);
                        }

                        if (s.Sub is { } inner)
                        {
                            AddAttributeNames(inner, into);
                        }
                    }
                }
            }
        }
    }

    /// <summary>True when a scoped rule reads interaction state, so a state change can restyle across trees.</summary>
    public bool HasDynamicScoped;

    public readonly List<StyleSheetInfo> Sheets = [];
    public readonly List<StyleDiagnostic> Diagnostics = [];
    public LayerTree Layers = new();

    /// <summary>Every <c>@keyframes</c> rule that applies, in document order.</summary>
    public readonly List<KeyframeEntry> KeyframeEntries = [];

    /// <summary>Each media query list the gather asked, once, with its answer.</summary>
    public readonly Dictionary<MediaQueryList, bool> MediaAnswers = [];

    /// <summary>What chose the user-agent rules.</summary>
    public (bool Scripting, bool ForcedColors) UserAgentMedia;

    private MediaDependencies? _mediaDependencies;

    /// <summary>What the styles read of the media features besides the queries. Found on the first change of media.</summary>
    public MediaDependencies MediaDependencies => _mediaDependencies ??= MediaDependencies.Of(this);

    /// <summary>True when a gather under these features would take the same rules: every query it asked answers as it did.</summary>
    public bool AnswersAlike(MediaFeatures media)
    {
        if (UserAgentMedia != (media.Scripting != "none", media.ForcedColors))
        {
            return false;
        }

        foreach ((MediaQueryList query, bool answer) in MediaAnswers)
        {
            if (query.Matches(media) != answer)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>The registrations of valid <c>@property</c> rules by name; of several rules for one name, the last.</summary>
    public readonly Dictionary<string, RegisteredProperty> PropertyRules = new(StringComparer.Ordinal);

    /// <summary>Every @property rule that registers, in the order they were gathered.</summary>
    public readonly List<(string Name, RegisteredProperty Property, StyleOrigin Origin, int Layer)> PropertyEntries = [];

    // Of several @property rules for one name: the later origin, then the later layer, then the later rule (CSS Cascade 5 section 6.4).
    public void BuildPropertyWinners()
    {
        var best = new Dictionary<string, (StyleOrigin Origin, int Rank)>(StringComparer.Ordinal);
        foreach ((string name, RegisteredProperty property, StyleOrigin origin, int layer) in PropertyEntries)
        {
            int rank = Layers.RankOf(layer);
            if (!best.TryGetValue(name, out var held) || (origin != held.Origin ? origin > held.Origin : rank >= held.Rank))
            {
                best[name] = (origin, rank);
                PropertyRules[name] = property;
            }
        }
    }

    /// <summary>The valid <c>@function</c> rules in the order met.</summary>
    public readonly List<FunctionRule> FunctionEntries = [];

    // The winning function by tree (-1: the document, user and user-agent sheets) and name.
    private readonly Dictionary<(int Tree, string Name), FunctionRule> _functions = [];

    /// <summary>The <c>@container</c> rules inside function bodies.</summary>
    public readonly List<ContainerCondition> FunctionContainers = [];

    /// <summary>Whether some function's body reads its element with <c>attr()</c> or a tree-counting function.</summary>
    public bool FunctionsReadElement;

    // Of several rules for one name in a tree: the later origin, then the later layer, then the later rule (CSS Mixins 1 "The @function Rule").
    public void BuildFunctionWinners()
    {
        foreach (FunctionRule f in FunctionEntries)
        {
            (int, string) key = (f.ScopeRoot, f.Name);
            if (!_functions.TryGetValue(key, out FunctionRule? best)
                || (f.Origin != best.Origin ? f.Origin > best.Origin : Layers.RankOf(f.Layer) >= Layers.RankOf(best.Layer)))
            {
                _functions[key] = f;
                FunctionsReadElement |= DashedFunction.ReadsElement(f);
            }
        }
    }

    /// <summary>The function a name written in tree <paramref name="scope"/> refers to (names are tree-scoped), or null.</summary>
    public FunctionRule? FindFunction(int scope, string name)
    {
        if (FunctionEntries.Count == 0)
        {
            return null;
        }

        for (int s = scope, guard = 0; s >= 0 && guard < 4096; s = OuterScope(s), guard++)
        {
            if (_functions.TryGetValue((ScopeOf(s), name), out FunctionRule? rule))
            {
                return rule;
            }
        }

        return _functions.GetValueOrDefault((-1, name));
    }

    /// <summary>The winning rule for each name (see <see cref="KeyframesRule"/>).</summary>
    public readonly Dictionary<string, KeyframesRule> KeyframeWinners = new(StringComparer.Ordinal);

    /// <summary>Resolved keyframes by computed style, so reading them again for an element costs nothing.</summary>
    public readonly System.Runtime.CompilerServices.ConditionalWeakTable<ComputedStyle, ResolvedKeyframes?[]> KeyframeCache = new();

    private System.Runtime.CompilerServices.ConditionalWeakTable<ComputedStyle, ResolvedKeyframes?[]>.CreateValueCallback? _keyframeCreate;

    private KeyframesRule[]? _sortedKeyframes;

    public IReadOnlyList<KeyframesRule> SortedKeyframes()
    {
        KeyframesRule[]? s = Volatile.Read(ref _sortedKeyframes);
        if (s is null)
        {
            s = [.. KeyframeWinners.Values.OrderBy(r => r.Name, StringComparer.Ordinal)];
            _sortedKeyframes = s;
        }

        return s;
    }

    public ResolvedKeyframes?[] KeyframesOf(ComputedStyle style) =>
        KeyframeCache.TryGetValue(style, out ResolvedKeyframes?[]? cached) ? cached : KeyframeCache.GetValue(style, _keyframeCreate ??= s => KeyframeResolver.ForStyle(this, s));

    // The winner is the unprefixed rule over a prefixed one (as in Chrome), then the later origin, the later layer of the origin, the later rule.
    public void BuildKeyframeWinners()
    {
        var best = new Dictionary<string, KeyframeEntry>(StringComparer.Ordinal);
        var scoped = new Dictionary<(int, string), KeyframeEntry>();
        foreach (KeyframeEntry e in KeyframeEntries)
        {
            if (e.ScopeRoot >= 0)
            {
                if (!scoped.TryGetValue((e.ScopeRoot, e.Name), out KeyframeEntry? sc) || Beats(e, sc))
                {
                    scoped[(e.ScopeRoot, e.Name)] = e;
                }

                continue;
            }

            if (!best.TryGetValue(e.Name, out KeyframeEntry? cur) || Beats(e, cur))
            {
                best[e.Name] = e;
            }
        }

        foreach (KeyValuePair<string, KeyframeEntry> kv in best)
        {
            KeyframeWinners[kv.Key] = new KeyframesRule(this, kv.Value);
        }

        // A tree that reads sheets from scopes of their own has their names beside its own.
        if (Borrowed.Count > 0 && scoped.Count > 0)
        {
            ILookup<int, KeyframeEntry> filed = scoped.Values.ToLookup(e => e.ScopeRoot);
            foreach ((int scope, int[] from) in Borrowed)
            {
                foreach (int other in from)
                {
                    foreach (KeyframeEntry e in filed[other])
                    {
                        if (!scoped.TryGetValue((scope, e.Name), out KeyframeEntry? had) || Beats(e, had))
                        {
                            scoped[(scope, e.Name)] = e;
                        }
                    }
                }
            }
        }

        var made = new Dictionary<KeyframeEntry, KeyframesRule>();
        foreach (KeyValuePair<(int, string), KeyframeEntry> kv in scoped)
        {
            if (!made.TryGetValue(kv.Value, out KeyframesRule? rule))
            {
                made[kv.Value] = rule = new KeyframesRule(this, kv.Value);
            }

            ScopedKeyframeWinners[kv.Key] = rule;
        }

        HasScopedKeyframes = scoped.Count > 0;
    }

    /// <summary>Every <c>@counter-style</c> rule that defines a counter style, in document order.</summary>
    public readonly List<CounterStyleEntry> CounterStyleEntries = [];

    // The @view-transition rules of the document tree, in the order met.
    public readonly List<(StyleOrigin Origin, int Layer, CssNode Node)> ViewTransitionEntries = [];

    // Rules cascade whole: the later origin wins, then the later layer, then the later rule (CSS View Transitions 2 section 12.3).
    public ViewTransitionRule? ViewTransitionWinner()
    {
        if (ViewTransitionEntries.Count == 0)
        {
            return null;
        }

        (StyleOrigin Origin, int Layer, CssNode Node) best = ViewTransitionEntries[0];
        foreach ((StyleOrigin Origin, int Layer, CssNode Node) e in ViewTransitionEntries)
        {
            if (e.Origin != best.Origin ? e.Origin > best.Origin : Layers.RankOf(e.Layer) >= Layers.RankOf(best.Layer))
            {
                best = e;
            }
        }

        return ViewTransitionRule.Read(best.Node);
    }

    private readonly Dictionary<string, CounterStyleRule> _counterWinners = new(StringComparer.Ordinal);

    private readonly Dictionary<(int Root, string Name), CounterStyleRule> _scopedCounterWinners = [];

    private readonly Dictionary<int, IReadOnlyList<CounterStyleRule>> _counterLists = [];

    // Of several rules with one name in one tree, the later origin wins, then the later layer, then the later rule (CSS Counter Styles 3 section 3).
    public void BuildCounterStyleWinners()
    {
        var best = new Dictionary<(int, string), CounterStyleEntry>();
        foreach (CounterStyleEntry e in CounterStyleEntries)
        {
            if (!best.TryGetValue((e.ScopeRoot, e.Name), out CounterStyleEntry? cur) || CounterBeats(e, cur))
            {
                best[(e.ScopeRoot, e.Name)] = e;
            }
        }

        foreach (KeyValuePair<(int, string), CounterStyleEntry> kv in best)
        {
            var rule = new CounterStyleRule(this, kv.Value);
            if (kv.Key.Item1 < 0)
            {
                _counterWinners[kv.Key.Item2] = rule;
            }
            else
            {
                _scopedCounterWinners[kv.Key] = rule;
            }
        }
    }

    private bool CounterBeats(CounterStyleEntry a, CounterStyleEntry b)
    {
        if (a.Origin != b.Origin)
        {
            return a.Origin > b.Origin;
        }

        int ra = Layers.RankOf(a.Layer), rb = Layers.RankOf(b.Layer);
        return ra != rb ? ra > rb : a.Order > b.Order;
    }

    /// <summary>The rule a counter-style name from the tree of <paramref name="scope"/> refers to: that tree's, else its host's tree's, out to the document (a tree-scoped name).</summary>
    public CounterStyleRule? FindCounterStyle(int scope, string name)
    {
        for (int s = scope, guard = 0; s >= 0 && guard < 4096; s = OuterScope(s), guard++)
        {
            if (_scopedCounterWinners.TryGetValue((ScopeOf(s), name), out CounterStyleRule? r))
            {
                return r;
            }
        }

        return _counterWinners.TryGetValue(name, out CounterStyleRule? d) ? d : null;
    }

    /// <summary>Whether some shadow tree has counter styles of its own.</summary>
    public bool HasScopedCounterStyles => _scopedCounterWinners.Count > 0;

    /// <summary>The effective rules of a tree: its own, then those of the trees around it that it does not shadow, in cascade order (origin, layer, source order).</summary>
    public IReadOnlyList<CounterStyleRule> CounterStylesIn(int scope)
    {
        lock (_counterLists)
        {
            if (_counterLists.TryGetValue(scope, out IReadOnlyList<CounterStyleRule>? cached))
            {
                return cached;
            }

            var byName = new Dictionary<string, CounterStyleRule>(_counterWinners, StringComparer.Ordinal);
            var chain = new List<int>();
            for (int s = scope, guard = 0; s >= 0 && guard < 4096; s = OuterScope(s), guard++)
            {
                chain.Add(s);
            }

            for (int k = chain.Count - 1; k >= 0; k--)
            {
                foreach (KeyValuePair<(int Root, string Name), CounterStyleRule> kv in _scopedCounterWinners)
                {
                    if (kv.Key.Root == ScopeOf(chain[k]))
                    {
                        byName[kv.Key.Name] = kv.Value;
                    }
                }
            }

            // How far inside the trees around this one a rule's scope is: 0 for the document.
            int Depth(int filed)
            {
                for (int k = 0; filed >= 0 && k < chain.Count; k++)
                {
                    if (ScopeOf(chain[k]) == filed)
                    {
                        return chain.Count - k;
                    }
                }

                return 0;
            }

            // Cascade order: origin, then the outer trees before the inner ones (an inner tree's rule beats an outer one's), then layer, then source order.
            var list = new List<CounterStyleRule>(byName.Values);
            list.Sort((x, y) =>
            {
                CounterStyleEntry ex = x.Entry, ey = y.Entry;
                int c = ex.Origin.CompareTo(ey.Origin);
                c = c != 0 ? c : Depth(ex.ScopeRoot).CompareTo(Depth(ey.ScopeRoot));
                c = c != 0 ? c : Layers.RankOf(ex.Layer).CompareTo(Layers.RankOf(ey.Layer));
                return c != 0 ? c : ex.Order.CompareTo(ey.Order);
            });
            return _counterLists[scope] = list;
        }
    }

    /// <summary>The <c>@keyframes</c> rules of shadow trees, by the tree's number and the name. A root's names are visible in its own tree and, for rules from it, nowhere else.</summary>
    public readonly Dictionary<(int Root, string Name), KeyframesRule> ScopedKeyframeWinners = [];

    public bool HasScopedKeyframes;

    /// <summary>
    /// The rule an <c>animation-name</c> from the tree of <paramref name="scope"/> names (CSS Scoping 1 §3.5 tree-scoped names): the rule of that
    /// tree, else of the tree that holds its host, and so on out to the document, which also holds the user-agent and user sheets' rules.
    /// </summary>
    public bool FindKeyframes(int scope, string name, out KeyframesRule? rule)
    {
        for (int s = scope, guard = 0; s >= 0 && guard < 4096; s = OuterScope(s), guard++)
        {
            if (ScopedKeyframeWinners.TryGetValue((ScopeOf(s), name), out rule))
            {
                return true;
            }
        }

        return KeyframeWinners.TryGetValue(name, out rule);
    }

    /// <summary>For a tree, the number of the tree that holds its host, or -1 for the document.</summary>
    public readonly Dictionary<int, int> OuterScopes = [];

    private int OuterScope(int root) => OuterScopes.TryGetValue(root, out int o) ? o : -1;

    private bool Beats(KeyframeEntry a, KeyframeEntry b)
    {
        if (a.Prefixed != b.Prefixed)
        {
            return !a.Prefixed;
        }

        if (a.Origin != b.Origin)
        {
            return a.Origin > b.Origin;
        }

        int ra = Layers.RankOf(a.Layer), rb = Layers.RankOf(b.Layer);
        return ra != rb ? ra > rb : a.Order > b.Order;
    }

    public RuleIndex Index = null!;
    public RuleIndex DynamicIndex = null!;

    /// <summary>
    /// The compounds of dynamic selectors that read an interaction state (<c>:hover</c>, <c>:active</c>, <c>:focus</c>, <c>:focus-visible</c>, <c>:focus-within</c>, <c>:target</c>), with how far
    /// a change at one of them reaches along the selector's combinators. A compound that reads focus inside <c>:has()</c> is marked: it can change
    /// only at the focused element's ancestors, and at the earlier siblings of those when the <c>:has()</c> argument uses a sibling combinator.
    /// </summary>
    public List<FocusAnchor>? FocusAnchors;

    /// <summary>
    /// The focus anchors bucketed by the id, class or type their compound requires, so that testing an element touches only the anchors it
    /// could satisfy. Each entry's <c>Sel</c> is the position in <see cref="FocusAnchors"/>; the rule is unused.
    /// </summary>
    public RuleIndex? FocusAnchorIndex;

    /// <summary>True when some focus anchor reads focus inside a <c>:has()</c> that uses a sibling combinator.</summary>
    public bool HasSidewaysFocus;

    /// <summary>True when a dynamic selector reads an interaction state inside a logical argument that has a combinator, which the anchors cannot reach; a state change then tests every element.</summary>
    public bool StateNestedReach;

    /// <summary>The same for a selector of a pseudo-element rule: a state change then cannot name the elements whose pseudo-elements it reaches.</summary>
    public bool PseudoNestedReach;

    /// <summary>Just the selectors behind <see cref="StateNestedReach"/>, so a state change tests every element against those alone, not against every dynamic rule.</summary>
    public RuleIndex NestedReachIndex = null!;

    /// <summary>True when a rule styling <c>::before</c>, <c>::after</c> or <c>::marker</c> reads an interaction state (<c>:hover</c>, <c>:focus</c>, …).</summary>
    public bool PseudoElementDynamic;

    /// <summary>True when a rule styling any pseudo-element, the user-agent sheet's included, reads state; a cached pseudo-element style is valid only for the state version it was made under.</summary>
    public bool PseudoAnyDynamic;

    /// <summary>Rules whose selector ends in <c>::before</c>, <c>::after</c> or <c>::marker</c>, by pseudo-element name; the index keys come from the originating element's compound.</summary>
    public readonly Dictionary<string, RuleIndex> PseudoIndex = new(StringComparer.Ordinal);
    public bool Quirks;

    private InvalidationMap? _invalidation;

    /// <summary>What a change of a class, id, attribute or state can make match differently. Built on the first restyle that asks.</summary>
    public InvalidationMap Invalidation
    {
        get
        {
            lock (this)
            {
                return _invalidation ??= new InvalidationMap(this);
            }
        }
    }

    // For a database whose rules are the earlier one's: the map lists the same selectors.
    public void ShareInvalidation(RuleDatabase earlier) => _invalidation = earlier.Invalidation.For(this);

    private InvalidationPart? _ownInvalidation;

    /// <summary>What this database's rules list in an invalidation map, for one whose rules are not in segments (the user-agent sheets').</summary>
    public InvalidationPart OwnInvalidation => LazyInitializer.EnsureInitialized(ref _ownInvalidation, () => new InvalidationPart(Rules, Quirks))!;

    private Invalidation? _hasSlotted;

    // Read from the parsed selector: asking for its text would write out every selector of every sheet. The parser bounds the nesting.
    // Kept on the list, which outlives the databases made of it: a page that changes a sheet asks every rule again.
    private static bool NamesHasSlotted(SelectorList list) => list.NamesHasSlotted ??= FindHasSlotted(list);

    private static bool FindHasSlotted(SelectorList list)
    {
        foreach (ComplexSelector s in list.Items)
        {
            foreach (Compound k in s.Compounds)
            {
                foreach (Simple part in k.Parts)
                {
                    if ((part.Kind == SimpleKind.PseudoClass && part.Pseudo == PseudoKind.HasSlotted) || (part.Sub is { } sub && NamesHasSlotted(sub)))
                    {
                        return true;
                    }
                }
            }
        }

        return false;
    }

    /// <summary>
    /// The element selectors that name <c>:has-slotted</c>, which a change of slot assignment can make match differently anywhere. Found on
    /// the first restyle that asks, so later ones do not read every rule's selector again.
    /// </summary>
    public Invalidation HasSlotted
    {
        get
        {
            lock (this)
            {
                if (_hasSlotted is null)
                {
                    var found = new Invalidation(Reach.Everything, Quirks);
                    foreach (StyleRule r in Rules)
                    {
                        if (r.Selectors is null || !NamesHasSlotted(r.Selectors))
                        {
                            continue;
                        }

                        for (int i = 0; i < r.Selectors.Count; i++)
                        {
                            if (!r.Selectors.HasPseudoElement(i))
                            {
                                found.Selectors.Add(new RuleSel(r, i, r.Selectors.GetSpecificity(i)));
                            }
                        }
                    }

                    _hasSlotted = found;
                }

                return _hasSlotted;
            }
        }
    }
}

/// <summary>Gathers and flattens the style sources of a document (CSS Cascade 5 §2, §6; CSS Nesting 1; HTML 4.2.6 and 4.6.7).</summary>
internal sealed partial class RuleGatherer
{
    private const int MaxDiagnostics = 256;

    private readonly Document _doc;
    private readonly StyleContext _ctx;
    private readonly StyleSourceOptions _opts;
    private readonly CancellationToken _ct;
    private readonly RuleDatabase _db = new();
    private readonly CssParseOptions _parse;
    private readonly Dictionary<string, Stylesheet> _fetched = new(StringComparer.Ordinal);
    private readonly Stack<List<CssNode>> _spareRuns = new();
    private readonly SupportsOptions _supports;
    private string? _baseUrl;

    // HTML, the base element: a link is fetched when it is inserted, so one ahead of the first base resolves against the document's address.
    private HashSet<int>? _linksAheadOfBase;
    private int _sheetCount;
    private long _importedLength;
    private bool _importsExhausted;

    // A rule costs a hundred times the memory of its text, so what imports apply is held to a quarter of what one sheet may hold.
    private long ImportedLengthLimit => _opts.MaxImportedLength ?? _parse.MaxInputLength / 4;
    private long _order;

    // The room left between the rules of a segment, for rules put into the sheet later.
    private const int OrderStep = 256;

    private int StepOfOrder => _opts.MaxRules <= int.MaxValue / OrderStep / 2 ? OrderStep : 1;

    // After this many rule changes of one sheet it is flattened again, which lets go of its earlier versions.
    private const int MaxSheetVersions = 32;
    private int _ruleCount;
    private bool _limitReported;
    private const int CssPerNested = 4;
    private long _nestedLength;
    private long _cssLength;
    private bool _nestedLimitReported;

    // The tree whose sheets are being gathered: the shadow root's arena index (-1 for the document), its rank in shadow-including tree order,
    // and the layer node that holds its layers, so each tree has its own layer names (CSS Cascade 5 §6.1: layers are per tree context).
    private int _scopeRoot = -1;
    private int _scopeTree = -1;
    private int _scopeLayer = -1;
    private bool _constructed;
    private readonly Dictionary<int, int> _scopeLayers = [];

    public RuleGatherer(Document doc, StyleContext ctx, StyleSourceOptions opts, CancellationToken ct)
    {
        // The rules keep their owner elements, which are read after a page has given this version up.
        if (doc.Recycled)
        {
            doc.KeepsOwners = true;
        }

        _doc = doc;
        _ctx = ctx;
        _opts = opts;
        _ct = ct;
        _parse = opts.ParseOptions ?? CssParseOptions.Default;
        _supports = new SupportsOptions { SelectorSupported = SelectorSupported, PrefixDeclared = prefix => _supportsSelectors?.Namespaces?.ContainsKey(prefix) == true, AllowBareDeclaration = false, Quirks = doc.Mode == QuirksMode.Quirks };
    }

    // The namespaces of the sheet whose condition is being read.
    private SelectorParseOptions? _supportsSelectors;

    // selector() in @supports (CSS Conditional 4 §2.3; CSS Nesting 1 §3): "&" is valid; a leading combinator is not.
    private bool SelectorSupported(string text)
    {
        var sb = new StringBuilder();
        AppendReplacingAmpersand(sb, text, ":scope", MaxNestedText);
        string t = sb.ToString();
        return SelectorList.IsValidComplexSelector(t, _supportsSelectors);
    }

    private sealed class SheetCtx
    {
        public StyleOrigin Origin;
        public Stylesheet Sheet = null!;
        public Node Owner;
        public string? Url;
        public int Depth;
        public SheetCtx? Parent;
        public SelectorParseOptions? Selectors;

        /// <summary>A constructed sheet: it cannot import other sheets.</summary>
        public bool Constructed;
    }

    private enum FrameKind : byte
    {
        Sheet,
        Group,
        Body,
    }

    private sealed class Frame
    {
        public FrameKind Kind;
        public CssNodeList.Enumerator Children;
        public SheetCtx Sheet = null!;
        public int Layer;

        /// <summary>The enclosing style rule's selector (canonical text) while inside a style rule, else null.</summary>
        public string? ParentText => ParentSource ?? ParentList?.ToString();

        /// <summary>The selector text of the enclosing rule where <see cref="ParentList"/> says more than was written (inside <c>@scope</c>).</summary>
        public string? ParentSource;

        /// <summary>The innermost enclosing <c>@scope</c> rule.</summary>
        public ScopeBlock? Scope;

        /// <summary>Directly in an <c>@scope</c> rule or a group rule of one: rules here are not nested in a style rule.</summary>
        public bool ScopeBody;

        public bool InStyleRule => ParentList is not null && !ScopeBody;
        public SelectorList? ParentList;
        public CssNode ParentRule;
        public List<CssNode>? Run;

        /// <summary>A style rule's body before its first declarations: that run is the rule itself and names no selector anew.</summary>
        public bool OwnRun;
        public bool SawNonImport;

        /// <summary>The condition of the innermost enclosing <c>@container</c> rule.</summary>
        public ContainerCondition? Container;

        // A gather opens a frame for every style rule, so a finished one is used again.
        public void Clear()
        {
            Kind = default;
            Children = default;
            Sheet = null!;
            Layer = 0;
            ParentList = null;
            ParentRule = default;
            Run = null;
            OwnRun = false;
            SawNonImport = false;
            Container = null;
            ParentSource = null;
            Scope = null;
            ScopeBody = false;
        }
    }

    private readonly Stack<Frame> _spareFrames = new();

    private Frame TakeFrame() => _spareFrames.TryPop(out Frame? spare) ? spare : new Frame();

    private readonly Dictionary<int, int> _carriedIds = [];
    private RuleDatabase? _before;

    /// <summary>
    /// Makes this gather follow an earlier one of the same document: a shadow tree that is still there keeps its number, and a
    /// sheet with the same content as then is not parsed again, nor are its selectors. <paramref name="rootOfTree"/> gives, by tree number, the index in this
    /// document of that tree's root (-1 for a tree that is gone); null when they are where the earlier database has them.
    /// </summary>
    public RuleGatherer Follow(RuleDatabase earlier, int[]? rootOfTree)
    {
        if (earlier.ParseLimits == ParseLimits)
        {
            _before = earlier;
        }

        // A frame that took new trees in without a gather has keys beyond the earlier database's.
        bool byKey = rootOfTree is not null && earlier.TreeRoots.Count > 0;
        _db.NextTreeId = Math.Max(earlier.NextTreeId, byKey ? rootOfTree!.Length : 0);
        for (int id = earlier.NextTreeId; byKey && id < rootOfTree!.Length; id++)
        {
            if (rootOfTree[id] >= 0)
            {
                _carriedIds[rootOfTree[id]] = id;
            }
        }

        foreach ((int id, int root) in earlier.TreeRoots)
        {
            int now = rootOfTree is null ? root : id < rootOfTree.Length ? rootOfTree[id] : -1;
            if (now >= 0)
            {
                _carriedIds[now] = id;
            }
        }

        return this;
    }

    private (int, int, int) ParseLimits => (_parse.MaxInputLength, _parse.MaxTokens, _parse.MaxNestingDepth);

    public RuleDatabase Build()
    {
        
        _db.Quirks = _doc.Mode == QuirksMode.Quirks;
        _db.ParseLimits = ParseLimits;
        _db.GatheredMedia = _ctx.Media;
        _db.UserAgentMedia = (_ctx.Media.Scripting != "none", _ctx.Media.ForcedColors);
        _baseUrl = ResolveBase();
        _db.GatheredWith = new GatherOptions(_opts.DeclarationValidator, _opts.MaxRules, _opts.MaxSheets, _opts.MaxLayers, _opts.MaxImportDepth, _opts.IncludeUserAgentSheet, _opts.MaxNestedSelectorLength, _opts.MaxImportedLength);
        var frames = new Stack<Frame>();

        // The renderer's own sheets, ahead of any of the host's, which are shared with the user-agent sheets.
        int owned = 0;
        while (_opts is { IncludeUserAgentSheet: true, UserSheets: { } leading } && owned < leading.Count && owned < SharedUserAgentRules.MaxEngineSheets && leading[owned].EngineOwned)
        {
            owned++;
        }

        if (owned > 0 && SharedUserAgentRules.With(_db.Quirks, _doc.IsXmlContent, _ctx.Media, _opts.DeclarationValidator, _opts.UserSheets!, owned) is { } engine
            && engine.Rules.Count <= _opts.MaxRules && engine.Sheets.Count <= _opts.MaxSheets && engine.KeyframeEntries.Count <= _opts.MaxRules)
        {
            UseShared(engine);
            PrepareReuse();
        }
        else if (_opts.IncludeUserAgentSheet)
        {
            owned = 0;
            // The user-agent sheets have two media-dependent rules. The shared rules are kept for each answer to (scripting); they were
            // gathered without forced colors (which changes links), so a context with forced colors on gathers its own.
            if (!_ctx.Media.ForcedColors && SharedUserAgentRules.For(_db.Quirks, _ctx.Media.Scripting != "none", _doc.IsXmlContent) is { } shared && shared.Rules.Count <= _opts.MaxRules && shared.Sheets.Count <= _opts.MaxSheets && shared.KeyframeEntries.Count <= _opts.MaxRules)
            {
                UseShared(shared);
                PrepareReuse();
            }
            else
            {
                PrepareReuse();
                RunUserAgent(frames);
            }
        }
        else
        {
            owned = 0;
            PrepareReuse();
        }

        if (_opts.UserSheets is { } user)
        {
            for (int i = owned; i < user.Count; i++)
            {
                Run(frames, user[i], StyleOrigin.User, default, user[i].Location, null);
            }
        }

        if (!_doc.DocumentElement.IsNull)
        {
            GatherAuthor(frames);
        }

        if (_taking is not null)
        {
            if (_taken == _taking.Count)
            {
                _db.Rules = _taking;
            }
            else
            {
                CopyTaken();
            }
        }

        _db.Layers.Rank();
        _db.Frame = _db.TreeRoots.Count > 0 ? TreeFrame.Of(_db.TreeRoots) : null;
        _db.BuildKeyframeWinners();
        _db.BuildFunctionWinners();
        _db.BuildCounterStyleWinners();
        _db.BuildPropertyWinners();
        BuildOrder();
        BuildIndexes();
        foreach (GatherSegment s in _db.Segments)
        {
            // A rule taken over moves to this gather's layer tree, which numbers its layers as before, so that the earlier tree can be collected.
            // A sheet that names no layer and is in none says nothing a tree is asked for (every tree has the same roots), and is not
            // walked: a restyle would otherwise write to every rule of the page. Its rules hold at most one older tree per sheet.
            if (s.Layers.Count == 0 && s.Key.Layer == LayerTree.RootOf(s.Key.Origin))
            {
                continue;
            }

            foreach (StyleRule r in s.Rules)
            {
                r.Layers = _db.Layers;
            }
        }

        return _db;
    }

    // Set to build the shared rules of XML documents, which parse no document of that kind.
    internal bool XmlUserAgent { get; init; }

    private void RunUserAgent(Stack<Frame> frames)
    {
        Run(frames, UserAgentSheets.Standard, StyleOrigin.UserAgent, default, null, null);
        Run(frames, UserAgentSheets.MathMl, StyleOrigin.UserAgent, default, null, null);
        if (!XmlUserAgent && !_doc.IsXmlContent)
        {
            Run(frames, UserAgentSheets.HtmlDocumentsOnly, StyleOrigin.UserAgent, default, null, null);
        }

        if (_db.Quirks)
        {
            Run(frames, UserAgentSheets.Quirks, StyleOrigin.UserAgent, default, null, null);
        }
    }

    // The user-agent rules are the same for every document of a compatibility mode and answer to (scripting), so they are flattened and
    // indexed once for each and each document starts from that.
    private void UseShared(RuleDatabase shared)
    {
        _db.Shared = shared;
        _db.Rules.AddRange(shared.Rules);
        _db.Sheets.AddRange(shared.Sheets);
        _db.Diagnostics.AddRange(shared.Diagnostics);
        _db.KeyframeEntries.AddRange(shared.KeyframeEntries);
        _sheetCount = shared.Sheets.Count;
        _order = shared.OrderCount;
        _db.NextRuleId = shared.Rules.Count;
        // A change of the media features that one of these answers differently takes other shared rules.
        foreach ((MediaQueryList query, bool answer) in shared.MediaAnswers)
        {
            _db.MediaAnswers[query] = answer;
        }
    }

    /// <summary>Flattens and indexes just the user-agent sheets, and a renderer's own after them (see <see cref="SharedUserAgentRules"/>).</summary>
    internal RuleDatabase BuildUserAgentOnly(IReadOnlyList<Stylesheet>? engineSheets = null, int count = 0)
    {
        _userAgentOnly = true;
        _db.Quirks = _doc.Mode == QuirksMode.Quirks;
        _db.UserAgentMedia = (_ctx.Media.Scripting != "none", _ctx.Media.ForcedColors);
        var frames = new Stack<Frame>();
        RunUserAgent(frames);
        for (int i = 0; i < count; i++)
        {
            Stylesheet s = engineSheets![i];
            Run(frames, s, StyleOrigin.User, default, s.Location, null);
        }

        _db.Layers.Rank();
        _db.BuildKeyframeWinners();
        _db.BuildFunctionWinners();
        BuildIndexes();
        _db.OrderCount = (int)_order;
        _db.Summary = StyleEngine.Summarize(_db.Rules, 0, new StyleEngine.RuleSummary());
        return _db;
    }

    private string? ResolveBase()
    {
        string? documentUrl = _opts.DocumentAddress ?? _opts.BaseUrl;
        _linksAheadOfBase = null;
        List<int>? links = null;
        // Every gather looks for these few elements in the whole document, so the walk reads name atoms and nothing else.
        Arena a = _doc.Arena;
        int root = _doc.Root.Index;
        for (int i = Node.NextPreorder(a, root, root); i >= 0; i = Node.NextPreorder(a, i, root))
        {
            if (_opts.DocumentAddress is not null && a.Kind[i] == (byte)NodeKind.Element && new Node(_doc, i) is var l && l.Namespace == ElementNamespace.Html && l.LocalName == "link")
            {
                (links ??= []).Add(i);
            }

            if (a.Kind[i] == (byte)NodeKind.Element && a.Name[i] == N.Base && new Node(_doc, i) is var e && e.Namespace == ElementNamespace.Html && e.GetAttribute("href") is { } href)
            {
                _linksAheadOfBase = links is null ? null : [.. links];
                return ResolveUrl(documentUrl, href) ?? documentUrl;
            }
        }

        return documentUrl;
    }

    private bool Applies(MediaQueryList query)
    {
        _segment?.Queries.Add(query);
        if (!_db.MediaAnswers.TryGetValue(query, out bool answer))
        {
            _db.MediaAnswers[query] = answer = query.Matches(_ctx.Media);
        }

        return answer;
    }

    private MediaQueryList Query(string text)
    {
        if (!_db.ParsedQueries.TryGetValue(text, out MediaQueryList? query))
        {
            if (_before is null || !_before.ParsedQueries.TryGetValue(text, out query))
            {
                query = MediaQueryList.Parse(text);
            }

            _db.ParsedQueries[text] = query;
        }

        return query;
    }

    // While the segments taken over are the earlier gather's from its first on, their rules are that list's first ones and are not
    // copied: a gather that finds every sheet where it was keeps the list.
    private List<StyleRule>? _taking;
    private int _taken;

    private int RulesSoFar => _taking is null ? _db.Rules.Count : _taken;

    private void Take(StyleRule[] rules)
    {
        if (_taking is not null)
        {
            // A rule is in one segment, so the first tells whether the segment is next.
            if (rules.Length == 0 || (_taken + rules.Length <= _taking.Count && ReferenceEquals(_taking[_taken], rules[0])))
            {
                _taken += rules.Length;
                return;
            }

            CopyTaken();
        }

        _db.Rules.AddRange(rules);
    }

    private void CopyTaken()
    {
        if (_taking is { } from)
        {
            // Room for the few rules a change of one sheet adds.
            _db.Rules = new List<StyleRule>(Math.Max(from.Count, _taken) + (from.Count >> 4) + 4);
            _db.Rules.AddRange(CollectionsMarshal.AsSpan(from)[.._taken]);
            _taking = null;
        }
    }

    // The address of a sheet to ask the host for; null also for one with dangling markup, which is asked of it as written.
    private static string? ResolveSheetUrl(string? baseUrl, string href) =>
        OneRender.ResourceAddress.IsDangling(href, baseUrl) ? null : ResolveUrl(baseUrl, href);

    private static string? ResolveUrl(string? baseUrl, string href)
    {
        href = href.Trim();
        if (href.Length == 0)
        {
            return null;
        }

        try
        {
            Uri? result;
            if (baseUrl is not null && Uri.TryCreate(baseUrl, UriKind.Absolute, out Uri? b))
            {
                if (!Uri.TryCreate(b, href, out result))
                {
                    return null;
                }
            }
            else if (!Uri.TryCreate(href, UriKind.Absolute, out result))
            {
                return null;
            }

            return result.GetComponents(UriComponents.AbsoluteUri & ~UriComponents.Fragment, UriFormat.UriEscaped);
        }
        catch (UriFormatException)
        {
            return null;
        }
    }

    private void Report(StyleDiagnosticKind kind, string message, string? url = null)
    {
        NotReusable(kind == StyleDiagnosticKind.LimitExceeded);
        if (_segment is { } segment && segment.Diagnostics.Count < MaxDiagnostics)
        {
            segment.Diagnostics.Add(new StyleDiagnostic(kind, message, url));
        }
        // A limit that was reached is kept past the cap too: it says that part of the input was left out, and it happens once.
        if (_db.Diagnostics.Count < MaxDiagnostics || kind == StyleDiagnosticKind.LimitExceeded)
        {
            _db.Diagnostics.Add(new StyleDiagnostic(kind, message, url));
        }
    }

    // The limit is on distinct sheets: the same one applied again, by another element or shadow root, adds nothing to it.
    private readonly HashSet<(Stylesheet, string?)> _counted = [];
    private readonly HashSet<string> _countedUrls = new(StringComparer.Ordinal);

    private bool Admit(Stylesheet sheet, string? url)
    {
        if (_counted.Contains((sheet, url)))
        {
            return true;
        }

        if (!CheckSheetLimit())
        {
            return false;
        }

        _counted.Add((sheet, url));
        _sheetCount++;
        if (url is not null)
        {
            _countedUrls.Add(url);
        }

        return true;
    }

    // What one source sheet has imported so far.
    private int _sourceImports;

    private bool CheckImportLimit()
    {
        if (!_limitReported)
        {
            _limitReported = true;
            Report(StyleDiagnosticKind.LimitExceeded, "The number of style sheets exceeds the limit; the rest are ignored.");
        }

        NotReusable();
        return false;
    }

    private bool CheckSheetLimit()
    {
        if (_sheetCount >= _opts.MaxSheets)
        {
            if (!_limitReported)
            {
                _limitReported = true;
                Report(StyleDiagnosticKind.LimitExceeded, "The number of style sheets exceeds the limit; the rest are ignored.");
            }

            NotReusable();

            return false;
        }

        return true;
    }

    // ---- author sources: style and link elements in tree order ----

    private void GatherAuthor(Stack<Frame> frames)
    {
        if (!_doc.Shadow.HasRoots)
        {
            GatherInstructions(frames);
            Arena arena = _doc.Arena;
            int root = _doc.Root.Index;
            int walked = 0;
            for (int i = Node.NextPreorder(arena, root, root); i >= 0; i = Node.NextPreorder(arena, i, root))
            {
                if ((++walked & 1023) == 0)
                {
                    _ct.ThrowIfCancellationRequested();
                }

                if (arena.Kind[i] == (byte)NodeKind.Element && arena.Name[i] is N.Style or N.Link)
                {
                    GatherSource(frames, new Node(_doc, i));
                }
            }

            GatherAdopted(frames);
            return;
        }

        // Style sources in shadow-including tree order (DOM 4.2.2.x, CSS Scoping 1 §3): a host's shadow tree comes before the host's children. Each tree's
        // sheets get their own rank; adopted sheets follow the tree's own sheets (CSSOM: adoptedStyleSheets come last).
        // They are all found before any is flattened, so that trees with equal sheets can share their rules.
        Arena a = _doc.Arena;
        var work = new Stack<(int Root, int Cur)>();
        int docRoot = _doc.Root.Index;
        work.Push((docRoot, docRoot));
        int nextRank = 0;
        int steps = 0;
        _found = [];
        GatherInstructions(frames);
        while (work.Count > 0)
        {
            (int root, int cur) = work.Pop();
            int i = Node.NextPreorder(a, cur, root);
            if (i < 0)
            {
                _scopeRoot = root == docRoot ? -1 : root;
                GatherAdopted(frames);
                continue;
            }

            work.Push((root, i));
            if ((++steps & 1023) == 0)
            {
                _ct.ThrowIfCancellationRequested();
            }

            if (a.Kind[i] != (byte)NodeKind.Element)
            {
                continue;
            }

            _scopeRoot = root == docRoot ? -1 : root;
            if (a.Name[i] is N.Style or N.Link)
            {
                GatherSource(frames, new Node(_doc, i));
            }
            int shadow = a.Aux[i];
            if (shadow >= 0 && a.Kind[shadow] == (byte)NodeKind.ShadowRoot)
            {
                int id = _carriedIds.TryGetValue(shadow, out int kept) ? kept : _db.NextTreeId++;
                _db.ContextRanks[id] = ++nextRank;
                _db.TreeOfRank[nextRank] = id;
                _db.TreeIds[shadow] = id;
                _db.TreeRoots[id] = shadow;
                _db.HasScopedRules = true;
                int hostTree = Node.RootIndex(a, i);
                _db.OuterScopes[id] = a.Kind[hostTree] == (byte)NodeKind.ShadowRoot ? _db.TreeIds[hostTree] : -1;
                work.Push((shadow, shadow));
            }
        }

        List<FoundSheet> found = _found;
        _found = null;
        FlattenByScope(frames, found);
        EnterTree(docRoot, docRoot);
    }

    // A sheet a tree applies, before it is flattened; the root is -1 for the document tree.
    private readonly record struct FoundSheet(int Root, Stylesheet Sheet, Node Owner, string? Url, bool Constructed);

    private List<FoundSheet>? _found;

    // Takes a sheet of the current tree: flattened at once in a document without shadow trees.
    private void Source(Stack<Frame> frames, Stylesheet sheet, Node owner, string? url)
    {
        if (_found is { } found)
        {
            found.Add(new FoundSheet(_scopeRoot, sheet, owner, url, _constructed));
        }
        else
        {
            Run(frames, sheet, StyleOrigin.Author, owner, url, null);
        }
    }

    private void FlattenByScope(Stack<Frame> frames, List<FoundSheet> found)
    {
        var byRoot = new Dictionary<int, List<int>>();
        for (int i = 0; i < found.Count; i++)
        {
            if (found[i].Root >= 0)
            {
                if (!byRoot.TryGetValue(found[i].Root, out List<int>? list))
                {
                    byRoot[found[i].Root] = list = [];
                }

                list.Add(i);
            }
        }

        // The sets of sheets in the order their first trees are met.
        var groups = new Dictionary<TreeSheets, List<int>>();
        var ordered = new List<(TreeSheets Sheets, List<int> Roots)>();
        foreach ((int id, int root) in _db.TreeRoots)
        {
            if (!byRoot.TryGetValue(root, out List<int>? at))
            {
                _db.ScopeOfTree[id] = 0;
                continue;
            }

            // An implicit @scope is rooted by its own tree's owner node, so such a tree shares its rules with no other.
            var key = new TreeSheets([.. at.ConvertAll(i => (found[i].Sheet, found[i].Url, found[i].Constructed))],
                at.Exists(i => found[i].Sheet.MayScopeByOwner) ? _db.TreeIds[root] : 0);
            if (!groups.TryGetValue(key, out List<int>? roots))
            {
                groups[key] = roots = [];
                ordered.Add((key, roots));
            }

            roots.Add(root);
        }

        // Sheets that trees with different lists apply stand on their own where they can, under the scope the list of just that sheet has.
        (List<(Stylesheet Sheet, string? Url, bool Constructed)> apart, Dictionary<TreeSheets, int[]> borrowing) = SheetsApart(ordered);
        var alone = new List<TreeSheets>(apart.Count);
        foreach ((Stylesheet Sheet, string? Url, bool Constructed) sheet in apart)
        {
            alone.Add(new TreeSheets([sheet], 0));
        }

        // Sheets that were in use keep their scope, so that their rules are taken over. A set that is new keeps the scope its first tree had,
        // if no other set holds it: an edit of a sheet then changes the rules of a scope, and no tree moves.
        var taken = new HashSet<int>();
        foreach (TreeSheets sheets in ordered.Select(o => o.Sheets).Concat(alone))
        {
            if (_before is not null && !_db.ScopesBySheets.ContainsKey(sheets) && _before.ScopesBySheets.TryGetValue(sheets, out int scope) && taken.Add(scope))
            {
                _db.ScopesBySheets[sheets] = scope;
            }
        }

        foreach ((TreeSheets sheets, List<int> roots) in ordered)
        {
            int first = _db.TreeIds[roots[0]];
            if (!_db.ScopesBySheets.TryGetValue(sheets, out int scope))
            {
                scope = _before is not null && _before.TreeRoots.ContainsKey(first) && _before.ScopeOf(first) is > 0 and int had ? had : first;
                if (!taken.Add(scope))
                {
                    scope = !taken.Contains(first) ? first : _db.NextTreeId++;
                    taken.Add(scope);
                }

                _db.ScopesBySheets[sheets] = scope;
            }

            foreach (int root in roots)
            {
                int id = _db.TreeIds[root];
                if (id != scope)
                {
                    _db.ScopeOfTree[id] = scope;
                }
            }
        }

        // The scope of each sheet on its own: when its text was edited, the one that stood at its place in the first tree that reads it.
        var scopeApart = new int[apart.Count];
        for (int rank = 0; rank < apart.Count; rank++)
        {
            if (!_db.ScopesBySheets.TryGetValue(alone[rank], out int scope))
            {
                scope = HadApart(ordered, borrowing, rank);
                if (scope <= 0 || !taken.Add(scope))
                {
                    scope = _db.NextTreeId++;
                    taken.Add(scope);
                }

                _db.ScopesBySheets[alone[rank]] = scope;
            }

            scopeApart[rank] = scope;
        }

        // The position in the found sheets whose flattening stands for each position.
        int[] same = new int[found.Count];
        for (int i = 0; i < same.Length; i++)
        {
            same[i] = i;
        }

        // A list that reads sheets on their own has its other sheets between them: those after the sheet of rank r, before that of rank
        // r + 1, are flattened in that place (place -1 is before the first), so that every list keeps its order.
        var between = new List<int>[apart.Count + 1];
        var standing = new int[apart.Count];
        Array.Fill(standing, -1);
        var rooted = new bool[found.Count];
        foreach ((TreeSheets sheets, List<int> roots) in ordered)
        {
            List<int> at = byRoot[roots[0]];
            if (borrowing.TryGetValue(sheets, out int[]? ranks))
            {
                int scope = _db.ScopesBySheets[sheets];
                if (at.Count > 1)
                {
                    var layout = new int[at.Count];
                    for (int k = 0; k < at.Count; k++)
                    {
                        if (ranks[k] >= 0)
                        {
                            layout[k] = scopeApart[ranks[k]];
                            _db.SharedScopes.Add(layout[k]);
                        }
                    }

                    _db.Borrowed[scope] = layout;
                }

                int place = -1;
                for (int k = 0; k < at.Count; k++)
                {
                    rooted[at[k]] = true;
                    if (ranks[k] < 0)
                    {
                        (between[place + 1] ??= []).Add(at[k]);
                        continue;
                    }

                    place = ranks[k];
                    if (standing[place] < 0)
                    {
                        standing[place] = at[k];
                    }
                }
            }

            foreach (int root in roots)
            {
                List<int> own = byRoot[root];
                for (int k = 0; k < own.Count; k++)
                {
                    same[own[k]] = ranks is not null && ranks[k] >= 0 ? standing[ranks[k]] : at[k];
                }
            }
        }

        int before = _db.Sheets.Count;
        var ranges = new (int From, int To)[found.Count];
        void Flatten(int i, int scope)
        {
            FoundSheet f = found[i];
            if (scope < 0)
            {
                EnterTree(f.Root, -1);
            }
            else
            {
                // No layer of the tree: none of these sheets declares one, and rules of two scopes have to rank alike.
                (_scopeRoot, _scopeTree, _scopeLayer) = (f.Root, scope, -1);
            }

            int from = _db.Sheets.Count;
            _constructed = f.Constructed;
            Run(frames, f.Sheet, StyleOrigin.Author, f.Owner, f.Url, null);
            _constructed = false;
            ranges[i] = (from, _db.Sheets.Count);
        }

        for (int i = 0; i < found.Count; i++)
        {
            if (same[i] == i && !rooted[i])
            {
                Flatten(i, -1);
            }
        }

        for (int place = -1; place < apart.Count; place++)
        {
            if (place >= 0)
            {
                Flatten(standing[place], scopeApart[place]);
            }

            foreach (int i in between[place + 1] ?? [])
            {
                Flatten(i, _db.ScopeOf(_db.TreeIds[found[i].Root]));
            }
        }

        // Every tree lists its sheets, whoever's rules it reads.
        var listed = new List<StyleSheetInfo>(_db.Sheets.Count - before);
        for (int i = 0; i < found.Count; i++)
        {
            (int from, int to) = ranges[same[i]];
            for (int k = from; k < to; k++)
            {
                StyleSheetInfo info = _db.Sheets[k];
                listed.Add(same[i] == i ? info : new StyleSheetInfo(info.Sheet, info.Origin, found[i].Owner, info.Url, info.IsImport));
            }
        }

        _db.Sheets.RemoveRange(before, _db.Sheets.Count - before);
        _db.Sheets.AddRange(listed);
    }

    // The sheets that two or more lists apply and that can stand on their own, in an order every list that reads them agrees with, and for
    // each of those lists the rank of each of its sheets in that order, or -1. A list with layers, or one that orders two of the sheets
    // the other way round, keeps all its sheets to itself.
    private static (List<(Stylesheet, string?, bool)> Apart, Dictionary<TreeSheets, int[]> Borrowing) SheetsApart(
        List<(TreeSheets Sheets, List<int> Roots)> ordered)
    {
        var apart = new List<(Stylesheet, string?, bool)>();
        var borrowing = new Dictionary<TreeSheets, int[]>();
        var lists = new List<TreeSheets>();
        var users = new Dictionary<(Stylesheet, string?, bool), int>();
        var seen = new HashSet<(Stylesheet, string?, bool)>();
        var met = new List<(Stylesheet, string?, bool)>();
        if (ordered.Count < 2)
        {
            return (apart, borrowing);
        }

        foreach ((TreeSheets sheets, _) in ordered)
        {
            seen.Clear();
            bool composes = true;
            foreach ((Stylesheet Sheet, string? Url, bool Constructed) s in sheets.Sheets)
            {
                composes &= seen.Add(s) && !s.Sheet.MayLayer;
            }

            if (!composes)
            {
                continue;
            }

            lists.Add(sheets);
            foreach ((Stylesheet Sheet, string? Url, bool Constructed) s in sheets.Sheets)
            {
                int n = users.GetValueOrDefault(s);
                if (n == 0)
                {
                    met.Add(s);
                }

                users[s] = n + 1;
            }
        }

        met.RemoveAll(s => users[s] < 2 || !s.Item1.CanStandApart);
        if (met.Count == 0)
        {
            return (apart, borrowing);
        }

        // A topological order of "stands before in some list", the first met first; where lists disagree, the first met of what is left.
        var index = new Dictionary<(Stylesheet, string?, bool), int>(met.Count);
        for (int i = 0; i < met.Count; i++)
        {
            index[met[i]] = i;
        }

        var after = new List<int>?[met.Count];
        var waiting = new int[met.Count];
        foreach (TreeSheets sheets in lists)
        {
            int last = -1;
            foreach ((Stylesheet Sheet, string? Url, bool Constructed) s in sheets.Sheets)
            {
                if (index.TryGetValue(s, out int i))
                {
                    if (last >= 0)
                    {
                        (after[last] ??= []).Add(i);
                        waiting[i]++;
                    }

                    last = i;
                }
            }
        }

        var ready = new SortedSet<int>();
        for (int i = 0; i < met.Count; i++)
        {
            if (waiting[i] == 0)
            {
                ready.Add(i);
            }
        }

        var rankOf = new int[met.Count];
        Array.Fill(rankOf, -1);
        for (int rank = 0, left = 0; rank < met.Count; rank++)
        {
            while (ready.Count == 0)
            {
                if (rankOf[left] < 0 && waiting[left] > 0)
                {
                    waiting[left] = 0;
                    ready.Add(left);
                }

                left++;
            }

            int i = ready.Min;
            ready.Remove(i);
            rankOf[i] = rank;
            apart.Add(met[i]);
            foreach (int next in after[i] ?? [])
            {
                if (rankOf[next] < 0 && --waiting[next] == 0)
                {
                    ready.Add(next);
                }
            }
        }

        foreach (TreeSheets sheets in lists)
        {
            var ranks = new int[sheets.Sheets.Length];
            int last = -1;
            bool agrees = true;
            for (int k = 0; k < ranks.Length; k++)
            {
                ranks[k] = index.TryGetValue(sheets.Sheets[k], out int i) ? rankOf[i] : -1;
                if (ranks[k] >= 0)
                {
                    agrees &= ranks[k] > last;
                    last = ranks[k];
                }
            }

            if (agrees && last >= 0)
            {
                borrowing[sheets] = ranks;
            }
        }

        // A sheet whose every list disagrees has no one to stand for.
        var read = new bool[apart.Count];
        foreach (int[] ranks in borrowing.Values)
        {
            foreach (int r in ranks)
            {
                if (r >= 0)
                {
                    read[r] = true;
                }
            }
        }

        if (Array.IndexOf(read, false) >= 0)
        {
            var now = new int[apart.Count];
            int count = 0;
            for (int r = 0; r < now.Length; r++)
            {
                if (read[r])
                {
                    apart[count] = apart[r];
                    now[r] = count++;
                }
            }

            apart.RemoveRange(count, apart.Count - count);
            foreach (int[] ranks in borrowing.Values)
            {
                for (int k = 0; k < ranks.Length; k++)
                {
                    ranks[k] = ranks[k] < 0 ? -1 : now[ranks[k]];
                }
            }
        }

        return (apart, borrowing);
    }

    // The scope the sheet at this rank's place had, going by the earlier list of the first tree that reads it; 0 when there is none.
    private int HadApart(List<(TreeSheets Sheets, List<int> Roots)> ordered, Dictionary<TreeSheets, int[]> borrowing, int rank)
    {
        if (_before is null)
        {
            return 0;
        }

        foreach ((TreeSheets sheets, List<int> roots) in ordered)
        {
            if (borrowing.TryGetValue(sheets, out int[]? ranks) && Array.IndexOf(ranks, rank) is >= 0 and int at)
            {
                int tree = _db.TreeIds[roots[0]];
                return _before.TreeRoots.ContainsKey(tree) && _before.Borrowed.TryGetValue(_before.ScopeOf(tree), out int[]? had) && at < had.Length
                    ? had[at] : 0;
            }
        }

        return 0;
    }

    private void EnterTree(int root, int docRoot)
    {
        if (root == docRoot)
        {
            (_scopeRoot, _scopeTree, _scopeLayer) = (-1, -1, -1);
            return;
        }

        _scopeRoot = root;
        _scopeTree = _db.ScopeOf(_db.TreeIds[root]);
        if (!_scopeLayers.TryGetValue(_scopeTree, out int layer))
        {
            layer = _db.Layers.CreateTree(LayerTree.RootOf(StyleOrigin.Author), _scopeTree, _opts.MaxLayers);
            _scopeLayers[_scopeTree] = layer;
        }

        _scopeLayer = layer;
    }

    // Associating Style Sheets with XML documents: the xml-stylesheet instructions of the prolog come before every element, so their sheets lead
    // the document's. Only a sheet the host set on the instruction is used.
    private void GatherInstructions(Stack<Frame> frames)
    {
        if (_opts.ElementSheets is not { } sheets)
        {
            return;
        }

        for (Node n = _doc.Root.FirstChild; !n.IsNull && n.Kind != NodeKind.Element; n = n.NextSibling)
        {
            if (n.Kind != NodeKind.ProcessingInstruction || !sheets.TryGetValue(n, out ElementSheet? set) || set.Disabled || set.Resource is not { } resource)
            {
                continue;
            }

            string data = n.TextContent ?? string.Empty;
            string? type = PseudoAttributes.Get(data, "type");
            if ((type is { Length: > 0 } && !type.Equals("text/css", StringComparison.OrdinalIgnoreCase))
                || (PseudoAttributes.Get(data, "media") is { } media && !Applies(Query(media))))
            {
                continue;
            }

            string? url = PseudoAttributes.Get(data, "href") is { } href ? ResolveSheetUrl(_baseUrl, href) : null;
            try
            {
                Source(frames, ParseResource(resource, url, PseudoAttributes.Get(data, "charset")), n, url);
            }
            catch (CssLimitExceededException ex)
            {
                Report(StyleDiagnosticKind.LimitExceeded, "A style sheet exceeds a CSS parse limit: " + ex.Message, url);
            }
        }
    }

    private void GatherSource(Stack<Frame> frames, Node e)
    {
        if (e.Namespace == ElementNamespace.Html || e.Namespace == ElementNamespace.Svg)
        {
            string name = e.LocalName;
            if (name == "style")
            {
                GatherStyleElement(frames, e);
            }
            else if (name == "link" && e.Namespace == ElementNamespace.Html)
            {
                GatherLinkElement(frames, e);
            }
        }
    }

    // Constructed style sheets adopted by the tree being gathered (CSSOM "adoptedStyleSheets"): after the tree's own sheets, in the order given.
    private void GatherAdopted(Stack<Frame> frames)
    {
        IReadOnlyList<ConstructedStyleSheet>? sheets = null;
        if (_scopeRoot < 0)
        {
            sheets = _opts.DocumentAdoptedStyleSheets;
        }
        else if (_opts.ShadowAdoptedStyleSheets is { } map)
        {
            map.TryGetValue(new Node(_doc, _scopeRoot), out sheets);
        }

        if (sheets is null)
        {
            return;
        }

        foreach (ConstructedStyleSheet cs in sheets)
        {
            if (cs is null || cs.Disabled)
            {
                continue;
            }

            if (cs.Media is { Length: > 0 } media && !Applies(Query(media)))
            {
                continue;
            }

            Stylesheet sheet;
            try
            {
                sheet = cs.Parsed(_parse, _ct);
            }
            catch (CssLimitExceededException ex)
            {
                Report(StyleDiagnosticKind.LimitExceeded, "An adopted style sheet exceeds a CSS parse limit: " + ex.Message);
                continue;
            }

            _constructed = true;
            Source(frames, sheet, default, null);
            _constructed = false;
        }
    }

    private bool ElementApplies(Node e, bool isLink)
    {
        // HTML and SVG: only a link has a disabled attribute; on a style element it says nothing.
        if (isLink && e.HasAttribute("disabled"))
        {
            return false;
        }

        if (e.GetAttribute("type") is { } type && type.Length > 0 && !string.Equals(type, "text/css", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (e.GetAttribute("media") is { } media && !Applies(Query(media)))
        {
            return false;
        }

        return true;
    }

    private void GatherStyleElement(Stack<Frame> frames, Node e)
    {
        ElementSheet? set = null;
        _opts.ElementSheets?.TryGetValue(e, out set);
        if (set is { Disabled: true } || !ElementApplies(e, false))
        {
            return;
        }

        Stylesheet sheet;
        try
        {
            // A sheet the host set directly (CSSOM) stands in for the element's own text.
            sheet = set?.Resource is { } res
                ? ParseResource(res, null, null)
                : ParseText(e);
        }
        catch (CssLimitExceededException ex)
        {
            Report(StyleDiagnosticKind.LimitExceeded, "A style element exceeds a CSS parse limit: " + ex.Message);
            return;
        }

        Source(frames, sheet, e, null);
    }

    private void GatherLinkElement(Stack<Frame> frames, Node e)
    {
        string? rel = e.GetAttribute("rel");
        if (rel is null || !MaySupplySheet(rel) || !ElementApplies(e, true))
        {
            return;
        }

        string? href = e.GetAttribute("href");
        if (href is null || href.Trim().Length == 0)
        {
            return;
        }

        string? linkBase = _linksAheadOfBase?.Contains(e.Index) == true ? _opts.DocumentAddress : _baseUrl;
        ElementSheet? set = null;
        _opts.ElementSheets?.TryGetValue(e, out set);

        // An alternative sheet applies only when the host says which one it is, as when a user or script has chosen it.
        if (set is { Disabled: true } || (set?.Resource is null && !IsStyleSheetRel(rel)))
        {
            return;
        }

        if (set?.Resource is { } arrived)
        {
            // The host has the sheet for this link (it arrived, or was set through CSSOM): no resolver call, and a URL that cannot be
            // resolved only means relative references inside it have no base.
            string? ownUrl = ResolveSheetUrl(linkBase, href);
            try
            {
                Source(frames, ParseResource(arrived, ownUrl, e.GetAttribute("charset")), e, ownUrl);
            }
            catch (CssLimitExceededException ex)
            {
                Report(StyleDiagnosticKind.LimitExceeded, "A style sheet exceeds a CSS parse limit: " + ex.Message, ownUrl);
            }

            return;
        }

        string? url = ResolveSheetUrl(linkBase, href);
        if (url is null)
        {
            Report(StyleDiagnosticKind.MissingStylesheet, "The href \"" + href + "\" cannot be resolved to an absolute URL.");
            return;
        }

        // At the limit a sheet not fetched before is not fetched either.
        if (_sheetCount >= _opts.MaxSheets && !_countedUrls.Contains(url) && !CheckSheetLimit())
        {
            return;
        }

        Stylesheet? sheet = Fetch(url, e.GetAttribute("charset"));
        if (sheet is null)
        {
            return;
        }

        Source(frames, sheet, e, url);
    }

    // The rel values under which a link's style sheet is gathered from the document's own markup and resolver.
    internal static bool IsStyleSheetRel(ReadOnlySpan<char> rel) => HasToken(rel, "stylesheet") && !HasToken(rel, "alternate");

    // Whether a link can supply a sheet at all: an alternative one does when the host sets its sheet. Change classification and the order
    // of the trees ask this, so that a link which could never supply a sheet does not count as a style sheet change.
    internal static bool MaySupplySheet(ReadOnlySpan<char> rel) => HasToken(rel, "stylesheet");

    private static bool HasToken(ReadOnlySpan<char> list, string token)
    {
        int i = 0;
        while (i < list.Length)
        {
            while (i < list.Length && list[i] is ' ' or '\t' or '\n' or '\r' or '\f')
            {
                i++;
            }

            int s = i;
            while (i < list.Length && !(list[i] is ' ' or '\t' or '\n' or '\r' or '\f'))
            {
                i++;
            }

            if (i - s == token.Length && list[s..i].Equals(token, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    // The sheet of a style element is its child text content: its text children, not what elements a script put inside it hold (HTML,
    // "update a style block"). With one text child, which is nearly every one, the text is looked up where it lies: a gather that finds the
    // sheet parsed already copies nothing.
    private Stylesheet ParseText(Node style)
    {
        Node child = style.FirstChild;
        ReadOnlySpan<char> text = child.IsNull ? default
            : child.Kind == NodeKind.Text && child.NextSibling.IsNull ? child.Data
            : ChildText(style);
        if (_db.ParsedSheets.TryGet(text, _before?.ParsedSheets, out Stylesheet? sheet))
        {
            return sheet;
        }

        string copy = text.ToString();
        sheet = Stylesheet.Parse(copy, null, _parse, _ct);
        _db.ParsedSheets.Add(copy, sheet);
        return sheet;
    }

    private static string ChildText(Node element)
    {
        var text = new StringBuilder();
        for (Node child = element.FirstChild; !child.IsNull; child = child.NextSibling)
        {
            if (child.Kind == NodeKind.Text)
            {
                text.Append(child.Data);
            }
        }

        return text.ToString();
    }

    private Stylesheet ParseResource(StylesheetResource res, string? url, string? charsetHint)
    {
        // Parsed already: held to the same limits as a sheet parsed here, then taken as it is.
        if (res.Sheet is { } given)
        {
            (long length, long tokens) = given.Measure();
            if (length > _parse.MaxInputLength)
            {
                throw new CssLimitExceededException(CssLimit.InputLength, _parse.MaxInputLength);
            }

            if (tokens > _parse.MaxTokens)
            {
                throw new CssLimitExceededException(CssLimit.TokenCount, _parse.MaxTokens);
            }

            return given;
        }

        var key = new SheetResourceKey(res, url, charsetHint);
        if (_db.ParsedResources.TryGetValue(key, out (SheetResourceKey Key, Stylesheet Sheet) parsed) || (_before?.ParsedResources.TryGetValue(key, out parsed) ?? false))
        {
            _db.ParsedResources[parsed.Key] = parsed;
            return parsed.Sheet;
        }

        // Parsed from the copy that is kept, so a write to the caller's array cannot separate the key from the sheet.
        SheetResourceKey owned = key.Owned();
        Stylesheet sheet = owned.Text is not null
            ? Stylesheet.Parse(owned.Text, url, _parse, _ct)
            : Stylesheet.Parse(owned.Bytes!, WhatwgCssEncodingProvider.Instance, owned.Label, owned.Hint, url, _parse, _ct);
        _db.ParsedResources[owned] = (owned, sheet);
        return sheet;
    }

    private Stylesheet? Fetch(string url, string? charsetHint, bool quiet = false)
    {
        if (_fetched.TryGetValue(url, out Stylesheet? cached))
        {
            return cached;
        }

        StylesheetResource? res = _opts.Resolver?.Invoke(url);
        if (res is null)
        {
            if (quiet)
            {
                return null;
            }

            Report(StyleDiagnosticKind.MissingStylesheet, "No style sheet was supplied for " + url + ".", url);
            return null;
        }

        try
        {
            Stylesheet sheet = ParseResource(res, url, charsetHint);
            _fetched[url] = sheet;
            return sheet;
        }
        catch (CssLimitExceededException ex)
        {
            if (!quiet)
            {
                Report(StyleDiagnosticKind.LimitExceeded, "A style sheet exceeds a CSS parse limit: " + ex.Message, url);
            }

            return null;
        }
    }

    // ---- flattening ----

    private void Run(Stack<Frame> frames, Stylesheet sheet, StyleOrigin origin, Node owner, string? url, SheetCtx? parent)
    {
        int layer = origin == StyleOrigin.Author && _scopeLayer >= 0 ? _scopeLayer : LayerTree.RootOf(origin);
        if (parent is null)
        {
            _sourceImports = 0;
        }

        if (_userAgentOnly)
        {
            PushSheet(frames, sheet, origin, owner, url, parent, layer);
            Drain(frames);
            return;
        }

        if (!Admit(sheet, url))
        {
            return;
        }

        var key = new SegmentKey(sheet, origin, url, _baseUrl, _scopeTree, layer, _constructed);
        if (TryReuse(key, owner))
        {
            return;
        }

        int earlier = Predecessor(key);
        if (earlier >= 0 && TrySplice(frames, key, owner, earlier))
        {
            return;
        }

        _predecessor = earlier;
        int firstId = _db.NextRuleId;
        var segment = new GatherSegment { Key = key, Owner = owner, Slot = _db.NextSlot++, LayerPath = _db.Layers.PathOf(layer) };
        int rules = RulesSoFar, keyframes = _db.KeyframeEntries.Count, counters = _db.CounterStyleEntries.Count, sheets = _db.Sheets.Count;
        _segment = segment;
        _segmentStart = rules;
        _db.Layers.Log = segment.Layers;
        PushSheet(frames, sheet, origin, owner, url, parent, layer);
        Drain(frames);
        _db.Layers.Log = null;
        _segment = null;

        segment.Rules = new StyleRule[RulesSoFar - rules];
        if (segment.Rules.Length > 0)
        {
            _db.Rules.CopyTo(rules, segment.Rules, 0, segment.Rules.Length);
        }
        for (int i = keyframes; i < _db.KeyframeEntries.Count; i++)
        {
            segment.Keyframes.Add(_db.KeyframeEntries[i]);
        }

        for (int i = counters; i < _db.CounterStyleEntries.Count; i++)
        {
            segment.CounterStyles.Add(_db.CounterStyleEntries[i]);
        }

        for (int i = sheets; i < _db.Sheets.Count; i++)
        {
            segment.Sheets.Add((_db.Sheets[i].Sheet, _db.Sheets[i].Url, _db.Sheets[i].IsImport));
        }

        _predecessor = -1;

        // A segment flattened only to let go of an old document, and small beside the whole, is filed like a new one: its rules are
        // taken out of their buckets and added again, while a successor has every bucket searched for them.
        if (earlier >= 0 && IsStale(_before!.Segments[earlier]) && 8 * segment.Rules.Length < _before.Rules.Count)
        {
            _reusedFrom.Add(-1);
        }
        else if (earlier >= 0 && Pair(_before!.Segments[earlier], segment, firstId) is { } successor)
        {
            _successors.Add(_db.Segments.Count, successor);
            segment.DeriveInvalidation(successor, _db);
            _lastReused = earlier;
            _reusedFrom.Add(earlier);
        }
        else
        {
            _reusedFrom.Add(-1);
        }

        AddSegment(segment);
    }

    // Segments stand one after another in the cascade order, however their rules are numbered within them.
    private void AddSegment(GatherSegment segment)
    {
        _db.Segments.Add(segment);
        if (segment.Rules.Length == 0)
        {
            _orderBases.Add(_order);
            return;
        }

        int first = segment.Rules[0].Order, last = segment.Rules[^1].Order;
        _orderBases.Add(_order - first);
        _order += (long)last - first + StepOfOrder;
    }

    private int _cursor;
    private int _cursorOf = -1;

    // A few preludes that are not the next ones are the new rules, which are parsed; after more the table is made.
    private const int ParsedBeforeTable = 16;
    private int _missed;

    // A sheet with a rule or two inserted or removed has the other preludes in the order the earlier one had them, so most are found by
    // looking at the next rule there, without a table of every prelude by its text. Only where no rule is nested, so that a prelude
    // means the same wherever in the sheet it stands.
    private bool TryNextPrelude(Frame f, CssNode n, out ParsedPrelude parsed)
    {
        parsed = default;
        if (_predecessor < 0 || f.ParentText is not null)
        {
            return false;
        }

        GatherSegment earlier = _before!.Segments[_predecessor];
        if (earlier.NestedLength != 0)
        {
            return false;
        }

        if (_cursorOf != _predecessor)
        {
            (_cursorOf, _cursor, _missed, _oneNamespace) = (_predecessor, 0, 0, OneNamespaceKey(earlier));
        }

        ReadOnlySpan<char> prelude = n.Prelude.Trimmed().Raw;
        StyleRule[] rules = earlier.Rules;

        // Rules of sheets this one imports are the earlier segment's too, and are not flattened here again.
        while (_cursor < rules.Length && !string.Equals(rules[_cursor].Url, f.Sheet.Url, StringComparison.Ordinal))
        {
            _cursor++;
        }

        // The next one, or one of the two after it when rules were taken out.
        for (int i = _cursor; i < rules.Length && i <= _cursor + 2; i++)
        {
            StyleRule rule = rules[i];
            if (rule.CssScope is null && rule.RuleNode.Prelude.Trimmed().Raw.SequenceEqual(prelude) && SameNamespaces(rule.Sheet!, f.Sheet.Sheet))
            {
                _cursor = i + 1;
                parsed = new ParsedPrelude(rule.Selectors, null);
                return true;
            }
        }

        if (++_missed > ParsedBeforeTable)
        {
            return false;
        }

        // A rule without declarations, or one that was dropped, is not among the rules. Nothing says which of the segment's sheets
        // it stood in, so these are used only when the sheets all declare what this one does.
        bool alike = string.Equals(_oneNamespace, f.Sheet.Sheet.NamespaceKey, StringComparison.Ordinal);
        foreach ((CssNode node, ParsedPrelude unlisted) in earlier.Unlisted)
        {
            if (alike && node.Prelude.Trimmed().Raw.SequenceEqual(prelude))
            {
                parsed = unlisted;
                return true;
            }
        }

        parsed = ParsePrelude(f, n);
        _db.RulesParsed++;
        return true;

        static bool SameNamespaces(Stylesheet a, Stylesheet b) => string.Equals(a.NamespaceKey, b.NamespaceKey, StringComparison.Ordinal);
    }

    private string? _oneNamespace;

    // The namespaces every sheet of a segment declares, or null when a sheet and what it imports differ.
    private static string? OneNamespaceKey(GatherSegment segment)
    {
        string? key = null;
        foreach ((Stylesheet sheet, _, _) in segment.Sheets)
        {
            key ??= sheet.NamespaceKey;
            if (!string.Equals(key, sheet.NamespaceKey, StringComparison.Ordinal))
            {
                return null;
            }
        }

        return key;
    }

    // Read once for each earlier segment, however many new sheets ask.
    private EarlierPreludes? PreludesOfPredecessor()
    {
        if (_predecessor < 0)
        {
            return null;
        }

        _preludes ??= [];
        if (!_preludes.TryGetValue(_predecessor, out EarlierPreludes? preludes))
        {
            _preludes[_predecessor] = preludes = new EarlierPreludes(_before!.Segments[_predecessor]);
        }

        return preludes;
    }

    // The earlier segment a sheet that was not there before stands in for: the next one from the same place (tree, origin, URL and layer).
    private int Predecessor(SegmentKey key)
    {
        if (_candidates is null)
        {
            return -1;
        }

        if (_bySource is null)
        {
            _bySource = [];
            for (int i = 0; i < _before!.Segments.Count; i++)
            {
                GatherSegment s = _before.Segments[i];
                if (s.Reusable && s.Rules.Length > 0)
                {
                    SegmentKey from = SourceOf(s.Key);
                    if (!_bySource.TryGetValue(from, out Queue<int>? list))
                    {
                        _bySource[from] = list = new Queue<int>(1);
                    }

                    list.Enqueue(i);
                }
            }
        }

        if (!_bySource.TryGetValue(SourceOf(key), out Queue<int>? places))
        {
            return -1;
        }

        while (places.TryPeek(out int passed) && passed <= _lastReused)
        {
            places.Dequeue();
        }

        return places.TryPeek(out int place) && !PassesCopies(place, segmentRules: 0) ? place : -1;

        static SegmentKey SourceOf(SegmentKey k) => k with { Sheet = null!, BaseUrl = null };
    }

    // Takes the earlier segment's rules over into the new one where they say the same thing, when at least half of them do: a sheet that shares
    // less is another sheet, and the earlier one may still come further on.
    private Successor? Pair(GatherSegment earlier, GatherSegment segment, int firstId)
    {
        // A sheet with under half as many rules cannot share half of them, and comparing each of many small new sheets with a large one adds up.
        if (segment.Rules.Length == 0 || 2 * segment.Rules.Length < earlier.Rules.Length || earlier.Key.BaseUrl != segment.Key.BaseUrl)
        {
            return null;
        }

        RuleChanges changes = RuleChanges.Between([.. earlier.Rules], [.. segment.Rules]);
        int count = segment.Rules.Length - changes.Added.Count;
        if (count == 0 || 2 * count < earlier.Rules.Length)
        {
            return null;
        }

        var removed = new HashSet<StyleRule>(changes.Removed);
        var added = new HashSet<StyleRule>(changes.Added);
        var kept = new Dictionary<StyleRule, StyleRule>(count);
        int old = 0, id = firstId;
        foreach (StyleRule rule in segment.Rules)
        {
            if (added.Contains(rule))
            {
                rule.Id = id++;
                continue;
            }

            while (removed.Contains(earlier.Rules[old]))
            {
                old++;
            }

            // The rule keeps its number, so that a sheet that changes again and again does not run through them.
            rule.Id = earlier.Rules[old].Id;
            kept.Add(earlier.Rules[old++], rule);
        }

        _db.NextRuleId = id;
        return new Successor(earlier, [.. changes.Removed], [.. changes.Added], kept);
    }

    private void PushSheet(Stack<Frame> frames, Stylesheet sheet, StyleOrigin origin, Node owner, string? url, SheetCtx? parent, int layer)
    {
        _db.Sheets.Add(new StyleSheetInfo(sheet, origin, owner, url, parent is not null));
        if (origin != StyleOrigin.UserAgent)
        {
            _cssLength += sheet.Text.Length;
        }

        var sc = new SheetCtx { Origin = origin, Sheet = sheet, Owner = owner, Url = url, Parent = parent, Depth = parent is null ? 0 : parent.Depth + 1, Constructed = _constructed || (parent?.Constructed ?? false) };
        Dictionary<string, string>? ns = null;
        foreach (CssNode n in sheet.Rules)
        {
            if (n.Kind == CssNodeKind.AtRule && n.AtRuleKind == AtRuleKind.Namespace && n.AsNamespace() is { } nr && nr.Uri is not null)
            {
                (ns ??= new Dictionary<string, string>(StringComparer.Ordinal))[nr.Prefix ?? string.Empty] = nr.Uri;
            }
            else if (Stylesheet.EndsPrelude(n))
            {
                // CSS Namespaces 3 §3: @namespace after any other rule than @charset, @import and layer statements is invalid.
                break;
            }
        }

        sc.Selectors = new SelectorParseOptions { Namespaces = ns, UserAgent = origin == StyleOrigin.UserAgent, Interner = _db.SelectorInterner };

        Frame frame = TakeFrame();
        frame.Kind = FrameKind.Sheet;
        frame.Children = sheet.Rules.GetEnumerator();
        frame.Sheet = sc;
        frame.Layer = layer;
        frames.Push(frame);
    }

    private void Drain(Stack<Frame> frames)
    {
        while (frames.Count > 0)
        {
            Frame f = frames.Peek();
            if (!f.Children.MoveNext())
            {
                Flush(f);
                frames.Pop().Clear();
                _spareFrames.Push(f);
                continue;
            }

            if ((++_ruleCount & 1023) == 0)
            {
                _ct.ThrowIfCancellationRequested();
            }

            CssNode n = f.Children.Current;
            switch (n.Kind)
            {
                case CssNodeKind.Declaration:
                    if (f.ParentList is not null)
                    {
                        (f.Run ??= _spareRuns.Count > 0 ? _spareRuns.Pop() : []).Add(n);
                    }

                    break;
                case CssNodeKind.QualifiedRule:
                    Flush(f);
                    // A rule dropped for its selector is not part of the sheet, so an @import after it is still in the prelude (CSS Cascade 4 §2).
                    if (StyleRuleNode(frames, f, n))
                    {
                        f.SawNonImport = true;
                    }

                    break;
                case CssNodeKind.AtRule:
                    AtRule(frames, f, n);
                    break;
            }
        }
    }

    private void Flush(Frame f)
    {
        if (f.Run is { Count: > 0 } run && f.ParentList is not null)
        {
            // Declarations after a nested rule, or inside a nested group, are a rule of their own that matches the whole parent list again.
            bool own = f.OwnRun;
            f.OwnRun = false;
            bool counted = own || ChargeNested(f.Sheet, f.ParentText!.Length);
            List<CssNode>? earlier = EarlierFor(f.Sheet.Sheet)?.SameDeclarations(f.ParentRule, run);
            SelectorList? selectors = f.ParentList;
            if (f.ScopeBody)
            {
                selectors = counted ? MarkScoped(f, f.Scope!, ":where(:scope)", ScopingRoot) : null;
                counted = selectors is not null;
            }

            if (counted)
            {
                // A copy of the run at its size: the rule keeps it for as long as the sheet, and the list gathers the next run.
                AddRule(f.Sheet, f.ParentRule, selectors!, f.Layer, earlier ?? new List<CssNode>(run), f.Container, f.Scope, f.ParentSource);
            }

            run.Clear();
            _spareRuns.Push(run);
        }

        f.Run = null;
    }

    private void AddRule(SheetCtx sc, CssNode ruleNode, SelectorList list, int layer, List<CssNode> decls, ContainerCondition? container, ScopeBlock? scope, string? authored)
    {
        if (RulesSoFar >= _opts.MaxRules)
        {
            if (!_limitReported)
            {
                _limitReported = true;
                Report(StyleDiagnosticKind.LimitExceeded, "The number of style rules exceeds the limit; the rest are ignored.");
            }

            NotReusable();
            return;
        }

        var rule = new StyleRule
        {
            Id = _db.NextRuleId++,
            Kind = DeclarationKind.Sheet,
            Origin = sc.Origin,
            Sheet = sc.Sheet,
            Owner = sc.Owner,
            Url = sc.Url,
            RuleNode = ruleNode,
            DeclNodes = decls,
            Selectors = list,
            Layer = layer,
            Slot = _segment?.Slot ?? -1,
            Order = _segment is null ? (int)_order++ : (RulesSoFar - _segmentStart) * StepOfOrder,
            Layers = _db.Layers,
            Dynamic = IsDynamic(list),
            Quirks = _db.Quirks && sc.Origin != StyleOrigin.UserAgent,
            Container = container,
            CssScope = scope,
            AuthoredSelectors = authored,
            Validator = _opts.DeclarationValidator,
            ScopeRoot = sc.Origin == StyleOrigin.Author ? _scopeTree : StyleRule.EveryTree,
        };
        CopyTaken();
        _db.Rules.Add(rule);
        for (ScopeBlock? b = scope; b is not null; b = b.Outer)
        {
            _db.HasImplicitScopes |= b.Start is null;
        }
    }

    private static bool IsDynamic(SelectorList list) =>
        (list.Dependencies & StateDeps) != 0;

    private bool StyleRuleNode(Stack<Frame> frames, Frame f, CssNode n)
    {
        if (f.ParentList is not null && f.ParentText is { } parent && !ChargeNested(f.Sheet, n, parent))
        {
            return false;
        }

        ParsedPrelude parsed = default;
        string? authored = null;
        if (f.Scope is not null)
        {
            parsed = ParseScopedPrelude(f, n, out authored);
        }
        else if ((EarlierFor(f.Sheet.Sheet) is not { } before || !before.TryGetPrelude(n, out parsed)) && !TryNextPrelude(f, n, out parsed))
        {
            if (PreludesOfPredecessor() is not { } preludes || !preludes.TryGet(f.Sheet.Sheet, f.ParentText, n, out parsed))
            {
                parsed = KeptPrelude(f, n);
                _db.RulesParsed++;
            }
        }

        SelectorList? list = parsed.List;
        if (list is null)
        {
            if (f.Scope is null)
            {
                _segment?.Unlisted.Add((n, parsed));
            }

            Report(StyleDiagnosticKind.InvalidSelector, parsed.Error!);
            return false;
        }

        if (!HasDeclaration(n) && f.Scope is null)
        {
            _segment?.Unlisted.Add((n, parsed));
        }

        Frame body = TakeFrame();
        body.Kind = FrameKind.Body;
        body.OwnRun = true;
        body.Children = n.Children.GetEnumerator();
        body.Sheet = f.Sheet;
        body.Layer = f.Layer;
        body.ParentList = list;
        body.ParentRule = n;
        body.Container = f.Container;
        body.Scope = f.Scope;
        body.ParentSource = authored;
        frames.Push(body);
        return true;
    }

    // Counts a nested rule towards MaxNestedSelectorLength from its prelude and its parent's text alone, before anything is built, so the
    // answer is the same whether the prelude is parsed or taken over from an earlier gather.
    private bool ChargeNested(SheetCtx sc, CssNode n, string parent)
    {
        ReadOnlySpan<char> prelude = n.Prelude.Trimmed().Raw;
        return ChargeNested(sc, Math.Min(prelude.Length + ((long)parent.Length * Math.Max(1, prelude.Count('&'))), MaxNestedText));
    }

    // Honest sheets repeat short parents and grow with the CSS they are written in; a sheet that names its parent's long list over and over
    // does not, so the limit is a floor and the CSS gathered so far raises it.
    private long NestedBudget => Math.Max(_opts.MaxNestedSelectorLength, CssPerNested * _cssLength);

    private bool ChargeNested(SheetCtx sc, long length)
    {
        if (sc.Origin == StyleOrigin.UserAgent)
        {
            return true;
        }

        _nestedLength += length;
        if (_segment is { } segment)
        {
            segment.NestedLength += length;
        }

        // Once a rule has been left out, so are the later ones, whatever CSS follows.
        if (!_nestedLimitReported && _nestedLength <= NestedBudget)
        {
            return true;
        }

        if (!_nestedLimitReported)
        {
            _nestedLimitReported = true;
            Report(StyleDiagnosticKind.LimitExceeded, "The selectors of nested style rules exceed MaxNestedSelectorLength; the rest of the nested rules are ignored.");
        }

        NotReusable();
        return false;
    }

    private static bool HasDeclaration(CssNode rule)
    {
        foreach (CssNode child in rule.Children)
        {
            if (child.Kind == CssNodeKind.Declaration)
            {
                return true;
            }
        }

        return false;
    }

    // A user sheet is handed, as one object, to every document of its host (a renderer's own defaults for one), and each flattens it
    // anew. The selectors of its rules say the same in all of them (a nested rule's parent and the namespaces are in the same sheet)
    // and never change, so the sheet keeps them for the next document. Not those that were refused.
    private static ParsedPrelude KeptPrelude(Frame f, CssNode n)
    {
        if (f.Sheet.Origin != StyleOrigin.User || f.Sheet.Parent is not null)
        {
            return ParsePrelude(f, n);
        }

        System.Collections.Concurrent.ConcurrentDictionary<CssNode, SelectorList> kept = f.Sheet.Sheet.KeptSelectors;
        if (kept.TryGetValue(n, out SelectorList? list))
        {
            return new ParsedPrelude(list, null);
        }

        ParsedPrelude parsed = ParsePrelude(f, n);
        if (parsed is { List: { } made, Error: null })
        {
            kept[n] = made;
        }

        return parsed;
    }

    private static ParsedPrelude ParsePrelude(Frame f, CssNode n)
    {
        ComponentValueList prelude = n.Prelude.Trimmed();
        try
        {
            if (f.ParentList is null && prelude.Raw.IndexOf('&') < 0)
            {
                return Parsed(SelectorList.Parse(prelude, f.Sheet.Selectors));
            }

            // Every item of a nested selector list must hold a selector; `{ color: red }` inside a rule has an empty prelude and is invalid
            // (CSS Nesting 1 §3), not a rule for the parent itself.
            foreach (string item in SplitTopLevelCommas(prelude.Raw.ToString()))
            {
                if (item.AsSpan().Trim().IsEmpty)
                {
                    return new ParsedPrelude(null, "A nested rule has an empty selector, so the rule is dropped.");
                }
            }

            string? text = NestSelectors(prelude, f.ParentText);
            if (text is null)
            {
                return new ParsedPrelude(null, "A nested selector is too long.");
            }

            return Parsed(SelectorList.Parse(text, f.Sheet.Selectors));
        }
        catch (SelectorSyntaxException)
        {
            return new ParsedPrelude(null, "The rule's selector \"" + Truncate(prelude.Raw.ToString()) + "\" is invalid, so the rule is dropped.");
        }

        static ParsedPrelude Parsed(SelectorList list) => new(list, null);
    }

    private static string Truncate(string s) => s.Length <= 80 ? s : s[..80] + "...";

    /// <summary>
    /// Resolves a nested selector list against its parent (CSS Nesting 1 §3): every <c>&amp;</c> becomes <c>:is(parent)</c>
    /// (<c>:where(:scope)</c> at the top level), and an item without <c>&amp;</c> is relative to the parent, a descendant unless it
    /// starts with a combinator. Specificity follows because <c>:is()</c> takes its most specific argument.
    /// </summary>
    private const int MaxNestedText = 1 << 16;

    private static string? NestSelectors(ComponentValueList prelude, string? parent) => NestSelectorsOf(prelude.Raw.ToString(), parent);

    private static string? NestSelectorsOf(string text, string? parent)
    {
        string amp = parent is null ? ":where(:scope)" : ":is(" + parent + ")";
        var sb = new StringBuilder();
        foreach (string item in SplitTopLevelCommas(text))
        {
            string t = item.Trim();
            if (sb.Length > 0)
            {
                sb.Append(", ");
            }

            bool hasAmp = ContainsAmpersand(t);
            if (parent is not null && !hasAmp)
            {
                if (t.Length > 0 && t[0] is '>' or '+' or '~')
                {
                    sb.Append(amp).Append(' ');
                }
                else
                {
                    sb.Append(amp).Append(' ');
                }

                sb.Append(t);
            }
            else
            {
                AppendReplacingAmpersand(sb, t, amp, MaxNestedText);
            }

            if (sb.Length > MaxNestedText)
            {
                return null;
            }
        }

        return sb.ToString();
    }

    private static bool ContainsAmpersand(string t)
    {
        char quote = '\0';
        for (int i = 0; i < t.Length; i++)
        {
            char c = t[i];
            if (c == '\\')
            {
                i++;
            }
            else if (quote != '\0')
            {
                if (c == quote)
                {
                    quote = '\0';
                }
            }
            else if (c is '"' or '\'')
            {
                quote = c;
            }
            else if (c == '&')
            {
                return true;
            }
        }

        return false;
    }

    // Stops once the text is past the limit: what is left could repeat the parent without end.
    private static void AppendReplacingAmpersand(StringBuilder sb, string t, string amp, int limit)
    {
        char quote = '\0';
        for (int i = 0; i < t.Length && sb.Length <= limit; i++)
        {
            char c = t[i];
            if (c == '\\' && i + 1 < t.Length)
            {
                sb.Append(c).Append(t[++i]);
            }
            else if (quote != '\0')
            {
                sb.Append(c);
                if (c == quote)
                {
                    quote = '\0';
                }
            }
            else if (c is '"' or '\'')
            {
                quote = c;
                sb.Append(c);
            }
            else if (c == '&')
            {
                sb.Append(amp);
            }
            else
            {
                sb.Append(c);
            }
        }
    }

    private static IEnumerable<string> SplitTopLevelCommas(string text)
    {
        int depth = 0;
        char quote = '\0';
        int start = 0;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '\\')
            {
                i++;
            }
            else if (quote != '\0')
            {
                if (c == quote)
                {
                    quote = '\0';
                }
            }
            else if (c is '"' or '\'')
            {
                quote = c;
            }
            else if (c is '(' or '[' or '{')
            {
                depth++;
            }
            else if (c is ')' or ']' or '}')
            {
                depth--;
            }
            else if (c == ',' && depth == 0)
            {
                yield return text[start..i];
                start = i + 1;
            }
        }

        yield return text[start..];
    }

    private void AtRule(Stack<Frame> frames, Frame f, CssNode n)
    {
        switch (n.AtRuleKind)
        {
            case AtRuleKind.Charset:
            case AtRuleKind.Namespace:
                break;
            case AtRuleKind.Import:
                if (f.Kind == FrameKind.Sheet && !f.SawNonImport)
                {
                    Import(frames, f, n);
                }

                break;
            case AtRuleKind.Layer:
                LayerRule(frames, f, n);
                break;
            case AtRuleKind.Media:
                // A rule without its block is invalid and dropped, which leaves the @import prelude open; the same for every at-rule below.
                f.SawNonImport |= n.HasBlock;
                if (n.HasBlock && Applies(f.Sheet.Sheet.MediaOf(n)))
                {
                    PushGroup(frames, f, n, f.Layer);
                }

                break;
            case AtRuleKind.Supports:
                f.SawNonImport |= n.HasBlock;
                _supportsSelectors = f.Sheet.Selectors;
                if (n.HasBlock && SupportsCondition.Parse(n.Prelude.Trimmed(), _supports).Evaluate())
                {
                    PushGroup(frames, f, n, f.Layer);
                }

                break;
            case AtRuleKind.Keyframes:
                f.SawNonImport |= n.HasBlock;
                if (!f.InStyleRule && n.HasBlock)
                {
                    AddKeyframes(f, n);
                }

                break;
            case AtRuleKind.Container:
                ContainerRule(frames, f, n);
                break;
            default:
                // An unknown at-rule is dropped at parse time and so does not end the prelude (CSS Syntax 3 §5.5.2; the CSS2 tests at-rule-008
                // and at-import-009 expect the import to apply). A known block rule ends it once it has its block.
                f.SawNonImport |= n.HasBlock && (n.AtRuleKind != AtRuleKind.Unknown || KnownBlockAtRule(n.Name));
                if (string.Equals(n.Name, "property", StringComparison.OrdinalIgnoreCase))
                {
                    AddPropertyRule(f, n);
                }
                else if (string.Equals(n.Name, "function", StringComparison.OrdinalIgnoreCase))
                {
                    AddFunctionRule(f, n);
                }
                else if (string.Equals(n.Name, "counter-style", StringComparison.OrdinalIgnoreCase))
                {
                    AddCounterStyle(f, n);
                }
                else if (string.Equals(n.Name, "view-transition", StringComparison.OrdinalIgnoreCase))
                {
                    AddViewTransitionRule(f, n);
                }
                else if (string.Equals(n.Name, "scope", StringComparison.OrdinalIgnoreCase))
                {
                    ScopeRule(frames, f, n);
                }
                else if (string.Equals(n.Name, "starting-style", StringComparison.OrdinalIgnoreCase))
                {
                    StartingStyleRule(frames, f, n);
                }

                break;
        }
    }

    // CSS Properties and Values API 1 section 3: `@property --name { syntax; inherits; initial-value }`. The rule is dropped unless the name is a
    // custom property name, `syntax` is a string that parses, `inherits` is true or false, and the initial value is valid (required unless
    // the syntax is `*`). Of several rules for one name the last wins. A rule inside another rule is not a top-level rule and is ignored.
    private void AddPropertyRule(Frame f, CssNode n)
    {
        if (f.InStyleRule || !n.HasBlock)
        {
            return;
        }

        TokenRange p = TokenRange.Of(n.Prelude).Trim();
        if (p.IsEmpty || p.Next(p.From) != p.To || p.Kind(p.From) != CssTokenKind.Ident)
        {
            return;
        }

        string name = p.IdentString(p.From);
        if (!name.StartsWith("--", StringComparison.Ordinal) || name.Length < 3)
        {
            return;
        }

        string? syntax = null;
        bool? inherits = null;
        string? initial = null;
        foreach (CssNode d in n.Declarations)
        {
            TokenRange v = TokenRange.Of(d.Value).Trim();
            if (d.NameEqualsIgnoreCase("syntax"))
            {
                syntax = !v.IsEmpty && v.Next(v.From) == v.To && v.Kind(v.From) == CssTokenKind.QuotedString ? v.StringValue(v.From) : null;
            }
            else if (d.NameEqualsIgnoreCase("inherits"))
            {
                inherits = !v.IsEmpty && v.Next(v.From) == v.To && v.Kind(v.From) == CssTokenKind.Ident
                    ? v.IsIdent(v.From, "true") ? true : v.IsIdent(v.From, "false") ? false : null
                    : null;
            }
            else if (d.NameEqualsIgnoreCase("initial-value"))
            {
                initial = v.IsEmpty ? string.Empty : v.RawText();
            }
        }

        if (syntax is null || inherits is null)
        {
            return;
        }

        if (RegisteredProperty.TryCreate(name, syntax, inherits.Value, initial, out RegisteredProperty? rp, out _) && rp is not null)
        {
            var entry = (name, rp, f.Sheet.Origin, f.Layer);
            _db.PropertyEntries.Add(entry);
            _segment?.Properties.Add(entry);
        }
    }

    // CSS Mixins 1 "The @function Rule": like @keyframes, a rule inside a style rule is not one.
    private void AddFunctionRule(Frame f, CssNode n)
    {
        if (f.InStyleRule || !n.HasBlock)
        {
            return;
        }

        // Too rare to keep with a sheet's segment: a sheet that has one is walked at every gather.
        NotReusable();
        if (_db.FunctionEntries.Count < _opts.MaxRules
            && DashedFunction.TryParsePrelude(TokenRange.Of(n.Prelude), out string name, out FunctionParameter[] parameters, out RegisteredProperty? returns))
        {
            _db.FunctionEntries.Add(new FunctionRule
            {
                Name = name,
                Parameters = parameters,
                Returns = returns,
                Node = n,
                Sheet = f.Sheet.Sheet,
                Origin = f.Sheet.Origin,
                Layer = f.Layer,
                ScopeRoot = f.Sheet.Origin == StyleOrigin.Author ? _scopeTree : -1,
                Containers = FunctionContainerRules(n),
            });
        }
    }

    private Dictionary<int, ContainerCondition>? FunctionContainerRules(CssNode function)
    {
        Dictionary<int, ContainerCondition>? found = null;
        var nodes = new Stack<CssNode>();
        nodes.Push(function);
        while (nodes.Count > 0)
        {
            foreach (CssNode child in nodes.Pop().Children)
            {
                if (child.Kind != CssNodeKind.AtRule || !child.HasBlock)
                {
                    continue;
                }

                nodes.Push(child);
                if (child.AtRuleKind != AtRuleKind.Container || _db.FunctionContainers.Count >= FunctionCalls.MaxCalls
                    || ContainerQueryParser.Parse(TokenRange.Of(child.Prelude)) is not { } queries)
                {
                    continue;
                }

                var condition = new ContainerCondition { Id = _db.NextConditionId(), Queries = queries, Text = child.Prelude.Trimmed().Raw.ToString() };
                (found ??= [])[child.PreludeRange.Start] = condition;
                _db.FunctionContainers.Add(condition);
                _db.HasContainerRules = true;
                _db.ContainersCountTree |= CountsSiblings(condition.Text);
                foreach (ContainerQuery q in queries)
                {
                    _db.HasContainerCustomReaders |= (q.Need & (ContainerNeed.Style | ContainerNeed.Function)) != 0;
                }
            }
        }

        return found;
    }

    // CSS Counter Styles 3 section 3: `@counter-style <counter-style-name> { <declaration-list> }`. A rule inside another rule is not a top-level
    // rule; one with an invalid name is ignored; one whose descriptors do not give a counter style is valid but does not take part.
    private void AddCounterStyle(Frame f, CssNode n)
    {
        if (f.InStyleRule || !n.HasBlock || _db.CounterStyleEntries.Count >= _opts.MaxRules)
        {
            NotReusable(_db.CounterStyleEntries.Count >= _opts.MaxRules);
            return;
        }

        if (CounterStyleParser.ParseName(TokenRange.Of(n.Prelude)) is not { } name || CounterStyleParser.ParseDescriptors(n) is not { } descriptors)
        {
            return;
        }

        _db.CounterStyleEntries.Add(new CounterStyleEntry
        {
            Name = name,
            Origin = f.Sheet.Origin,
            Layer = f.Layer,
            Order = _db.CounterStyleEntries.Count,
            Node = n,
            Owner = f.Sheet.Owner,
            Url = f.Sheet.Url,
            ScopeRoot = f.Sheet.Origin == StyleOrigin.Author ? _scopeTree : -1,
            Descriptors = descriptors,
        });
    }

    // CSS View Transitions 2 section 8.3. A rule inside a style rule or with a prelude is not one, and a shadow tree's has no say in
    // how its document is left or shown.
    private void AddViewTransitionRule(Frame f, CssNode n)
    {
        if (f.InStyleRule || !n.HasBlock || !TokenRange.Of(n.Prelude).Trim().IsEmpty
            || (f.Sheet.Origin == StyleOrigin.Author && _scopeTree >= 0))
        {
            return;
        }

        // Too rare to keep with a sheet's segment: a sheet that has one is walked at every gather.
        NotReusable();
        if (_db.ViewTransitionEntries.Count < _opts.MaxRules)
        {
            _db.ViewTransitionEntries.Add((f.Sheet.Origin, f.Layer, n));
        }
    }

    // CSS Animations 1 section 3: `@keyframes <keyframes-name> { ... }`, where the name is a custom identifier other than `none` (which also
    // excludes the CSS-wide keywords and `default`) or a non-empty string.
    private void AddKeyframes(Frame f, CssNode n)
    {
        TokenRange p = TokenRange.Of(n.Prelude).Trim();
        if (p.IsEmpty || p.Next(p.From) != p.To || _db.KeyframeEntries.Count >= _opts.MaxRules)
        {
            NotReusable(_db.KeyframeEntries.Count >= _opts.MaxRules);
            return;
        }

        string name;
        if (p.Kind(p.From) == CssTokenKind.QuotedString)
        {
            name = p.StringValue(p.From);
            if (name.Length == 0)
            {
                return;
            }
        }
        else if (p.Kind(p.From) == CssTokenKind.Ident && AnimationGrammar.IsCustomIdent(p, p.From) && !p.IsIdent(p.From, "none"))
        {
            name = p.IdentString(p.From);
        }
        else
        {
            return;
        }

        _db.KeyframeEntries.Add(new KeyframeEntry
        {
            Name = name,
            Prefixed = n.Name.StartsWith('-'),
            Origin = f.Sheet.Origin,
            Layer = f.Layer,
            Order = _db.KeyframeEntries.Count,
            Node = n,
            Owner = f.Sheet.Owner,
            Url = f.Sheet.Url,
            Sheet = f.Sheet.Sheet,
            Validator = f.Sheet.Origin != StyleOrigin.UserAgent ? _opts.DeclarationValidator : null,
            ScopeRoot = f.Sheet.Origin == StyleOrigin.Author ? _scopeTree : -1,
        });
    }

    private void PushGroup(Stack<Frame> frames, Frame f, CssNode n, int layer, ContainerCondition? container = null)
    {
        Flush(f);
        Frame group = TakeFrame();
        group.Kind = FrameKind.Group;
        group.Children = n.Children.GetEnumerator();
        group.Sheet = f.Sheet;
        group.Layer = layer;
        group.ParentList = f.ParentList;
        group.ParentRule = f.ParentRule;
        group.Container = container ?? f.Container;
        group.ParentSource = f.ParentSource;
        group.Scope = f.Scope;
        group.ScopeBody = f.ScopeBody;
        frames.Push(group);
    }

    // CSS Conditional 5 §5.4: `@container <container-condition>#`. A rule with an invalid condition is dropped. The rules inside apply to the elements
    // whose query container satisfies the condition, which only the cascade of an element can say, so the condition is kept on each rule.
    private void ContainerRule(Stack<Frame> frames, Frame f, CssNode n)
    {
        if (!n.HasBlock)
        {
            return;
        }

        ContainerQuery[]? queries = ContainerQueryParser.Parse(TokenRange.Of(n.Prelude));
        if (queries is null)
        {
            return;
        }

        f.SawNonImport = true;
        var cond = new ContainerCondition { Id = _db.NextConditionId(), Outer = f.Container, Queries = queries, Text = n.Prelude.Trimmed().Raw.ToString() };
        _db.HasContainerRules = true;
        bool custom = false;
        foreach (ContainerQuery q in queries)
        {
            custom |= (q.Need & (ContainerNeed.Style | ContainerNeed.Function)) != 0;
        }

        _db.HasContainerCustomReaders |= custom;
        bool counts = CountsSiblings(cond.Text);
        _db.ContainersCountTree |= counts;
        if (_segment is { } segment)
        {
            segment.ContainersCountTree |= counts;
            segment.HasContainerRules = true;
            segment.HasContainerCustomReaders |= custom;
        }

        PushGroup(frames, f, n, f.Layer, cond);
    }

    private static bool CountsSiblings(string condition) =>
        condition.Contains("sibling-index(", StringComparison.OrdinalIgnoreCase) || condition.Contains("sibling-count(", StringComparison.OrdinalIgnoreCase);

    // CSS Transitions 2 §3.2: `@starting-style { <rule-list> }`, with no prelude. The mark goes down the chain of conditions, which already
    // travels through nesting, @layer, @media, @scope and @container, and makes the cascade filter these rules.
    private void StartingStyleRule(Stack<Frame> frames, Frame f, CssNode n)
    {
        if (!n.HasBlock || !n.Prelude.Trimmed().Raw.IsEmpty)
        {
            return;
        }

        var mark = new ContainerCondition { Id = _db.NextConditionId(), Outer = f.Container, Starting = true, Text = "@starting-style" };
        _db.HasContainerRules = true;
        if (_segment is { } segment)
        {
            segment.HasContainerRules = true;
        }

        PushGroup(frames, f, n, f.Layer, mark);
    }

    internal static bool KnownBlockAtRule(string name) =>
        name.Equals("property", StringComparison.OrdinalIgnoreCase) || name.Equals("counter-style", StringComparison.OrdinalIgnoreCase) || name.Equals("function", StringComparison.OrdinalIgnoreCase)
        || name.Equals("starting-style", StringComparison.OrdinalIgnoreCase) || name.Equals("font-feature-values", StringComparison.OrdinalIgnoreCase)
        || name.Equals("font-palette-values", StringComparison.OrdinalIgnoreCase) || name.Equals("position-try", StringComparison.OrdinalIgnoreCase)
        || name.Equals("view-transition", StringComparison.OrdinalIgnoreCase);

    private void LayerRule(Stack<Frame> frames, Frame f, CssNode n)
    {
        LayerRule lr = n.AsLayer()!.Value;
        if (!lr.IsValid)
        {
            return;
        }

        IReadOnlyList<string> names = lr.Names;
        if (lr.IsStatement)
        {
            // A layer statement is not a valid nested rule (CSS Nesting 1 §3.2: only rules that contain style rules nest).
            if (names.Count == 0 || f.InStyleRule)
            {
                return;
            }

            // Statements may precede @import; any other position ends the import prologue.
            foreach (string name in names)
            {
                if (_db.Layers.Resolve(f.Layer, name, _opts.MaxLayers) < 0)
                {
                    Report(StyleDiagnosticKind.LimitExceeded, "A layer name is invalid or the layer limit was reached.");
                }
            }

            return;
        }

        f.SawNonImport = true;
        if (!n.HasBlock || names.Count > 1)
        {
            return;
        }

        int layer = names.Count == 0
            ? _db.Layers.CreateAnonymous(f.Layer, _opts.MaxLayers)
            : _db.Layers.Resolve(f.Layer, names[0], _opts.MaxLayers);
        if (layer < 0)
        {
            Report(StyleDiagnosticKind.LimitExceeded, "A layer name is invalid or the layer limit was reached.");
            return;
        }

        PushGroup(frames, f, n, layer);
    }

    private void Import(Stack<Frame> frames, Frame f, CssNode n)
    {
        // CSSOM replaceSync(): @import rules in a constructed sheet are ignored.
        if (f.Sheet.Constructed)
        {
            return;
        }

        ImportRule ir = n.AsImport()!.Value;
        if (ir.Url is null)
        {
            return;
        }

        if (!ir.SupportsRange.IsEmpty)
        {
            string cond = n.Tree.Text.Substring(ir.SupportsRange.Start, ir.SupportsRange.Length).Trim();
            bool functionLike = cond.StartsWith('(') || cond.StartsWith("not", StringComparison.OrdinalIgnoreCase) || cond.StartsWith("selector(", StringComparison.OrdinalIgnoreCase);
            _supportsSelectors = f.Sheet.Selectors;
            if (!SupportsCondition.Parse(functionLike ? cond : "(" + cond + ")", _supports).Evaluate())
            {
                return;
            }
        }

        if (!ir.MediaRange.IsEmpty && !Applies(Query(ir.MediaText)))
        {
            return;
        }

        if (_importsExhausted)
        {
            NotReusable();
            return;
        }

        string? baseUrl = f.Sheet.Url ?? _baseUrl;
        string? url = ResolveSheetUrl(baseUrl, ir.Url);
        if (url is null)
        {
            Report(StyleDiagnosticKind.MissingStylesheet, "The @import URL \"" + Truncate(ir.Url) + "\" cannot be resolved to an absolute URL.");
            return;
        }

        if (f.Sheet.Depth + 1 > _opts.MaxImportDepth)
        {
            Report(StyleDiagnosticKind.ImportDepthExceeded, "An @import chain is deeper than " + _opts.MaxImportDepth.ToString(CultureInfo.InvariantCulture) + ".", url);
            return;
        }

        for (SheetCtx? s = f.Sheet; s is not null; s = s.Parent)
        {
            if (string.Equals(s.Url, url, StringComparison.Ordinal))
            {
                // Not worded once no more is kept: a sheet may hold very many of them.
                if (_db.Diagnostics.Count < MaxDiagnostics)
                {
                    Report(StyleDiagnosticKind.ImportCycle, "@import of " + url + " would import a sheet that is already being imported.", url);
                }

                return;
            }
        }

        if ((_sourceImports >= _opts.MaxSheets || (_sheetCount >= _opts.MaxSheets && !_countedUrls.Contains(url))) && !CheckImportLimit())
        {
            return;
        }

        int layer = f.Layer;
        if (ir.HasLayer)
        {
            layer = ir.LayerName is null
                ? _db.Layers.CreateAnonymous(f.Layer, _opts.MaxLayers)
                : _db.Layers.Resolve(f.Layer, ir.LayerName.Trim(), _opts.MaxLayers);
            if (layer < 0)
            {
                Report(StyleDiagnosticKind.LimitExceeded, "A layer name is invalid or the layer limit was reached.");
                return;
            }
        }

        // A layered import establishes its layer even when the sheet cannot be fetched (CSS Cascade 5 §6.4.1).
        Stylesheet? sheet = Fetch(url, null);
        if (sheet is null)
        {
            NotReusable();
            return;
        }

        // A sheet that imports itself under other names, or one long sheet imported again and again, multiplies a small input.
        if (_importedLength + sheet.Text.Length > ImportedLengthLimit)
        {
            _importsExhausted = true;
            Report(StyleDiagnosticKind.LimitExceeded, "The imported style sheets exceed the length limit; the rest are ignored.", url);
            return;
        }

        _importedLength += sheet.Text.Length;
        if (_segment is { } segment)
        {
            segment.ImportedLength += sheet.Text.Length;
        }

        if (!Admit(sheet, url))
        {
            return;
        }

        _sourceImports++;
        _segment?.Imports.Add((url, sheet));
        PushSheet(frames, sheet, f.Sheet.Origin, f.Sheet.Owner, url, f.Sheet, layer);
    }

    // ---- reuse ----

    private bool _userAgentOnly;
    private GatherSegment? _segment;
    private int _segmentStart;

    // Where the order of each segment of this gather starts, and its place in the earlier gather when it was taken over, else -1.
    private readonly List<long> _orderBases = [];
    private readonly List<int> _reusedFrom = [];

    // The earlier segments that can be taken over, by key, and the place of the last one taken: those taken keep their order, so that
    // rules common to both gathers cascade among themselves as before and the indexes need no reordering.
    private Dictionary<SegmentKey, Queue<int>>? _candidates;
    private int _lastReused = -1;
    private int _declined;
    private Dictionary<Stylesheet, EarlierRules>? _earlier;
    private int _predecessor = -1;
    private Dictionary<int, EarlierPreludes>? _preludes;
    private Dictionary<SegmentKey, Queue<int>>? _bySource;
    private readonly Dictionary<int, Successor> _successors = [];

    private bool IsStale(GatherSegment s) => s.Owner.Document is { } d && _stale?.Contains(d) == true;

    // The rules of older documents stay reachable through their owner elements, and keep those documents alive. A page that adds sheets one
    // at a time gathers each from another document, so some are let be: flattening a sheet again only to let go of a document costs as much
    // as a new sheet. Once there are too many, or they are too large together, the sheets of all but the few with the most rules are
    // flattened again, which leaves room for as many changes again. A page that keeps changing does not keep every document it went through.
    private const int MaxOwnerDocuments = 32;
    private const int MaxOwnerNodes = 1 << 18;

    // How many stay, and may always stay however large they are.
    private const int KeptOwnerDocuments = 3;

    // The documents whose sheets are flattened again in this gather, so that they can be collected.
    private HashSet<Document>? _stale;

    private void NotReusable(bool when = true)
    {
        if (when && _segment is { } segment)
        {
            segment.Reusable = false;
        }
    }

    private void PrepareReuse()
    {
        // Ids are not reused while segments are, so start over once most of them belong to rules that are gone.
        if (_before is not { } before || before.Quirks != _db.Quirks || before.GatheredWith != _db.GatheredWith || before.UserAgentMedia != _db.UserAgentMedia
            || !ReferenceEquals(before.Shared, _db.Shared) || before.NextRuleId > (2 * before.Rules.Count) + 4096 || before.NextSlot > (4 * before.Segments.Count) + 1024 || before.Layers.Numbers > (2 * before.Layers.Count) + 256
            || !(before.GatheredMedia!.Equals(_ctx.Media) || before.AnswersAlike(_ctx.Media)))
        {
            return;
        }

        var documents = new Dictionary<Document, int>(ReferenceEqualityComparer.Instance);
        foreach (GatherSegment s in before.Segments)
        {
            // A page's versions share a few sets of arrays, so holding on to one of them keeps nothing alive.
            if (s.Owner.Document is { Recycled: false } d && !ReferenceEquals(d, _doc))
            {
                documents[d] = documents.GetValueOrDefault(d) + s.Rules.Length + 1;
            }
        }

        HashSet<Document>? stale = null;
        long nodes = 0;
        foreach (Document d in documents.Keys)
        {
            nodes += d.NodeCount;
        }

        if (documents.Count > KeptOwnerDocuments && (documents.Count > MaxOwnerDocuments || nodes > MaxOwnerNodes))
        {
            var byRules = new List<KeyValuePair<Document, int>>(documents);
            byRules.Sort((x, y) => y.Value.CompareTo(x.Value));
            stale = new HashSet<Document>(ReferenceEqualityComparer.Instance);
            for (int i = KeptOwnerDocuments; i < byRules.Count; i++)
            {
                stale.Add(byRules[i].Key);
            }
        }

        _stale = stale;
        _db.Layers = new LayerTree(before.Layers);
        _candidates = [];
        for (int i = 0; i < before.Segments.Count; i++)
        {
            GatherSegment s = before.Segments[i];
            if (s.Reusable && (s.Owner.Document is not { } d || stale is null || !stale.Contains(d)))
            {
                if (!_candidates.TryGetValue(s.Key, out Queue<int>? places))
                {
                    _candidates[s.Key] = places = new Queue<int>(1);
                }

                places.Enqueue(i);
            }
        }

        // What is there so far is the shared user-agent rules, which the earlier list starts with too.
        _taking = before.Rules;
        _taken = _db.Rules.Count;
        _db.MediaAnswers.EnsureCapacity(before.MediaAnswers.Count);
        _db.NextRuleId = Math.Max(_db.NextRuleId, before.NextRuleId);
        _db.NextSlot = before.NextSlot;
        _db.ContinueConditions(before.ConditionCount);
    }

    private bool TryReuse(SegmentKey key, Node owner)
    {
        if (_candidates is null || !_candidates.TryGetValue(key, out Queue<int>? places))
        {
            return false;
        }

        while (places.TryPeek(out int passed) && passed <= _lastReused)
        {
            places.Dequeue();
        }

        if (!places.TryPeek(out int place))
        {
            return false;
        }

        GatherSegment s = _before!.Segments[place];
        if (PassesCopies(place, s.Rules.Length))
        {
            _declined += s.Rules.Length;
            return false;
        }

        if (_sheetCount + Uncounted(s) > _opts.MaxSheets || !CanReplay(s, key.Layer, s.Rules.Length))
        {
            return false;
        }

        foreach ((string url, Stylesheet sheet) in s.Imports)
        {
            if (!ReferenceEquals(Fetch(url, null, quiet: true), sheet))
            {
                return false;
            }
        }

        places.Dequeue();
        _lastReused = place;
        _db.Layers.Replay(s.Layers);
        Take(s.Rules);
        foreach ((Stylesheet sheet, string? url, bool isImport) in s.Sheets)
        {
            _db.Sheets.Add(new StyleSheetInfo(sheet, key.Origin, owner, url, isImport));
            Admit(sheet, url);
            if (key.Origin != StyleOrigin.UserAgent)
            {
                _cssLength += sheet.Measure().Length;
            }
        }

        Replay(s, owner);
        AddSegment(s);
        _reusedFrom.Add(place);
        return true;
    }

    private bool CanReplay(GatherSegment s, int layer, int rules) =>
        !(RulesSoFar + rules > _opts.MaxRules
            || _db.KeyframeEntries.Count + s.Keyframes.Count > _opts.MaxRules || _db.CounterStyleEntries.Count + s.CounterStyles.Count > _opts.MaxRules
            || (s.Imports.Count > 0 && (_importsExhausted || _importedLength + s.ImportedLength > ImportedLengthLimit))
            || (s.NestedLength > 0 && (_nestedLimitReported || _nestedLength + s.NestedLength > NestedBudget))
            || s.LayerPath != _db.Layers.PathOf(layer) || !_db.Layers.CanReplay(s.Layers, _opts.MaxLayers));

    // What a segment taken over gives the database besides its rules and sheets.
    private void Replay(GatherSegment s, Node owner)
    {
        _nestedLength += s.NestedLength;
        foreach (StyleDiagnostic d in s.Diagnostics)
        {
            if (_db.Diagnostics.Count < MaxDiagnostics)
            {
                _db.Diagnostics.Add(d);
            }
        }

        foreach (KeyframeEntry e in s.Keyframes)
        {
            _db.KeyframeEntries.Add(e.At(_db.KeyframeEntries.Count, owner));
        }

        foreach (CounterStyleEntry e in s.CounterStyles)
        {
            _db.CounterStyleEntries.Add(e.At(_db.CounterStyleEntries.Count, owner));
        }

        _db.PropertyEntries.AddRange(s.Properties);

        // The queries answer as they did (PrepareReuse checked), so the answers are copied, not worked out again.
        foreach (MediaQueryList query in s.Queries)
        {
            if (_before!.MediaAnswers.TryGetValue(query, out bool answer))
            {
                _db.MediaAnswers[query] = answer;
            }
        }

        foreach ((string key, SelectorList list) in s.ScopedPreludes ?? [])
        {
            _db.ScopedPreludes[key] = list;
        }

        _db.HasContainerRules |= s.HasContainerRules;
        _db.HasContainerCustomReaders |= s.HasContainerCustomReaders;
        _db.ContainersCountTree |= s.ContainersCountTree;
        _importedLength += s.ImportedLength;
    }

    // Segments are taken over in order, so taking the one at a place gives up those before it. Where those are further copies of sheets this
    // gather has applied already, the sheets may well come again: a page that gains a sheet between two runs of the same links would flatten
    // the whole second run again for one small sheet. The small one is flattened instead. What is flattened that way is held to what would
    // be given up, so that it costs little more when the copies are gone.
    private bool PassesCopies(int place, int segmentRules)
    {
        int passed = 0;
        for (int i = _lastReused + 1; i < place; i++)
        {
            GatherSegment s = _before!.Segments[i];
            if (s.Reusable && s.Sheets.Count > 0 && _counted.Contains((s.Sheets[0].Sheet, s.Sheets[0].Url))
                && (passed += s.Rules.Length) > _declined + segmentRules)
            {
                return true;
            }
        }

        return false;
    }

    private int Uncounted(GatherSegment s)
    {
        int n = 0;
        foreach ((Stylesheet sheet, string? url, _) in s.Sheets)
        {
            n += _counted.Contains((sheet, url)) ? 0 : 1;
        }

        return n;
    }

    private void BuildOrder()
    {
        _db.OrderBase = new long[_db.NextSlot];
        for (int i = 0; i < _db.Segments.Count; i++)
        {
            _db.OrderBase[_db.Segments[i].Slot] = _orderBases[i];
        }
    }

    // What the earlier gather parsed of one sheet, for flattening it again.
    private EarlierRules? EarlierFor(Stylesheet sheet)
    {
        if (_before is null || _before.Quirks != _db.Quirks || _userAgentOnly)
        {
            return null;
        }

        if (_earlier is null)
        {
            _earlier = new Dictionary<Stylesheet, EarlierRules>(ReferenceEqualityComparer.Instance);
            var segments = new Dictionary<Stylesheet, List<GatherSegment>>(ReferenceEqualityComparer.Instance);
            foreach (GatherSegment s in _before.Segments)
            {
                foreach ((Stylesheet of, _, _) in s.Sheets)
                {
                    if (!segments.TryGetValue(of, out List<GatherSegment>? list))
                    {
                        segments[of] = list = new List<GatherSegment>(1);
                    }

                    list.Add(s);
                }
            }

            _segmentsBySheet = segments;
        }

        if (!_earlier.TryGetValue(sheet, out EarlierRules? found))
        {
            if (!_segmentsBySheet!.TryGetValue(sheet, out List<GatherSegment>? list))
            {
                return null;
            }

            _earlier[sheet] = found = new EarlierRules(list);
        }

        return found;
    }

    private Dictionary<Stylesheet, List<GatherSegment>>? _segmentsBySheet;

    /// <summary>
    /// The rules that are not common to the earlier gather and this one in the same order (see <see cref="RuleChanges"/>), found from the
    /// sheets that came and went; null when no sheet was taken over, so the whole lists have to be compared.
    /// </summary>
    public RuleChanges? Changes { get; private set; }

    // The rules that left the database and those that came to it, when most of it was taken over from the earlier one.
    private (List<StyleRule> Leaving, List<GatherSegment> Coming, Dictionary<StyleRule, StyleRule> Kept)? Difference()
    {
        // Anchors of rules that left stay in their list, so the indexes start over once those are most of it.
        if (_lastReused < 0 || _before!.FocusAnchors!.Count > (2 * _before.FocusAnchorIndex!.Count) + 256)
        {
            return null;
        }

        var leaving = new List<StyleRule>();
        var coming = new List<GatherSegment>();
        var removed = new List<StyleRule>();
        var added = new List<StyleRule>();
        var oldRun = new List<StyleRule>();
        var newRun = new List<StyleRule>();
        var replaced = new Dictionary<StyleRule, StyleRule>();
        int next = 0, fresh = 0;
        for (int i = 0; i <= _db.Segments.Count; i++)
        {
            bool end = i == _db.Segments.Count;
            if (!end && _reusedFrom[i] < 0)
            {
                coming.Add(_db.Segments[i]);
                newRun.AddRange(_db.Segments[i].Rules);
                fresh += _db.Segments[i].Rules.Length;
                continue;
            }

            Successor? successor = null;
            if (!end)
            {
                _successors.TryGetValue(i, out successor);
            }

            int upTo = end ? _before!.Segments.Count : _reusedFrom[i];
            for (; next < upTo; next++)
            {
                oldRun.AddRange(_before!.Segments[next].Rules);
            }

            next = upTo + 1;
            if (oldRun.Count > 0 || newRun.Count > 0)
            {
                RuleChanges between = RuleChanges.Between(oldRun, newRun);
                removed.AddRange(between.Removed);
                added.AddRange(between.Added);
                leaving.AddRange(oldRun);
                oldRun.Clear();
                newRun.Clear();
            }

            if (successor is not null)
            {
                coming.Add(_db.Segments[i]);
                removed.AddRange(successor.Removed);
                added.AddRange(successor.Added);
                leaving.AddRange(successor.Removed);
                fresh += successor.Added.Length;
                foreach ((StyleRule earlier, StyleRule now) in successor.Kept)
                {
                    replaced.Add(earlier, now);
                }
            }
        }

        Changes = new RuleChanges(removed, added);

        // Sheets are taken over in the order they were in, so one that moved forward takes the ones it passed with it: with a page that
        // links one sheet twice, thousands of rules leave and come back for one small sheet between them. Comparing the whole lists finds
        // the fewest rules that moved. Where no rule that came says what one that left did, none moved, and reading every rule of the
        // page for that would cost more than the change.
        if (RuleChanges.ShareARule(removed, added))
        {
            RuleChanges whole = RuleChanges.Between(_before!.Rules, _db.Rules);
            if (whole.Removed.Count + whole.Added.Count < removed.Count + added.Count)
            {
                Changes = whole;
            }
        }


        return 2 * (leaving.Count + fresh) > _db.Rules.Count ? null : (leaving, coming, replaced);
    }

    // ---- index ----

    private RuleIndex _all = null!;
    private RuleIndex _dynamic = null!;
    private RuleIndex _nested = null!;
    private RuleIndex _anchorIndex = null!;
    private List<FocusAnchor> _anchors = null!;

    // Set while the indexes are derived from the earlier gather's, which stay as they are for the styles that read them.
    private IndexEdit? _edit;
    private readonly HashSet<RuleIndex> _derived = [];

    private struct RuleFacts
    {
        public bool NestedReach;
        public bool PseudoNestedReach;
        public bool PseudoDynamic;
        public bool Sideways;
    }

    private RuleIndex Touch(ref RuleIndex index)
    {
        if (_edit is not null && !_derived.Contains(index))
        {
            index = index.Derive(_edit);
            _derived.Add(index);
        }

        return index;
    }

    private RuleIndex PseudoIndexOf(string name)
    {
        if (!_db.PseudoIndex.TryGetValue(name, out RuleIndex? index))
        {
            // A new one is not a copy, so an edit that adds to it has nothing to keep.
            _db.PseudoIndex[name] = index = new RuleIndex(_db.Quirks);
            _derived.Add(index);
        }
        else if (_edit is not null && !_derived.Contains(index))
        {
            _db.PseudoIndex[name] = index = Touch(ref index);
        }

        return index;
    }

    // Indexes every rule of one segment, or takes it out while the edit is removing, and says what its rules add to the database's flags.
    private SegmentFacts Index(StyleRule[] rules)
    {
        var facts = new RuleFacts();
        _db.RulesIndexed += rules.Length;
        List<StyleRule>? scopedRules = null;
        foreach (StyleRule r in rules)
        {
            if (IndexRule(r, ref facts))
            {
                (scopedRules ??= []).Add(r);
            }
        }

        return new SegmentFacts(
            StyleEngine.Summarize(rules, 0, new StyleEngine.RuleSummary()), facts.NestedReach, facts.PseudoNestedReach, facts.PseudoDynamic, facts.PseudoDynamic, facts.Sideways,
            scopedRules is null ? [] : [.. scopedRules]);
    }

    // True when the rule belongs in the scoped lists too.
    private bool IndexRule(StyleRule r, ref RuleFacts facts)
    {
        bool isScoped = false;
        SelectorList list = r.Selectors!;
        for (int i = 0; i < list.Count; i++)
        {
            ComplexSelector scoped = list.Items[i];
            isScoped |= r.ScopeRoot != StyleRule.EveryTree && !scoped.Invalid && IsScoped(scoped);

            if (list.HasPseudoElement(i))
            {
                // Only a plain ::before, ::after, ::marker, ::selection, ::placeholder or range slider part (or a browser's name for it)
                // as the last simple selector gets a style here.
                Simple[] parts = list.Items[i].Compounds[^1].Parts;

                // ::scroll-marker and ::scroll-marker-group take pseudo-classes after them (::scroll-marker:target-current, CSS Overflow 5 section 3.3.1); they are matched against the part or its
                // originating element, so the rule is filed under the pseudo-element before them.
                int end = parts.Length;
                while (end > 1 && parts[end - 1].Kind is SimpleKind.PseudoClass or SimpleKind.Logical)
                {
                    end--;
                }

                // The scrollbar pseudo-classes read the state given with the box, and the rule is filed under the pseudo-element too.
                bool dynamicRule = r.Dynamic;
                if (end < parts.Length && parts[end - 1] is { Kind: SimpleKind.PseudoElement } trailed
                    && (trailed.Name is "scroll-marker" or "scroll-marker-group" or "scroll-button" or "view-transition" || PseudoNames.IsNamedViewTransition(trailed.Name) || PseudoNames.IsScrollbarName(trailed.Name) || trailed.Name == "details-content"))
                {
                    // The :enabled and :disabled after ::scroll-button() read the host's disabled set, which the live path keeps per button. They
                    // need no restyle pass, so a rule that reads nothing else (the user-agent rule for a disabled button) is not interaction-dependent.
                    dynamicRule = r.Dynamic && (trailed.Name != "scroll-button" || ReadsOtherState(list.Items[i], end));
                    parts = parts[..end];
                }

                if (parts.Length > 0 && parts[^1].Kind == SimpleKind.PseudoElement)
                {
                    foreach (string pn in PseudoNames.Canonicals(parts))
                    {
                        PseudoIndexOf(pn).AddSelector(new RuleSel(r, i, list.GetSpecificity(i)), list.GetKey(i));
                        facts.PseudoDynamic |= dynamicRule;
                    }

                    ComplexSelector pseudo = list.Items[i];
                    if (dynamicRule && (pseudo.Deps & StateDeps) != 0)
                    {
                        // An anchor tests the selector alone, without the @scope around the rule.
                        facts.PseudoNestedReach |= r.CssScope is not null || NestedStateReach(pseudo);
                        AddAnchors(r, pseudo, true, ref facts);
                    }
                }

                continue;
            }

            var rs = new RuleSel(r, i, list.GetSpecificity(i));
            SelectorKey key = list.GetKey(i);
            Touch(ref _all).AddSelector(rs, key);
            if (r.Dynamic)
            {
                Touch(ref _dynamic).AddSelector(rs, key);
                ComplexSelector cs = list.Items[i];
                if ((cs.Deps & StateDeps) != 0)
                {

                    if (NestedStateReach(cs, r.CssScope is not null))
                    {
                        facts.NestedReach = true;
                        Touch(ref _nested).AddSelector(rs, key);
                    }

                    AddAnchors(r, cs, false, ref facts);
                }
            }
        }

        return isScoped;
    }

    // The compounds of a selector that read state, each with how far the selector leads from an element that compound matches.
    private void AddAnchors(StyleRule r, ComplexSelector cs, bool pseudo, ref RuleFacts facts)
    {
        for (int j = 0; j < cs.Compounds.Length; j++)
        {
            bool reads = false, within = false, viaHas = false, sideways = false;
            foreach (Simple part in cs.Compounds[j].Parts)
            {
                if ((part.Deps & StateDeps) != 0)
                {
                    reads = true;

                    // :focus-within, :hover, :active and :target-within match an element and all its ancestors, so the
                    // compound can change at the ancestors of the element the state moved to or from.
                    within |= (part.Deps & WithinDeps) != 0;
                    // Focus inside a :has() is read from the ancestors (and, for a sibling combinator inside the
                    // :has(), from the earlier siblings of the ancestors) of the focused element.
                    if ((part.Deps & SelectorDependencies.Has) != 0)
                    {
                        viaHas = true;
                        sideways |= (part.Deps & SelectorDependencies.SiblingCombinator) != 0;
                    }
                }
            }

            if (reads)
            {
                AnchorReach reach = default(AnchorReach).Along(cs, j);
                facts.Sideways |= sideways;
                AddAnchor(r, new FocusAnchor(cs, cs.Compounds[j], reach.Below, reach.Beside, within, viaHas, sideways, reach.MaxDepth, r.ScopeRoot >= 0 ? r.ScopeRoot : -1, pseudo));
                if (r.CssScope is null)
                {
                    AddArgumentAnchors(r, cs, cs.Compounds[j], reach, pseudo);
                }
            }
        }
    }

    // 'a:hover b' inside :is(), :where() or :not(): the element that 'a:hover' matches is not the one the argument is tested on. It is an
    // anchor of its own, which reaches along the argument's combinators and then along those around it.
    private void AddArgumentAnchors(StyleRule r, ComplexSelector selector, Compound compound, AnchorReach around, bool pseudo)
    {
        foreach (Simple part in compound.Parts)
        {
            if (part.Sub is null || part.Kind == SimpleKind.Nth || part.Scope == ScopeKind.HostContext || (part.Kind == SimpleKind.Logical && part.Logical == LogicalKind.Has))
            {
                continue;
            }

            foreach (ComplexSelector item in part.Sub.Items)
            {
                if ((item.Deps & StateDeps) == 0)
                {
                    continue;
                }

                for (int j = 0; j < item.Compounds.Length; j++)
                {
                    bool reads = false, within = false;
                    foreach (Simple inner in item.Compounds[j].Parts)
                    {
                        reads |= (inner.Deps & StateDeps) != 0;
                        within |= (inner.Deps & WithinDeps) != 0;
                    }

                    if (!reads)
                    {
                        continue;
                    }

                    AnchorReach reach = around.Along(item, j);

                    // The argument's subject is the element the compound around it is tested on, which has its anchor.
                    if (j < item.Compounds.Length - 1)
                    {
                        AddAnchor(r, new FocusAnchor(selector, item.Compounds[j], reach.Below, reach.Beside, within, MaxDepth: reach.MaxDepth, ScopeRoot: r.ScopeRoot >= 0 ? r.ScopeRoot : -1, Pseudo: pseudo));
                    }

                    AddArgumentAnchors(r, selector, item.Compounds[j], reach, pseudo);
                }
            }
        }
    }

    private void AddAnchor(StyleRule r, FocusAnchor anchor)
    {
        int at = -1;
        if (_edit is not { Removing: true })
        {
            at = _anchors.Count;
            _anchors.Add(anchor with { Subject = SubjectOf(anchor.Selector) });
        }

        Touch(ref _anchorIndex).Add(new RuleSel(r, at, default), CompoundKey(anchor.Compound));
    }

    // What an element must have to be the selector's subject. The compound before ::slotted() or ::part() is another element's.
    private static SelectorKey SubjectOf(ComplexSelector selector)
    {
        Compound subject = selector.Compounds[^1];
        foreach (Simple part in subject.Parts)
        {
            if (part.Kind == SimpleKind.PseudoElement && part.Name is "slotted" or "part")
            {
                return default;
            }
        }

        return SelectorKey.Of(subject);
    }

    // Where combinators lead from an element: below it, to its later siblings, and how many levels down.
    private readonly record struct AnchorReach(bool Below, bool Beside, bool Deep, int Children)
    {
        public int MaxDepth => Deep ? int.MaxValue : Children;

        public AnchorReach Along(ComplexSelector selector, int from)
        {
            (bool below, bool beside, bool deep, int children) = this;
            for (int k = from; k < selector.Combs.Length; k++)
            {
                Combinator c = selector.Combs[k];
                below |= c is Combinator.Descendant or Combinator.Child;
                beside |= c is Combinator.NextSibling or Combinator.SubsequentSibling;
                deep |= c is not (Combinator.Child or Combinator.NextSibling or Combinator.SubsequentSibling);
                children += c == Combinator.Child ? 1 : 0;
            }

            return new(below, beside, deep, children);
        }
    }

    private void BuildIndexes()
    {
        RuleDatabase? sh = _db.Shared;
        if (_userAgentOnly)
        {
            NewIndexes(null);
            var agent = new RuleFacts();
            var engine = new RuleFacts();
            foreach (StyleRule r in _db.Rules)
            {
                IndexRule(r, ref r.Origin == StyleOrigin.UserAgent ? ref agent : ref engine);
            }

            _db.StateNestedReach = agent.NestedReach || engine.NestedReach;
            _db.PseudoNestedReach = agent.PseudoNestedReach || engine.PseudoNestedReach;
            // The only state a user-agent pseudo-element rule reads is whether a placeholder is shown (a value the host changes), which
            // no consumer of HasInteractivePseudoElementRules (generated content in the accessibility tree) reads. A cached
            // pseudo-element style still follows it (PseudoAnyDynamic).
            _db.PseudoElementDynamic = engine.PseudoDynamic;
            _db.PseudoAnyDynamic = agent.PseudoDynamic || engine.PseudoDynamic;
            _db.HasSidewaysFocus = agent.Sideways || engine.Sideways;
        }
        else
        {
            if (Difference() is var (leaving, coming, replaced))
            {
                DeriveIndexes(leaving, coming, replaced);
            }
            else
            {
                NewIndexes(sh);
                foreach (GatherSegment s in _db.Segments)
                {
                    // A segment taken over keeps what was found when it was made.
                    SegmentFacts facts = Index(s.Rules);
                    if (ReferenceEquals(s.Facts, SegmentFacts.None))
                    {
                        s.Facts = facts;
                    }
                }
            }

            AddFacts();
        }

        _db.Index = _all;
        _db.DynamicIndex = _dynamic;
        _db.NestedReachIndex = _nested;
        _db.FocusAnchors = _anchors;
        _db.FocusAnchorIndex = _anchorIndex;
        _db.Layers.Signatures(_db.LayerSignatures);
    }

    private void NewIndexes(RuleDatabase? sh)
    {
        _all = new RuleIndex(_db.Quirks, sh?.Index, _before?.Index);
        _dynamic = new RuleIndex(_db.Quirks, sh?.DynamicIndex, _before?.DynamicIndex);
        _nested = new RuleIndex(_db.Quirks, sh?.NestedReachIndex);
        _anchorIndex = new RuleIndex(_db.Quirks, sh?.FocusAnchorIndex);
        _anchors = sh is null ? [] : [.. sh.FocusAnchors!];
        if (sh is not null)
        {
            foreach (KeyValuePair<string, RuleIndex> kv in sh.PseudoIndex)
            {
                _db.PseudoIndex[kv.Key] = new RuleIndex(_db.Quirks, kv.Value);
            }
        }
    }

    private void DeriveIndexes(List<StyleRule> leaving, List<GatherSegment> coming, Dictionary<StyleRule, StyleRule> replaced)
    {
        RuleDatabase before = _before!;
        _all = before.Index;
        _dynamic = before.DynamicIndex;
        _nested = before.NestedReachIndex;
        _anchorIndex = before.FocusAnchorIndex!;
        _anchors = before.FocusAnchors!;
        foreach (KeyValuePair<string, RuleIndex> kv in before.PseudoIndex)
        {
            _db.PseudoIndex[kv.Key] = kv.Value;
        }

        var gone = new HashSet<StyleRule>(leaving);
        var added = new List<(GatherSegment Segment, StyleRule[] Rules, Successor? Successor)>(coming.Count);
        foreach (GatherSegment s in coming)
        {
            Successor? successor = null;
            foreach ((int at, Successor candidate) in _successors)
            {
                if (ReferenceEquals(_db.Segments[at], s))
                {
                    successor = candidate;
                    break;
                }
            }

            added.Add((s, successor?.Added ?? s.Rules, successor));
        }

        // Nothing came or went: the indexes and the map are the earlier ones.
        if (gone.Count == 0 && replaced.Count == 0 && added.TrueForAll(a => a.Rules.Length == 0))
        {
            _db.ShareInvalidation(before);
        }

        _edit = new IndexEdit(gone, _db);
        var facts = new RuleFacts();
        foreach (StyleRule r in leaving)
        {
            IndexRule(r, ref facts);
        }

        _edit.Removing = false;
        if (replaced.Count > 0)
        {
            var byNumber = new Replacements(replaced);
            Touch(ref _all).Substitute(byNumber);
            Touch(ref _dynamic).Substitute(byNumber);
            Touch(ref _nested).Substitute(byNumber);
            Touch(ref _anchorIndex).Substitute(byNumber);
            foreach (string name in _db.PseudoIndex.Keys.ToArray())
            {
                PseudoIndexOf(name).Substitute(byNumber);
            }
        }

        if (added.Exists(a => a.Rules.Length > 0))
        {
            // The rules that came add few, so the copy has their room from the start.
            var anchors = new List<FocusAnchor>(_anchors.Count + (_anchors.Count >> 4) + 4);
            anchors.AddRange(_anchors);
            _anchors = anchors;
        }

        foreach ((GatherSegment s, StyleRule[] rules, Successor? successor) in added)
        {
            SegmentFacts found = Index(rules);
            s.Facts = successor is null ? found : Carried(successor, s.Rules, found);
        }

        _edit.Finish();
        foreach ((string name, RuleIndex index) in _db.PseudoIndex)
        {
            // A gather of the same sheets would have no index for a pseudo-element no rule names.
            if (index.Count == 0)
            {
                _db.PseudoIndex.Remove(name);
            }
        }
    }

    // The facts of a segment that took rules over: those of the added rules, with what the earlier segment found. A flag a removed rule set
    // stays set, which only costs a restyle some looking.
    private static SegmentFacts Carried(Successor successor, StyleRule[] rules, SegmentFacts added)
    {
        SegmentFacts before = successor.Earlier.Facts;
        var scoped = new List<StyleRule>(added.Scoped);
        foreach (StyleRule r in before.Scoped)
        {
            if (successor.Kept.TryGetValue(r, out StyleRule? now))
            {
                scoped.Add(now);
            }
            else if (successor.Shared && !successor.Removed.Contains(r))
            {
                scoped.Add(r);
            }
        }

        // The scoped lists are read in cascade order.
        scoped.Sort(static (a, b) => a.Order.CompareTo(b.Order));
        return new SegmentFacts(
            StyleEngine.Summarize(rules, 0, new StyleEngine.RuleSummary()), before.StateNestedReach || added.StateNestedReach, before.PseudoNestedReach || added.PseudoNestedReach,
            before.PseudoElementDynamic || added.PseudoElementDynamic, before.PseudoAnyDynamic || added.PseudoAnyDynamic,
            before.SidewaysFocus || added.SidewaysFocus, [.. scoped]);
    }

    // The flags and the scoped lists of the database, from the shared rules and each segment's.
    private void AddFacts()
    {
        RuleDatabase? sh = _db.Shared;
        StyleEngine.RuleSummary summary = sh?.Summary?.Clone() ?? new StyleEngine.RuleSummary();
        _db.StateNestedReach = sh?.StateNestedReach ?? false;
        _db.PseudoNestedReach = sh?.PseudoNestedReach ?? false;
        _db.PseudoElementDynamic = sh?.PseudoElementDynamic ?? false;
        _db.PseudoAnyDynamic = sh?.PseudoAnyDynamic ?? false;
        _db.HasSidewaysFocus = sh?.HasSidewaysFocus ?? false;
        foreach (GatherSegment s in _db.Segments)
        {
            SegmentFacts facts = s.Facts;
            summary.Add(facts.Summary);
            _db.StateNestedReach |= facts.StateNestedReach;
            _db.PseudoNestedReach |= facts.PseudoNestedReach;
            _db.PseudoElementDynamic |= facts.PseudoElementDynamic;
            _db.PseudoAnyDynamic |= facts.PseudoAnyDynamic;
            _db.HasSidewaysFocus |= facts.SidewaysFocus;
            foreach (StyleRule r in facts.Scoped)
            {
                SelectorList list = r.Selectors!;
                for (int i = 0; i < list.Count; i++)
                {
                    if (!list.Items[i].Invalid)
                    {
                        AddScoped(r, i, list, list.Items[i]);
                    }
                }
            }
        }

        _db.Summary = summary;
    }

    private static bool IsScoped(ComplexSelector cs)
    {
        Compound last = cs.Compounds[^1];
        return last.Slotted is not null || last.Part is not null || cs.SubjectMentionsHost;
    }

    // Files a selector of a style sheet in the scoped lists: those the rightmost-key index cannot serve because the element they
    // style is not the one their rightmost compound matches (::slotted() and ::part()), or because the element is the featureless host.
    private void AddScoped(StyleRule r, int i, SelectorList list, ComplexSelector cs)
    {
        if (r.Dynamic && (cs.SubjectMentionsHost || cs.Compounds[^1].Slotted is not null || cs.Compounds[^1].Part is not null))
        {
            _db.HasDynamicScoped = true;
        }

        Compound last = cs.Compounds[^1];
        var rs = new RuleSel(r, i, list.GetSpecificity(i));
        Simple? target = last.Slotted ?? last.Part;
        if (target is null)
        {
            if (cs.SubjectMentionsHost && !cs.HasPseudoElement)
            {
                AddTo(_db.HostRules, r.ScopeRoot, rs);
            }

            return;
        }

        Simple[] tailParts = WithoutScrollbarState(last.Parts);
        Simple tail = tailParts[^1];
        bool pseudoAfter = tail.Kind == SimpleKind.PseudoElement && !ReferenceEquals(tail, target);
        IReadOnlyList<string> tailNames = pseudoAfter ? PseudoNames.Canonicals(tailParts) : [];
        if (!pseudoAfter)
        {
            AddTo(target.Scope == ScopeKind.Slotted ? _db.SlottedRules : _db.PartRules, r.ScopeRoot, rs);
        }
        else
        {
            foreach (string pn in tailNames)
            {
                var key = (target.Scope == ScopeKind.Slotted ? r.ScopeRoot : -1000 - r.ScopeRoot, pn);
                if (!_db.ScopedPseudoRules.TryGetValue(key, out List<RuleSel>? l))
                {
                    _db.ScopedPseudoRules[key] = l = [];
                }

                l.Add(rs);
            }
        }

        _db.HasScopedRules = true;
    }

    // The parts up to a scrollbar pseudo-element, without the pseudo-classes written after it; any other compound as it is.
    private static Simple[] WithoutScrollbarState(Simple[] parts)
    {
        int end = parts.Length;
        while (end > 1 && parts[end - 1].Kind is SimpleKind.PseudoClass or SimpleKind.Logical)
        {
            end--;
        }

        return end < parts.Length && parts[end - 1] is { Kind: SimpleKind.PseudoElement } p && PseudoNames.IsScrollbarName(p.Name) ? parts[..end] : parts;
    }

    private static void AddTo(Dictionary<int, List<RuleSel>> map, int root, RuleSel rs)
    {
        if (!map.TryGetValue(root, out List<RuleSel>? l))
        {
            map[root] = l = [];
        }

        l.Add(rs);
    }

    // True when a selector ending in ::scroll-button() followed by pseudo-classes reads state beyond a trailing :enabled or :disabled.
    private static bool ReadsOtherState(ComplexSelector cs, int end)
    {
        for (int c = 0; c < cs.Compounds.Length; c++)
        {
            Simple[] parts = cs.Compounds[c].Parts;
            bool last = c == cs.Compounds.Length - 1;
            for (int k = 0; k < parts.Length; k++)
            {
                if (last && k >= end && parts[k] is { Kind: SimpleKind.PseudoClass, Pseudo: PseudoKind.Enabled or PseudoKind.Disabled })
                {
                    continue;
                }

                if ((parts[k].Deps & StateDeps) != 0)
                {
                    return true;
                }
            }
        }

        return false;
    }

    // The state a rule can read that is not in the document's attributes: interaction state, and form state scripts and users change.
    internal const SelectorDependencies StateDeps =
        SelectorDependencies.Hover | SelectorDependencies.Active | SelectorDependencies.Focus | SelectorDependencies.FocusWithin | SelectorDependencies.Target | SelectorDependencies.ScriptFormState | SelectorDependencies.HostState;

    // The state that matches an element and its ancestors.
    private const SelectorDependencies WithinDeps =
        SelectorDependencies.FocusWithin | SelectorDependencies.Hover | SelectorDependencies.Active | SelectorDependencies.Target;

    // True when the anchors cannot find the elements a state change moves, so that it has to test every element: state inside the argument
    // of :host-context() (the element tested, the host, is not on the chain the state moved along), of :nth-*(of) (the positions of other
    // siblings move), or of a logical argument with a combinator inside :has() or in a rule under @scope. Other logical arguments have anchors of their own.
    private static bool NestedStateReach(ComplexSelector cs, bool inHas = false)
    {
        foreach (Compound c in cs.Compounds)
        {
            foreach (Simple part in c.Parts)
            {
                if (part.Sub is null)
                {
                    continue;
                }

                bool isHas = part.Kind == SimpleKind.Logical && part.Logical == LogicalKind.Has;
                foreach (ComplexSelector item in part.Sub.Items)
                {
                    if ((item.Deps & StateDeps) == 0)
                    {
                        continue;
                    }

                    if (!isHas && (part.Kind == SimpleKind.Nth || part.Scope == ScopeKind.HostContext
                        || (item.Deps & SelectorDependencies.Has) != 0 || (inHas && item.Compounds.Length > 1)))
                    {
                        return true;
                    }

                    if (NestedStateReach(item, inHas || isHas))
                    {
                        return true;
                    }
                }
            }
        }

        return false;
    }

    // The bucket key of a compound, chosen as the parser chooses the key of a selector's rightmost compound: id, else class, else type.
    private static SelectorKey CompoundKey(Compound compound)
    {
        SelectorKey key = default;
        foreach (Simple p in compound.Parts)
        {
            if (p.Kind == SimpleKind.Id)
            {
                return new SelectorKey(SelectorKeyKind.Id, p.Name);
            }

            if (p.Kind == SimpleKind.Class && key.Kind != SelectorKeyKind.Class)
            {
                key = new SelectorKey(SelectorKeyKind.Class, p.Name);
            }
            else if (p.Kind == SimpleKind.Type && !p.IsUniversal && key.Kind == SelectorKeyKind.None)
            {
                key = new SelectorKey(SelectorKeyKind.Tag, p.LowerName);
            }
        }

        return key;
    }
}

/// <summary>The flattened, indexed user-agent rules of each compatibility mode and scripting answer, built on first use and immutable afterwards, so any number of documents and threads share them.</summary>
internal static class SharedUserAgentRules
{
    private static readonly Lazy<RuleDatabase> Standard = Make(false, false, false);
    private static readonly Lazy<RuleDatabase> Quirks = Make(true, false, false);
    private static readonly Lazy<RuleDatabase> Xml = Make(false, false, true);
    private static readonly Lazy<RuleDatabase> StandardScripting = Make(false, true, false);
    private static readonly Lazy<RuleDatabase> QuirksScripting = Make(true, true, false);
    private static readonly Lazy<RuleDatabase> XmlScripting = Make(false, true, true);

    /// <param name="quirks">Whether the document is in quirks mode.</param>
    /// <param name="scripting">Whether <c>@media (scripting)</c> matches.</param>
    /// <param name="xml">Whether the document is an XML one, which is never in quirks mode.</param>
    public static RuleDatabase For(bool quirks, bool scripting, bool xml) =>
        (xml ? (scripting ? XmlScripting : Xml) : scripting ? (quirks ? QuirksScripting : StandardScripting) : (quirks ? Quirks : Standard)).Value;

    private static Lazy<RuleDatabase> Make(bool quirks, bool scripting, bool xml) => new(() => Build(quirks, scripting, xml), LazyThreadSafetyMode.ExecutionAndPublication);

    private static RuleDatabase Build(bool quirks, bool scripting, bool xml)
    {
        StyleContext context = scripting ? StyleContext.Default.WithMedia(MediaFeatures.Default with { Scripting = "enabled" }) : StyleContext.Default;
        return new RuleGatherer(Document.Parse(quirks ? string.Empty : "<!doctype html>"), context, new StyleSourceOptions(), default) { XmlUserAgent = xml }.BuildUserAgentOnly();
    }

    // A renderer has at most a default sheet, a form theme and a quirks sheet.
    public const int MaxEngineSheets = 3;

    // Bounds what a host that makes a validator for every document can fill.
    private const int MaxEngineSets = 64;

    private readonly record struct EngineKey(bool Quirks, bool Xml, DeclarationValidator? Validator, Stylesheet First, Stylesheet? Second, Stylesheet? Third);

    // Under one key, one entry for each set of answers to the sheets' media conditions; replaced whole under the lock, read without it.
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<EngineKey, RuleDatabase[]> EngineSets = new();
    private static readonly Lock EngineLock = new();
    private static int s_engineSets;

    /// <summary>The user-agent rules with the first <paramref name="count"/> of <paramref name="sheets"/> after them, or null when no more are kept.</summary>
    public static RuleDatabase? With(bool quirks, bool xml, MediaFeatures media, DeclarationValidator? validator, IReadOnlyList<Stylesheet> sheets, int count)
    {
        var key = new EngineKey(quirks, xml, validator, sheets[0], count > 1 ? sheets[1] : null, count > 2 ? sheets[2] : null);
        if (Find(key, media) is { } kept)
        {
            return kept;
        }

        lock (EngineLock)
        {
            if (Find(key, media) is { } raced)
            {
                return raced;
            }

            if (s_engineSets >= MaxEngineSets)
            {
                return null;
            }

            var options = new StyleSourceOptions { DeclarationValidator = validator };
            var gatherer = new RuleGatherer(Document.Parse(quirks ? string.Empty : "<!doctype html>"), StyleContext.Default.WithMedia(media), options, default) { XmlUserAgent = xml };
            RuleDatabase built = gatherer.BuildUserAgentOnly(sheets, count);
            EngineSets[key] = EngineSets.TryGetValue(key, out RuleDatabase[]? others) ? [.. others, built] : [built];
            s_engineSets++;
            return built;
        }
    }

    private static RuleDatabase? Find(EngineKey key, MediaFeatures media)
    {
        if (EngineSets.TryGetValue(key, out RuleDatabase[]? sets))
        {
            foreach (RuleDatabase set in sets)
            {
                if (set.AnswersAlike(media))
                {
                    return set;
                }
            }
        }

        return null;
    }
}

using System.Collections.Generic;
using System.Threading;

namespace RecursiveAI.OneHtml.Dom;

/// <summary>
/// Side tables of one snapshot, each built on first use from the immutable arena. A table is complete before it is
/// published (compare-exchange of a reference), so any number of threads can use them; two threads that race build the
/// table twice and one result is kept.
/// </summary>
internal sealed class DocumentIndex
{
    private readonly Document _doc;
    private IdTable? _ids;
    private SiblingTable? _siblings;
    private SiblingTable? _types;
    private FormTables? _forms;
    private Selectors.AncestorFilter? _ancestors;

    public DocumentIndex(Document doc) => _doc = doc;

    /// <summary>
    /// Takes over the table of ids of <paramref name="previous"/> if it was built: for a snapshot whose nodes are numbered as the earlier one's
    /// and whose elements carry the same ids, so a commit that changed neither costs nothing here.
    /// </summary>
    public void InheritIds(DocumentIndex previous)
    {
        if (previous._ids is { } table)
        {
            Interlocked.CompareExchange(ref _ids, table, null);
        }
    }

    /// <summary>
    /// Takes over the sibling position tables of <paramref name="previous"/> if they were built: for a snapshot that shares the earlier one's node
    /// links (the tables depend on the links and the element names, and nothing else).
    /// </summary>
    public void InheritStructure(DocumentIndex previous)
    {
        if (previous._siblings is { } siblings)
        {
            Interlocked.CompareExchange(ref _siblings, siblings, null);
        }

        if (previous._types is { } types)
        {
            Interlocked.CompareExchange(ref _types, types, null);
        }
    }

    public int FirstWithId(string id)
    {
        if (id.Length == 0)
        {
            return -1;
        }

        return Ids.Head.TryGetValue(id, out int i) ? i : -1;
    }

    /// <summary>Like <see cref="FirstWithId(string)"/> for an id held as a slice of the document text; allocation-free.</summary>
    public int FirstWithId(System.ReadOnlySpan<char> id)
    {
        if (id.Length == 0)
        {
            return -1;
        }

        return Ids.Head.GetAlternateLookup<System.ReadOnlySpan<char>>().TryGetValue(id, out int i) ? i : -1;
    }

    /// <summary>The next element in tree order with the same id as <paramref name="element"/>, or -1.</summary>
    public int NextWithSameId(int element) => Ids.DuplicateNext.TryGetValue(element, out int n) ? n : -1;

    public bool HasDuplicateIds => Ids.DuplicateNext.Count > 0;

    private IdTable Ids => _ids ?? Publish(ref _ids, BuildIds());

    /// <summary>1-based position among the element siblings of each element (0 for non-elements).</summary>
    public SiblingTable Siblings => _siblings ?? Publish(ref _siblings, new SiblingTable(_doc.Arena.Count, false));

    /// <summary>1-based position among the element siblings with the same namespace and name.</summary>
    public SiblingTable Types => _types ?? Publish(ref _types, new SiblingTable(_doc.Arena.Count, true));

    /// <summary>The position of an element among its siblings and how many are counted, from <see cref="Siblings"/> or <see cref="Types"/>.</summary>
    public void SiblingPosition(SiblingTable table, int element, out int position, out int total) => table.Get(_doc.Arena, element, out position, out total);

    public FormTables Forms => _forms ?? Publish(ref _forms, FormTables.Build(_doc));

    /// <summary>Whether <see cref="Forms"/> was built, for tests that count work.</summary>
    public bool HasForms => _forms is not null;

    /// <summary>The names on each element's ancestors, for rejecting descendant selectors early.</summary>
    public Selectors.AncestorFilter Ancestors => _ancestors ?? Publish(ref _ancestors, new Selectors.AncestorFilter(_doc));

    private static T Publish<T>(ref T? field, T built)
        where T : class
    {
        T? existing = Interlocked.CompareExchange(ref field, built, null);
        return existing ?? built;
    }

    private string? _pragma;
    private volatile bool _pragmaDone;

    /// <summary>The pragma-set default language (HTML 4.2.5.3, <c>http-equiv=content-language</c>), or null.</summary>
    public string? PragmaLanguage
    {
        get
        {
            if (!_pragmaDone)
            {
                _pragma = ComputePragma();
                _pragmaDone = true;
            }

            return _pragma;
        }
    }

    private string? ComputePragma()
    {
        Arena a = _doc.Arena;
        for (int i = Node.NextPreorder(a, 0, 0); i >= 0; i = Node.NextPreorder(a, i, 0))
        {
            var n = new Node(_doc, i);
            if (!Selectors.ElementState.IsHtml(n, "meta") || !Selectors.ElementState.LowerEquals(Selectors.ElementState.AttrSpan(n, "http-equiv"), "content-language") || !Selectors.ElementState.Has(n, "content"))
            {
                continue;
            }

            return LanguageOfPragma(Selectors.ElementState.AttrString(n, "content"));
        }

        return null;
    }

    // The language a content-language pragma's value names, or null when it names none or several.
    internal static string? LanguageOfPragma(string content)
    {
        if (content.Contains(',', System.StringComparison.Ordinal))
        {
            return null;
        }

        content = content.Trim(' ', '\t', '\n', '\f', '\r');
        return content.Length == 0 ? null : content;
    }

    private Dictionary<int, IdTable>? _scopeIds;

    /// <summary>The first element with the id in the tree scope whose root is <paramref name="root"/> (a document, fragment or shadow root), or -1.</summary>
    public int FirstWithId(int root, System.ReadOnlySpan<char> id)
    {
        if (root == 0)
        {
            return FirstWithId(id);
        }

        if (id.Length == 0)
        {
            return -1;
        }

        return ScopeIds(root).Head.GetAlternateLookup<System.ReadOnlySpan<char>>().TryGetValue(id, out int i) ? i : -1;
    }

    private IdTable ScopeIds(int root)
    {
        lock (this)
        {
            _scopeIds ??= [];
            if (!_scopeIds.TryGetValue(root, out IdTable? table))
            {
                table = BuildIds(root);
                _scopeIds[root] = table;
            }

            return table;
        }
    }

    private IdTable BuildIds(int rootIndex = 0)
    {
        Arena a = _doc.Arena;
        var head = new Dictionary<string, int>(System.StringComparer.Ordinal);
        var tail = new Dictionary<string, int>(System.StringComparer.Ordinal);
        var dup = new Dictionary<int, int>();
        for (int i = Node.NextPreorder(a, rootIndex, rootIndex); i >= 0; i = Node.NextPreorder(a, i, rootIndex))
        {
            if (a.Kind[i] != (byte)NodeKind.Element)
            {
                continue;
            }

            var n = new Node(_doc, i);
            int at = n.FindAttr(N.Id);
            if (at < 0)
            {
                continue;
            }

            System.ReadOnlySpan<char> v = n.AttrValue(at);
            if (v.Length == 0)
            {
                continue;
            }

            string key = v.ToString();
            if (head.TryAdd(key, i))
            {
                tail[key] = i;
            }
            else
            {
                dup[tail[key]] = i;
                tail[key] = i;
            }
        }

        return new IdTable(head, dup);
    }

    internal sealed class IdTable
    {
        public IdTable(Dictionary<string, int> head, Dictionary<int, int> dup)
        {
            Head = head;
            DuplicateNext = dup;
        }

        public Dictionary<string, int> Head { get; }

        public Dictionary<int, int> DuplicateNext { get; }
    }

    /// <summary>
    /// The 1-based position of each element among its element siblings (or those of its type) and how many are counted; 0 for a node that
    /// is not an element. A parent's children are numbered when one of them is first asked about, and only the stretches of the arena asked
    /// about have room, so a snapshot of a large page that a few selectors count in pays for those. It holds no arrays of a document: each
    /// question brings the arena, whose links are those of every snapshot the table is shared with.
    /// </summary>
    internal sealed class SiblingTable
    {
        private const int PageShift = 8;
        private const int PageLength = 1 << PageShift;

        // The position in the high half, the total in the low; 0 until numbered. Written whole, the same by any thread.
        private readonly long[]?[] _pages;
        private readonly bool _byType;

        [System.ThreadStatic]
        private static Dictionary<long, long>? t_counts;

        public SiblingTable(int count, bool byType)
        {
            _pages = new long[]?[(count >> PageShift) + 1];
            _byType = byType;
        }

        public void Get(Arena a, int element, out int position, out int total)
        {
            long known = Read(element);
            if (known == 0 && a.Kind[element] == (byte)NodeKind.Element && a.Parent[element] is var parent and >= 0)
            {
                Number(a, parent);
                known = Read(element);
            }

            position = (int)(known >> 32);
            total = (int)known;
        }

        private long Read(int node) => Volatile.Read(ref _pages[node >> PageShift]) is { } page ? Volatile.Read(ref page[node & (PageLength - 1)]) : 0;

        private void Write(int node, int position, int total)
        {
            long[]? page = Volatile.Read(ref _pages[node >> PageShift]);
            if (page is null)
            {
                var made = new long[PageLength];
                page = Interlocked.CompareExchange(ref _pages[node >> PageShift], made, null) ?? made;
            }

            Volatile.Write(ref page[node & (PageLength - 1)], ((long)position << 32) | (uint)total);
        }

        private void Number(Arena a, int parent)
        {
            Dictionary<long, long>? counts = _byType ? t_counts ??= [] : null;
            counts?.Clear();
            int all = 0;
            for (int x = a.First[parent]; x >= 0; x = a.Next[x])
            {
                if (a.Kind[x] != (byte)NodeKind.Element)
                {
                    continue;
                }

                all++;
                if (counts is not null)
                {
                    long key = a.TypeKey(x);
                    counts.TryGetValue(key, out long c);
                    counts[key] = c + 1;
                }
            }

            int k = 0;
            for (int x = a.First[parent]; x >= 0; x = a.Next[x])
            {
                if (a.Kind[x] != (byte)NodeKind.Element)
                {
                    continue;
                }

                if (counts is null)
                {
                    Write(x, ++k, all);
                }
                else
                {
                    // The type's count so far in the high half, its total in the low.
                    long key = a.TypeKey(x), seen = counts[key] + (1L << 32);
                    counts[key] = seen;
                    Write(x, (int)(seen >> 32), (int)seen);
                }
            }
        }
    }
}

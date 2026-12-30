using System;
using System.Threading;
using System.Collections.Generic;
using System.Numerics;

namespace RecursiveAI.OneHtml.Css;

/// <summary>
/// The computed styles of generated boxes and highlights, keyed by <see cref="PseudoNames.Key"/>. Most elements have no style for most
/// pseudo-elements, and a page asks about every kind of every element, so the answer "none" is held as one bit per element and kind
/// instead of a dictionary entry. Present styles stay in a dictionary. A second set of bits holds the answer "no box" for generated boxes
/// whose style was never computed. Safe for concurrent use.
/// </summary>
internal sealed class PseudoStyleCache
{
    private const int KindCount = 64;
    private readonly PresentStyles _present = new();
    private readonly long[]?[] _absent = new long[]?[KindCount];
    private readonly long[]?[] _boxless = new long[]?[KindCount];

    // The elements a test of Carry has passed, and what its answers hold for: a later carry under the same need not ask about them again.
    private long[]? _passed;
    private object? _passedFor;

    /// <summary>Whether the key was recorded as generating no box, its style not computed.</summary>
    public bool IsBoxless(long key) => IsSet(_boxless, key);

    /// <summary>Records that the key generates no box. It says nothing about the style, so <see cref="TryGetValue"/> does not answer for it.</summary>
    public void MarkBoxless(long key) => Set(_boxless, key);

    /// <summary>Looks up a key; true when a style or a recorded absence is held, with a null style for the absence.</summary>
    public bool TryGetValue(long key, out ComputedStyle? style)
    {
        if (_present.TryGetValue(key, out ComputedStyle? s))
        {
            style = s;
            return true;
        }

        style = null;
        return IsSet(_absent, key);
    }

    /// <summary>Stores a style (or an absence for null) unless one is already held, and returns what is held.</summary>
    public ComputedStyle? GetOrAdd(long key, ComputedStyle? value)
    {
        if (value is not null)
        {
            return _present.GetOrAdd(key, value);
        }

        if (_present.TryGetValue(key, out ComputedStyle? held))
        {
            return held;
        }

        Set(_absent, key);
        return null;
    }

    /// <summary>
    /// What a view derived from this one's starts with: the entries of the elements <paramref name="distrust"/> (new indices) does not name,
    /// under the new indices. Only for a cache whose entries depend on nothing but the rules, the document and the element's own style.
    /// </summary>
    /// <param name="oldToNew">Where each old element is now, -1 for one that is gone; null when indices are the same.</param>
    /// <param name="distrust">The elements whose entries are left behind.</param>
    /// <param name="keep">A further test of a new index, or null.</param>
    /// <param name="answersFor">What the test's answers depend on, for an element that stays and is not distrusted; null when they are not to be kept.</param>
    public PseudoStyleCache Carry(int[]? oldToNew, IEnumerable<int> distrust, Func<int, bool>? keep, object? answersFor = null)
    {
        var carried = new PseudoStyleCache();
        long[] dropped = [];
        foreach (int element in distrust)
        {
            int w = element >> 6;
            if (w >= dropped.Length)
            {
                Array.Resize(ref dropped, Math.Max(w + 1, dropped.Length * 2));
            }

            dropped[w] |= 1L << (element & 63);
        }

        // Elements mostly move together, a whole stretch by the same distance, so their bits are moved a run at a time.
        List<(int Old, int New, int Count)>? runs = oldToNew is null ? null : RunsOf(oldToNew);

        // The elements the test refuses are dropped too; each is asked about once, however many kinds it has entries of.
        long[] passed = [];
        if (keep is not null)
        {
            if (answersFor is not null && ReferenceEquals(answersFor, _passedFor) && _passed is { } before)
            {
                passed = Moved(before);
            }

            Func<int, bool> test = keep;
            long[] refused = [];
            keep = element =>
            {
                if (Has(passed, element))
                {
                    return true;
                }

                if (Has(refused, element))
                {
                    return false;
                }

                bool answer = test(element);
                Mark(ref answer ? ref passed : ref refused, element);
                return answer;
            };
        }

        carried._present.CarryFrom(_present, oldToNew, dropped, keep);
        CarryBits(_absent, carried._absent);
        CarryBits(_boxless, carried._boxless);
        if (keep is not null && answersFor is not null)
        {
            carried._passed = passed;
            carried._passedFor = answersFor;
        }

        return carried;

        // The bits at the new indices, without the distrusted.
        long[] Moved(long[] words)
        {
            long[] target;
            if (runs is null)
            {
                target = (long[])words.Clone();
            }
            else
            {
                target = new long[words.Length];
                foreach ((int old, int moved, int count) in runs)
                {
                    CopyBits(words, old, ref target, moved, count);
                }
            }

            for (int w = Math.Min(target.Length, dropped.Length) - 1; w >= 0; w--)
            {
                target[w] &= ~dropped[w];
            }

            return target;
        }

        void CarryBits(long[]?[] from, long[]?[] to)
        {
            for (int kind = 0; kind < KindCount; kind++)
            {
                long[]? words = Volatile.Read(ref from[kind]);
                if (words is null)
                {
                    continue;
                }

                long[] target = Moved(words);
                if (keep is not null)
                {
                    for (int w = 0; w < target.Length; w++)
                    {
                        for (ulong bits = (ulong)target[w] & (w < passed.Length ? ~(ulong)passed[w] : ulong.MaxValue); bits != 0; bits &= bits - 1)
                        {
                            if (!keep((w << 6) + BitOperations.TrailingZeroCount(bits)))
                            {
                                target[w] &= ~(long)(bits & (0 - bits));
                            }
                        }
                    }
                }

                to[kind] = target;
            }
        }
    }

    private static bool Has(long[] words, int element) => element >> 6 < words.Length && (words[element >> 6] & (1L << (element & 63))) != 0;

    private static void Mark(ref long[] words, int element)
    {
        if (element >> 6 >= words.Length)
        {
            Array.Resize(ref words, Math.Max((element >> 6) + 1, words.Length * 2));
        }

        words[element >> 6] |= 1L << (element & 63);
    }

    // The stretches of elements that are still there and moved by one distance.
    private static List<(int Old, int New, int Count)> RunsOf(int[] oldToNew)
    {
        var runs = new List<(int, int, int)>();
        for (int i = 0; i < oldToNew.Length;)
        {
            int start = i, moved = oldToNew[i++];
            if (moved < 0)
            {
                continue;
            }

            while (i < oldToNew.Length && oldToNew[i] == moved + (i - start))
            {
                i++;
            }

            runs.Add((start, moved, i - start));
        }

        return runs;
    }

    // Sets in the target, from bit `at` on, the bits set in `count` bits of the source from bit `from` on. The target grows to hold them.
    private static void CopyBits(long[] source, long from, ref long[] target, long at, long count)
    {
        count = Math.Min(count, ((long)source.Length << 6) - from);
        while (count > 0)
        {
            int down = (int)(from & 63), up = (int)(at & 63);
            int n = (int)Math.Min(count, 64 - Math.Max(down, up));
            ulong bits = ((ulong)Volatile.Read(ref source[from >> 6]) >> down) & (ulong.MaxValue >> (64 - n));
            if (bits != 0)
            {
                int w = (int)(at >> 6);
                if (w >= target.Length)
                {
                    Array.Resize(ref target, Math.Max(w + 1, target.Length * 2));
                }

                target[w] |= (long)(bits << up);
            }

            from += n;
            at += n;
            count -= n;
        }
    }

    /// <summary>The styles held, by key.</summary>
    public IEnumerable<KeyValuePair<long, ComputedStyle>> Present => _present;

    /// <summary>The keys held as having no style.</summary>
    public IEnumerable<long> Absent => KeysOf(_absent);

    /// <summary>The keys held as generating no box.</summary>
    public IEnumerable<long> Boxless => KeysOf(_boxless);

    private static IEnumerable<long> KeysOf(long[]?[] sets)
    {
        for (int kind = 0; kind < KindCount; kind++)
        {
            long[]? words = Volatile.Read(ref sets[kind]);
            for (int w = 0; words is not null && w < words.Length; w++)
            {
                for (ulong bits = (ulong)Volatile.Read(ref words[w]); bits != 0; bits &= bits - 1)
                {
                    yield return ((((long)w << 6) + BitOperations.TrailingZeroCount(bits)) << 6) | (uint)kind;
                }
            }
        }
    }

    private static bool IsSet(long[]?[] sets, long key)
    {
        long[]? words = Volatile.Read(ref sets[(int)(key & (KindCount - 1))]);
        long element = key >> 6;
        long w = element >> 6;
        return words is not null && w < words.Length && (Volatile.Read(ref words[w]) & (1L << (int)(element & 63))) != 0;
    }

    private static void Set(long[]?[] sets, long key)
    {
        int kind = (int)(key & (KindCount - 1));
        long element = key >> 6;
        int w = checked((int)(element >> 6));
        while (true)
        {
            long[]? words = Volatile.Read(ref sets[kind]);
            if (words is not null && w < words.Length)
            {
                Interlocked.Or(ref words[w], 1L << (int)(element & 63));
                // A concurrent grow may have copied the array before the bit landed; check the array now current holds it.
                if (ReferenceEquals(Volatile.Read(ref sets[kind]), words))
                {
                    return;
                }

                continue;
            }

            int size = Math.Max(w + 1, words is null ? 16 : words.Length * 2);
            var bigger = new long[size];
            words?.CopyTo(bigger, 0);
            Interlocked.CompareExchange(ref sets[kind], bigger, words);
        }
    }
}

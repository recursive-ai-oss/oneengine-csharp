using System;
using System.Collections.Generic;
using System.Linq;
using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

public sealed class PseudoStyleCarryTests
{
    // The bits are moved a run of elements at a time; they must land where moving them one by one would put them.
    [Fact]
    public void CarriedEntriesFollowTheirElements()
    {
        for (int seed = 0; seed < 200; seed++)
        {
            var random = new Random(seed);
            int count = random.Next(1, 700);
            var oldToNew = new int[count];
            for (int i = 0, next = 0; i < count; i++)
            {
                // Mostly the next index; sometimes a gap for inserted elements, a removed element, or a jump as a moved one makes.
                int roll = random.Next(100);
                next += roll < 4 ? random.Next(1, 150) : 0;
                oldToNew[i] = roll is >= 4 and < 8 ? -1 : next++;
            }

            var cache = new PseudoStyleCache();
            var keys = new HashSet<long>();
            for (int n = 0; n < count; n++)
            {
                long key = ((long)random.Next(count) << 6) | (uint)random.Next(3);
                cache.GetOrAdd(key, null);
                cache.MarkBoxless(key);
                keys.Add(key);
            }

            int[] distrust = [.. Enumerable.Range(0, 20).Select(_ => random.Next(count + 200))];
            Func<int, bool>? keep = seed % 2 == 0 ? null : i => i % 7 != 0;
            int[]? map = seed % 5 == 0 ? null : oldToNew;

            long[] expected = [.. keys
                .Select(k => (Element: map is null ? k >> 6 : map[k >> 6], Kind: k & 63))
                .Where(k => k.Element >= 0 && !distrust.Contains((int)k.Element) && (keep is null || keep((int)k.Element)))
                .Select(k => (k.Element << 6) | k.Kind)
                .Order()];

            PseudoStyleCache carried = cache.Carry(map, distrust, keep);

            Assert.Equal(expected, carried.Absent.Order());
            Assert.Equal(expected, carried.Boxless.Order());
        }
    }
}

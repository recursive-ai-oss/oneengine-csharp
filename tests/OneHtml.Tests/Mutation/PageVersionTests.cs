using System;
using System.Collections.Generic;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Mutation;

/// <summary>A page's version, numbered by slot and written into arrays used before, holds the tree a whole build holds.</summary>
public class PageVersionTests
{
    private const string Page =
        "<!doctype html><html><body><div id=a class=c0><ul><li>a</li><li data-x=1>b</li></ul><!--c--></div>" +
        "<template><p class=in>t</p></template><section><div><template shadowrootmode=open><slot></slot><b>s</b></template>light</div></section>" +
        "<svg viewBox=\"0 0 1 1\"><a xlink:href=#a></a></svg></body></html>";

    private static HashSet<int> Reachable(Document d)
    {
        var seen = new HashSet<int>();
        foreach (int i in InTree(d))
        {
            seen.Add(i);
        }

        return seen;
    }

    private static IEnumerable<int> InTree(Document d)
    {
        Arena a = d.Arena;
        var stack = new Stack<int>();
        stack.Push(0);
        while (stack.TryPop(out int n))
        {
            yield return n;
            for (int c = a.Last[n]; c >= 0; c = a.Prev[c])
            {
                stack.Push(c);
            }

            if (a.Kind[n] == (byte)NodeKind.Element && a.Aux[n] >= 0)
            {
                stack.Push(a.Aux[n]);
            }
        }
    }

    // One line for each node in tree order, template contents and shadow trees included.
    private static List<string> Lines(Document d)
    {
        var lines = new List<string>();
        foreach (int i in InTree(d))
        {
            Node n = d.GetNode(i);
            string line = n.Kind.ToString();
            if (n.Kind == NodeKind.Element)
            {
                line += " " + n.Namespace + " " + n.LocalName;
                foreach (var at in n.Attributes)
                {
                    line += " " + at.Prefix + ":" + at.LocalName + "=" + at.Value.ToString();
                }
            }
            else if (n.Kind is NodeKind.Text or NodeKind.Comment)
            {
                line += " " + n.Data.ToString();
            }

            lines.Add(line);
        }

        return lines;
    }

    // Most slots outside the tree, as when a page rewrites a list: the version is written from the tree alone, also into arrays that hold an
    // earlier, fuller tree.
    [Theory]
    [InlineData(1, false)]
    [InlineData(2, false)]
    [InlineData(1, true)]
    [InlineData(2, true)]
    public void A_version_of_mostly_dropped_slots_equals_a_whole_build(int seed, bool fullFirst)
    {
        MutableDocument followed = MutableDocument.Parse(Page), whole = MutableDocument.Parse(Page);
        SlotColumns? spare = null;
        WorkingSnapshot? previous = null;
        foreach (MutableDocument d in new[] { followed, whole })
        {
            MutableNode body = d.GetElementById("a").Parent;
            MutableNode list = d.CreateElement("ol");
            body.AppendChild(list);
            for (int i = 0; i < (fullFirst ? 0 : 20); i++)
            {
                list.SetInnerHtml(string.Concat(System.Linq.Enumerable.Repeat("<li class=x data-n=1>old</li>", 30)));
            }

            if (fullFirst)
            {
                list.SetInnerHtml(string.Concat(System.Linq.Enumerable.Repeat("<li class=x data-n=1>old</li>", 600)));
            }

            d.Commit();
        }

        var forFollowed = new MutationGen(followed, new Random(seed), false);
        var forWhole = new MutationGen(whole, new Random(seed), false);
        for (int commit = 0; commit < 12; commit++)
        {
            if (commit == 1)
            {
                foreach (MutableDocument d in new[] { followed, whole })
                {
                    d.GetElementById("a").Parent.LastChild.SetInnerHtml("<li>new</li>");
                }
            }

            forFollowed.Step();
            forWhole.Step();
            followed.Commit();
            whole.Commit();
            WorkingSnapshot version = followed.PageVersion(spare, previous, default);
            Assert.Equal(Lines(whole.Snapshot().Document), Lines(version.Document));
            HashSet<int> reachable = Reachable(version.Document);
            for (int i = 0; i < version.Document.NodeCount; i++)
            {
                Assert.Equal(reachable.Contains(i), version.KeyAt(i) != 0);
                if (reachable.Contains(i))
                {
                    Node n = version.Document.GetNode(i);
                    Assert.Equal(n, version.ToNode(version.ToMutable(n)));
                }
                else
                {
                    Assert.Equal(-1, version.Document.Arena.Parent[i]);
                    Assert.Equal(-1, version.Document.Arena.First[i]);
                }
            }

            if (previous is not null && !ReferenceEquals(previous, version))
            {
                Assert.Equal(previous.MapTo(version), previous.MapToShared(version));
                spare = previous.Retire();
            }

            previous = version;
        }

        Assert.True(followed.SparseVersions > 0);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    public void A_version_written_into_used_arrays_equals_a_whole_build(int seed)
    {
        MutableDocument followed = MutableDocument.Parse(Page), whole = MutableDocument.Parse(Page);
        var forFollowed = new MutationGen(followed, new Random(seed), false);
        var forWhole = new MutationGen(whole, new Random(seed), false);
        WorkingSnapshot? previous = null;
        SlotColumns? spare = null;
        for (int commit = 0; commit < 60; commit++)
        {
            for (int i = 0; i < 4; i++)
            {
                forFollowed.Step();
                forWhole.Step();
            }

            followed.Commit();
            whole.Commit();
            WorkingSnapshot version = followed.PageVersion(spare, previous, default);
            Assert.Equal(Lines(whole.Snapshot().Document), Lines(version.Document));

            HashSet<int> reachable = Reachable(version.Document);
            for (int i = 0; i < version.Document.NodeCount; i++)
            {
                if (reachable.Contains(i))
                {
                    Node n = version.Document.GetNode(i);
                    Assert.Equal(n, version.ToNode(version.ToMutable(n)));
                }
                else
                {
                    Assert.Equal((byte)NodeKind.Comment, version.Document.Arena.Kind[i]);
                    Assert.Equal(-1, version.Document.Arena.Parent[i]);
                    Assert.Equal(0UL, version.KeyAt(i));
                }
            }

            if (previous is not null && !ReferenceEquals(previous, version))
            {
                // The map kept in the version's own arrays, written again here after earlier versions used them.
                int[] shared = previous.MapToShared(version);
                Assert.Equal(previous.MapTo(version), shared);
                Assert.Same(shared, previous.MapToShared(version));
                spare = previous.Retire();
            }

            previous = version;
        }
    }
}

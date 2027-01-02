using System.Linq;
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

    [Fact]
    public void A_tree_written_over_an_earlier_one_alone_leaves_the_rest_blank()
    {
        MutableDocument d = MutableDocument.Parse("<body><ul id=a></ul><p>stays</p>");
        MutableNode list = d.GetElementById("a");
        SlotColumns? spare = null;
        WorkingSnapshot? previous = null;
        for (int round = 0; round < 8; round++)
        {
            // Each round drops more nodes than it keeps, so the tree is written alone, and grows the slots past what patching takes.
            list.SetInnerHtml(string.Concat(Enumerable.Repeat("<li class=c data-id=1><b>text</b></li>", 300)));
            list.SetInnerHtml("<li title=t>" + round + "</li>");
            d.Commit();
            WorkingSnapshot version = d.PageVersion(spare, previous, default);
            Arena got = version.Document.Arena, whole = d.WholeColumns().Document.Arena;
            int n = got.Count;
            Assert.Equal(whole.Count, n);
            Assert.True(got.Kind.AsSpan(0, n).SequenceEqual(whole.Kind.AsSpan(0, n)));
            Assert.True(got.Flags.AsSpan(0, n).SequenceEqual(whole.Flags.AsSpan(0, n)));
            Assert.True(got.Name.AsSpan(0, n).SequenceEqual(whole.Name.AsSpan(0, n)));
            Assert.True(got.Parent.AsSpan(0, n).SequenceEqual(whole.Parent.AsSpan(0, n)));
            Assert.True(got.First.AsSpan(0, n).SequenceEqual(whole.First.AsSpan(0, n)));
            Assert.True(got.Last.AsSpan(0, n).SequenceEqual(whole.Last.AsSpan(0, n)));
            Assert.True(got.Next.AsSpan(0, n).SequenceEqual(whole.Next.AsSpan(0, n)));
            Assert.True(got.Prev.AsSpan(0, n).SequenceEqual(whole.Prev.AsSpan(0, n)));
            Assert.True(got.Aux.AsSpan(0, n).SequenceEqual(whole.Aux.AsSpan(0, n)));
            Assert.True(got.AttrStart.AsSpan(0, n).SequenceEqual(whole.AttrStart.AsSpan(0, n)));
            Assert.True(got.AttrCount.AsSpan(0, n).SequenceEqual(whole.AttrCount.AsSpan(0, n)));
            Assert.True(got.DataOff.AsSpan(0, n).SequenceEqual(whole.DataOff.AsSpan(0, n)));
            Assert.True(got.DataLen.AsSpan(0, n).SequenceEqual(whole.DataLen.AsSpan(0, n)));
            for (int i = 0; i < n; i++)
            {
                Assert.Equal(got.Parent[i] >= 0 || i == 0, version.KeyAt(i) != 0);
            }

            spare = previous?.Retire();
            previous = version;
        }

        Assert.True(d.SparseReuses > 0);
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

    // All that a reader of a version can see of it: the columns, the maps between places and identities, and the custom element facts.
    private static List<string> Everything(WorkingSnapshot version)
    {
        Document d = version.Document;
        Arena a = d.Arena;
        var lines = new List<string>();
        for (int i = 0; i < a.Count; i++)
        {
            string line = $"{i} {a.Kind[i]} {a.Ns[i]} {a.Flags[i]} {a.Name[i]} {a.Parent[i]} {a.First[i]} {a.Last[i]} {a.Next[i]} {a.Prev[i]} {a.Aux[i]} {a.DataLen[i]} {version.KeyAt(i)}";
            line += " " + a.SideSpan(a.DataOff[i], a.DataLen[i]).ToString() + " " + a.RefTargetOf(i) + " " + a.AdoptedSpecsOf(i);
            for (int row = a.AttrStart[i], end = row + a.AttrCount[i]; row < end; row++)
            {
                line += $" {a.AName[row]}:{a.AFlags[row]}={a.SideSpan(a.AValOff[row], a.AValLen[row]).ToString()}";
            }

            if (d.CustomFacts is { } facts && a.Kind[i] != (byte)NodeKind.Comment)
            {
                line += $" {facts.IsUndefined(i)} {facts.EmitsRegistryAttribute(i)} {facts.IsValueOf(i)}";
            }

            lines.Add(line);
        }

        return lines;
    }

    private static List<MutableNode> Attached(MutableDocument d)
    {
        var all = new List<MutableNode>();
        var stack = new Stack<MutableNode>();
        stack.Push(d.Root);
        while (stack.TryPop(out MutableNode n))
        {
            all.Add(n);
            for (MutableNode c = n.LastChild; !c.IsNull; c = c.PreviousSibling)
            {
                stack.Push(c);
            }

            if (n.Kind == NodeKind.Element && !n.ShadowRoot.IsNull)
            {
                stack.Push(n.ShadowRoot);
            }

            if (n.Kind == NodeKind.Element && n.LocalName == "template" && !n.TemplateContent.IsNull)
            {
                stack.Push(n.TemplateContent);
            }
        }

        return all;
    }

    // Edits a page's version has to follow without the edited places being its own: whole subtrees, shadow trees and template contents
    // leaving and returning, text and attributes changing inside them, and custom elements being defined.
    private static void Rearrange(MutableDocument d, Random random, List<MutableNode> away)
    {
        List<MutableNode> all = Attached(d);
        MutableNode pick = all[random.Next(all.Count)];
        bool element = pick.Kind == NodeKind.Element && pick.LocalName is not ("html" or "head" or "body");
        switch (random.Next(8))
        {
            case 0 when element:
                pick.Remove();
                away.Add(pick);
                break;
            case 1 when away.Count > 0 && element && pick.LocalName != "template":
                MutableNode back = away[random.Next(away.Count)];
                if (!back.IsStale && back.Parent.IsNull)
                {
                    pick.AppendChild(back);
                }

                break;
            case 2 when away.Count > 0:
                MutableNode gone = away[random.Next(away.Count)];
                if (!gone.IsStale && gone.Parent.IsNull)
                {
                    d.Release(gone);
                }

                break;
            case 3 when element && pick.LocalName is "div" or "section" or "x-a" && pick.ShadowRoot.IsNull:
                pick.AttachShadow(new ShadowRootInit(ShadowRootMode.Open)).SetInnerHtml("<slot></slot><x-a><b>in shadow</b></x-a>");
                break;
            case 4 when element && pick.LocalName != "template":
                pick.SetInnerHtml(random.Next(2) == 0 ? "text" : "<x-a is=y data-v=1><template><i>t</i></template></x-a><p>p</p>");
                break;
            case 5 when element:
                pick.SetAttribute("data-r", random.Next(1000).ToString());
                // A handle for an attribute gives the rows their identity columns, which versions do not copy.
                _ = pick.GetAttributeNode("data-r");
                break;
            case 6 when pick.Kind == NodeKind.Text:
                pick.SetTextContent("t" + random.Next(1000));
                break;
            case 7 when away.Count > 0:
                MutableNode inside = away[random.Next(away.Count)];
                if (!inside.IsStale && inside.Kind == NodeKind.Element && inside.LocalName != "template")
                {
                    inside.AppendChild(d.CreateElement("x-a"));
                }

                break;
        }
    }

    // Versions written over earlier ones hold exactly what versions written whole hold, and a version still held does not change.
    [Theory]
    [InlineData(1, 40)]
    [InlineData(2, 40)]
    [InlineData(3, 40)]
    [InlineData(4, 40)]
    [InlineData(5, 600)]
    [InlineData(6, 600)]
    [InlineData(7, 600)]
    [InlineData(8, 600)]
    public void A_version_written_over_an_earlier_one_equals_a_whole_one_and_held_versions_stand(int seed, int items)
    {
        var random = new Random(seed);
        MutableDocument d = MutableDocument.Parse(Page + string.Concat(System.Linq.Enumerable.Repeat("<div><p a=1>x</p></div>", items)));
        var away = new List<MutableNode>();
        var spares = new Queue<SlotColumns>();
        var held = new List<(WorkingSnapshot Version, List<string> Seen)>();
        WorkingSnapshot? previous = null;
        for (int commit = 0; commit < 150; commit++)
        {
            if (commit == 30)
            {
                d.CustomElements.Define(new CustomElementTests.Def("x-a"));
            }

            for (int i = random.Next(1, 4); i > 0; i--)
            {
                Rearrange(d, random, away);
            }

            d.Commit();
            SlotColumns? spare = spares.Count > random.Next(2) ? spares.Dequeue() : null;
            WorkingSnapshot version = d.PageVersion(spare, previous, default);
            // Version 0 is the parsed document itself.
            if (ReferenceEquals(version, previous) || version.Columns is null)
            {
                continue;
            }

            var whole = d.WholeColumns();
            Assert.Equal(Everything(whole), Everything(version));

            if (previous is not null)
            {
                if (random.Next(10) == 0 && held.Count < 4)
                {
                    held.Add((previous, Everything(previous)));
                }
                else if (previous.Retire() is { } columns)
                {
                    spares.Enqueue(columns);
                }
            }

            previous = version;
        }

        foreach ((WorkingSnapshot version, List<string> seen) in held)
        {
            Assert.Equal(seen, Everything(version));
        }

        Assert.True(d.PatchedVersions > 20, d.PatchedVersions.ToString());
    }
}

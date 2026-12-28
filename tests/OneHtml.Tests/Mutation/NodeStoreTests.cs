using System;
using System.Collections.Generic;
using RecursiveAI.OneEngine;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Mutation;

/// <summary>The engine's reads over the mutable DOM.</summary>
public class NodeStoreTests
{
    private static List<int> Flat(NodeStore store, int slot)
    {
        var result = new List<int>();
        foreach (int child in store.FlatChildren(slot))
        {
            result.Add(child);
        }

        return result;
    }

    [Fact]
    public void Reads_follow_edits()
    {
        MutableDocument doc = MutableDocument.Parse("<!DOCTYPE html><body><div id=a class=' x  y x '>hi</div>");
        NodeStore store = doc.Store;
        MutableNode div = doc.DocumentElement.LastChild.FirstChild;
        int s = div.Slot;
        Atom x = store.Atoms.Intern("x");

        Assert.True(store.IsElement(s));
        Assert.Equal("div", store.Atoms.NameOf(store.Name(s)));
        Assert.Equal(store.Atoms.Intern("a"), store.Id(s));
        Assert.Equal([x, store.Atoms.Intern("y")], store.Classes(s).ToArray());
        Assert.Equal("hi", store.Text(store.FirstChild(s)).ToString());
        Assert.Equal(2, store.AttributeCount(s));
        Assert.Equal("class", store.Atoms.NameOf(store.AttributeAt(s, 1).Name));

        div.SetAttribute("class", "p q r s");
        div.SetAttribute("title", "t");
        Assert.Equal(4, store.Classes(s).Length);
        Assert.True(store.TryGetAttribute(s, store.Atoms.Intern("title"), out ReadOnlySpan<char> title));
        Assert.Equal("t", title.ToString());
        div.RemoveAttribute("class");
        div.RemoveAttribute("id");
        Assert.Equal(0, store.Classes(s).Length);
        Assert.True(store.Id(s).IsNone);
    }

    [Fact]
    public void Flat_tree_goes_through_shadow_roots_and_slots()
    {
        MutableDocument doc = MutableDocument.Parse("<!DOCTYPE html><body><div><b></b><i slot=n></i></div>");
        NodeStore store = doc.Store;
        MutableNode host = doc.DocumentElement.LastChild.FirstChild;
        MutableNode b = host.FirstChild;
        MutableNode i = b.NextSibling;
        MutableNode root = host.AttachShadow(new ShadowRootInit(ShadowRootMode.Open));
        MutableNode span = doc.CreateElement("span");
        MutableNode slot = doc.CreateElement("slot");
        root.AppendChild(span);
        span.AppendChild(slot);

        Assert.Equal(root.Slot, store.ShadowRoot(host.Slot));
        Assert.Equal([span.Slot], Flat(store, host.Slot));
        Assert.Equal(host.Slot, store.FlatParent(span.Slot));
        Assert.Equal([b.Slot], Flat(store, slot.Slot));
        Assert.Equal(slot.Slot, store.FlatParent(b.Slot));
        Assert.Equal(host.Slot, store.FlatParent(i.Slot));
    }

    [Fact]
    public void Releasing_a_node_clears_what_was_kept_on_its_slot()
    {
        MutableDocument doc = MutableDocument.Parse("<!DOCTYPE html><body><p>");
        NodeStore store = doc.Store;
        MutableNode p = doc.DocumentElement.LastChild.FirstChild;
        int s = p.Slot;
        NodeColumn<string?> column = store.CreateColumn<string?>();
        column[s] = "kept";
        int before = store.AddPseudoElement(s, PseudoKind.Before);
        Assert.Equal(before, store.PseudoElement(s, PseudoKind.Before));
        Assert.Equal(s, store.FlatParent(before));
        Assert.True(store.TryGetPseudoElement(before, out int owner, out PseudoKind kind) && owner == s && kind == PseudoKind.Before);
        NodeId id = store.IdOf(s);
        NodeId pseudo = store.IdOf(before);

        p.Remove();
        doc.Release(p);
        doc.Commit();

        Assert.False(store.IsAlive(id));
        Assert.False(store.IsAlive(pseudo));
        Assert.Null(column[s]);
        Assert.Equal(-1, store.PseudoElement(s, PseudoKind.Before));
    }

    [Fact]
    public void Clean_reads_allocate_nothing()
    {
        MutableDocument doc = MutableDocument.Parse("<!DOCTYPE html><body><div id=a class='x y'>text<span></span></div>");
        NodeStore store = doc.Store;
        int s = doc.DocumentElement.LastChild.FirstChild.Slot;
        Atom id = store.Atoms.Intern("id");
        int Read()
        {
            int n = store.Classes(s).Length + store.Id(s).Value + store.Text(store.FirstChild(s)).Length + store.FlatParent(s);
            n += store.TryGetAttribute(s, id, out ReadOnlySpan<char> v) ? v.Length : 0;
            foreach (int child in store.FlatChildren(s))
            {
                n += store.Name(child).Value;
            }

            store.EnsureStyle(s);
            return n;
        }

        int first = Read();
        long allocated = GC.GetAllocatedBytesForCurrentThread();
        int second = 0;
        for (int k = 0; k < 1000; k++)
        {
            second = Read();
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - allocated);
        Assert.Equal(first, second);
    }
}

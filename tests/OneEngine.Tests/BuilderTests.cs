using System;
using System.Collections.Generic;
using Xunit;

namespace RecursiveAI.OneEngine.Tests;

/// <summary>A tree built on a store of its own.</summary>
public class BuilderTests
{
    private static string Read(NodeStore store, int slot)
    {
        if (!store.IsElement(slot))
        {
            return store.Text(slot).ToString();
        }

        var children = new List<string>();
        foreach (int child in store.FlatChildren(slot))
        {
            children.Add(Read(store, child));
        }

        return store.Atoms.NameOf(store.Name(slot)) + "(" + string.Join(",", children) + ")";
    }

    [Fact]
    public void BuildsMovesAndRemoves()
    {
        var store = new NodeStore();
        Atom div = store.Atoms.Intern("div");
        int root = store.CreateElement(div);
        store.Insert(0, root);
        int a = store.CreateElement(store.Atoms.Intern("a"));
        int text = store.CreateText("one");
        store.Insert(root, a);
        store.Insert(root, text, before: a);
        Assert.Equal("div(one,a())", Read(store, root));

        store.Insert(a, text);
        store.SetText(text, "a longer text");
        Assert.Equal("div(a(a longer text))", Read(store, root));
        Assert.Throws<ArgumentException>(() => store.Insert(a, root));

        NodeId gone = store.IdOf(text);
        store.Remove(a);
        Assert.Equal("div()", Read(store, root));
        Assert.False(store.IsAlive(gone));
    }

    [Fact]
    public void ChangingTextsStayWholeAndAllocateNothingOnceGrown()
    {
        var store = new NodeStore();
        int root = store.CreateElement(store.Atoms.Intern("div"));
        store.Insert(0, root);
        int[] texts = new int[40];
        for (int i = 0; i < texts.Length; i++)
        {
            texts[i] = store.CreateText(new string('x', i));
            store.Insert(root, texts[i]);
        }

        char[] buffer = new char[200];
        void Churn(int rounds)
        {
            for (int r = 0; r < rounds; r++)
            {
                for (int i = 0; i < texts.Length; i++)
                {
                    Array.Fill(buffer, (char)('a' + (i % 26)));
                    store.SetText(texts[i], buffer.AsSpan(0, ((r * 7) + i) % 150));
                }
            }
        }

        // Past two segments of the change record, which then holds all it will.
        Churn(40000 / texts.Length);
        for (int i = 0; i < texts.Length; i++)
        {
            string now = store.Text(texts[i]).ToString();
            Assert.Equal(new string((char)('a' + (i % 26)), now.Length), now);
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        Churn(100);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [Fact]
    public void ADocumentOwnedStoreRefuses()
    {
        var document = OneHtml.Mutation.MutableDocument.Parse("<p>");
        Assert.Throws<InvalidOperationException>(() => document.Store.CreateText("x"));
    }
}

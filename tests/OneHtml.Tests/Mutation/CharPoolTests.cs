using System;
using System.Collections.Generic;
using System.Text;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Mutation;

// The character pool is kept in chunks: values and text of every size, appended to and replaced, read back as written, and a
// snapshot keeps reading what it was made of.
public sealed class CharPoolTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Values_of_every_size_read_back_after_appends_replacements_and_compactions(int seed)
    {
        var random = new Random(seed);
        MutableDocument doc = MutableDocument.Parse("<!doctype html><body>");
        MutableNode body = doc.Root.QuerySelector("body")!;
        var elements = new MutableNode[8];
        var texts = new MutableNode[8];
        var values = new string[8];
        var data = new StringBuilder[8];
        for (int i = 0; i < elements.Length; i++)
        {
            elements[i] = doc.CreateElement("p");
            texts[i] = doc.CreateTextNode("");
            elements[i].AppendChild(texts[i]);
            body.AppendChild(elements[i]);
            values[i] = "";
            data[i] = new StringBuilder();
        }

        var held = new List<(Document Document, string Html)>();
        // Around the sizes where a run gets a chunk of its own and where a chunk is full.
        int[] sizes = [0, 1, 7, 100, 3000, 8191, 8192, 8193, 20000, 32767, 32768, 32769, 70000];
        for (int step = 0; step < 600; step++)
        {
            int i = random.Next(elements.Length);
            int size = sizes[random.Next(random.Next(4) == 0 ? sizes.Length : 5)];
            string next = new((char)('a' + step % 26), size);
            switch (random.Next(3))
            {
                case 0:
                    elements[i].SetAttribute("title", values[i] = next);
                    break;
                case 1:
                    texts[i].AppendData(next);
                    data[i].Append(next);
                    break;
                default:
                    texts[i].SetData(next);
                    data[i].Clear().Append(next);
                    break;
            }

            if (data[i].Length > 200_000)
            {
                texts[i].SetData("");
                data[i].Clear();
            }

            Assert.Equal(data[i].ToString(), texts[i].Data);
            Assert.Equal(values[i], elements[i].GetAttribute("title") ?? "");
            if (step % 97 == 0)
            {
                doc.Commit();
                Document snapshot = doc.Snapshot().Document;
                string written = snapshot.SerializeChildren(snapshot.Root);
                Assert.Contains("<p", written);
                held.Add((snapshot, written));
            }
        }

        Assert.True(doc.PoolCompactions > 0);
        for (int i = 0; i < elements.Length; i++)
        {
            Assert.Equal(data[i].ToString(), texts[i].Data);
        }

        foreach ((Document document, string html) in held)
        {
            Assert.Equal(html, document.SerializeChildren(document.Root));
        }
    }
}

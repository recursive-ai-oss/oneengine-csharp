using System.Linq;
using RecursiveAI.OneHtml.Mutation;
using RecursiveAI.OneHtml.Parsing;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Incremental;

public sealed class TrimmedColumnsTests
{
    [Fact]
    public void A_parsed_document_keeps_little_room_and_still_grows()
    {
        var parser = new IncrementalParser();
        parser.Feed(string.Concat(Enumerable.Repeat("<p class=a>x</p>", 3000)));
        parser.End();
        MutableDocument doc = parser.Document;

        Assert.InRange(doc.Store.Kinds.Length, doc.SlotCapacity, doc.SlotCapacity + (doc.SlotCapacity / 8));

        MutableNode body = doc.Root.QuerySelector("body");
        for (int i = 0; i < 4000; i++)
        {
            MutableNode p = doc.CreateElement("p");
            body.AppendChild(p);
            p.SetAttribute("class", "b");
        }

        Assert.Equal(7000, doc.Root.QuerySelectorAll("p").Count);
        Assert.InRange(doc.Store.Kinds.Length, doc.SlotCapacity, doc.SlotCapacity + (doc.SlotCapacity / 4) + 16);
    }
}

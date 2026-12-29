using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneHtml.Tests;

public class TreeOrderTests
{
    [Fact]
    public void TheWorkingDocumentListsItsNodesInTheOrderASnapshotNumbersThem()
    {
        MutableDocument md = MutableDocument.Parse("<body><p id=a>one</p><div id=host><i>light</i></div><template><b>in</b></template></body>");
        MutableNode body = md.Root.QuerySelector("body");
        MutableNode first = md.CreateElement("h1");
        first.AppendChild(md.CreateTextNode("title"));
        body.InsertBefore(first, body.FirstChild);
        md.Root.QuerySelector("#host").AttachShadow(new ShadowRootInit(ShadowRootMode.Open)).AppendChild(md.CreateElement("slot"));
        md.CreateElement("aside"); // never inserted
        md.Root.QuerySelector("#a").Remove();
        md.Commit();

        Document snapshot = md.Snapshot().Document;
        Document working = md.CascadeDocument();
        Document.NodesInOrder order = working.InTreeOrder;

        Assert.Equal(snapshot.NodeCount, order.Count);
        for (int i = 0; i < order.Count; i++)
        {
            Node expected = snapshot.GetNode(i), actual = order[i];
            Assert.Equal((expected.Kind, expected.IsElement ? expected.LocalName : null), (actual.Kind, actual.IsElement ? actual.LocalName : null));
            Assert.Equal(i, working.PlaceOf(actual.Index));
        }
    }
}

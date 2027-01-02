using System.Linq;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Mutation;

public class ElementsByIdTests
{
    [Fact]
    public void Every_element_with_the_id_is_given_in_tree_order_as_the_document_changes()
    {
        MutableDocument d = MutableDocument.Parse("<!DOCTYPE html><div id=s><p id=x class=a></p></div><p id=x class=b></p><template><i id=x></i></template>");
        string Classes(MutableNode scope) => string.Join(" ", scope.GetElementsById("x").Select(e => e.GetAttribute("class")));
        Assert.Equal("a b", Classes(d.Root));
        Assert.Equal("a", Classes(d.GetElementById("s")));
        MutableNode added = d.CreateElement("p");
        added.SetAttribute("id", "x");
        added.SetAttribute("class", "c");
        d.Root.QuerySelector("body").InsertBefore(added, d.GetElementById("s"));
        Assert.Equal("c a b", Classes(d.Root));
        added.Remove();
        Assert.Equal("a b", Classes(d.Root));
        Assert.Empty(d.Root.GetElementsById("none"));
        Assert.Empty(d.Root.GetElementsById(string.Empty));
    }
}

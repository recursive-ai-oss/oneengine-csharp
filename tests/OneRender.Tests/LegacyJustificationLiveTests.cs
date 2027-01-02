using OneRender.Image;
using OneRender.Interaction;
using OneRender.Text;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>A change of a parent's legacy <c>justify-items</c> reaches what took it.</summary>
public class LegacyJustificationLiveTests
{
    [Fact]
    public void AChangeOfTheParentReachesTheDescendants()
    {
        var doc = MutableDocument.Parse("<!DOCTYPE html><div id=a style='justify-items:legacy center'><div><span id=c>x</span></div></div>");
        InteractivePage p = InteractivePage.Create(doc, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 300, ViewportHeight = 200 });
        MutableNode a = doc.GetElementById("a"), c = doc.GetElementById("c");
        string Justify()
        {
            p.Flush();
            return p.FlushStylesFor(c).GetStyle(doc.Snapshot().ToNode(c))!.GetPropertyValue("justify-items");
        }

        Assert.Equal("legacy center", Justify());
        a.SetAttribute("style", "justify-items:legacy left");
        Assert.Equal("legacy left", Justify());
        a.SetAttribute("style", "justify-items:left");
        // The cascade keeps the initial keyword, which the serializer writes as normal.
        Assert.Equal("legacy", Justify());
        a.SetAttribute("style", "justify-items:legacy right");
        Assert.Equal("legacy right", Justify());
    }
}

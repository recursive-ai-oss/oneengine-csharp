using OneRender.Image;
using OneRender.Interaction;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>CSS Overflow 3 §3.3: the viewport takes overflow from the first body element only, and only when that one generates a box.</summary>
public class SecondBodyPropagationTests
{
    [Fact]
    public void ASecondBodyKeepsItsOverflowWhenTheFirstHasNoBox()
    {
        MutableDocument md = MutableDocument.Parse("<!DOCTYPE html><html><head><style>body{overflow:scroll;width:100px;height:100px;margin:0}</style></head><body></body></html>");
        InteractivePage p = InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 300, ViewportHeight = 200, Scrollbars = OneRender.Layout.ScrollbarMode.Classic }, null);
        MutableNode html = md.DocumentElement, first = html.LastChild;
        MutableNode second = md.CreateElement("body");
        html.AppendChild(second);
        first.SetAttribute("style", "display:none");
        // With its own overflow the second body is a scroll container, so its client box is short by the two bars.
        Assert.Equal(85, p.Layout.ClientWidth(second));
    }
}

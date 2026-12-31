using OneRender.Image;
using OneRender.Interaction;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>CSSOM View section 7: a positioned root element is the offsetParent of an element with no nearer one.</summary>
public class OffsetParentRootTests
{
    [Theory]
    [InlineData("relative", "html")]
    [InlineData("static", null)]
    public void APositionedRootIsAnOffsetParent(string position, string? parent)
    {
        var md = MutableDocument.Parse("<!DOCTYPE html><html style='position:" + position + "'><body></body></html>");
        MutableNode child = md.CreateElement("div");
        child.SetAttribute("id", "c");
        md.DocumentElement.AppendChild(child);
        InteractivePage page = InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 400 });

        var found = page.Layout.OffsetParent(md.GetElementById("c"));

        Assert.Equal(parent, found.IsNull ? null : found.LocalName);
    }
}

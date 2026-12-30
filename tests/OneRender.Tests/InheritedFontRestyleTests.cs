using OneRender.Image;
using OneRender.Interaction;
using OneRender.Tests.Support;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>A parent's font properties change under a child that declares the same properties.</summary>
public class InheritedFontRestyleTests
{
    [Theory]
    [InlineData("font-synthesis", "none")]
    [InlineData("font-stretch", "75%")]
    [InlineData("font-variant", "none")]
    public void TheChildIsStyledAgain(string property, string value)
    {
        MutableDocument document = MutableDocument.Parse("<!DOCTYPE html><div id=container><div id=target></div></div>");
        InteractivePage page = InteractivePage.Create(document, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300 });
        MutableNode container = document.GetElementById("container")!, target = document.GetElementById("target")!;
        foreach (string child in new[] { "unset", "initial", "inherit" })
        {
            foreach (string parent in new[] { "initial", value })
            {
                container.SetAttribute("style", property + ":" + parent);
                target.SetAttribute("style", property + ":" + child);
                page.Flush();
            }

            DocumentStyles styles = page.FlushStyles();
            string Read(string id) => styles.GetStyle(styles.Document.GetElementById(id)).GetComputedValue(property);
            Assert.Equal(child != "initial", Read("container") == Read("target"));
        }
    }
}

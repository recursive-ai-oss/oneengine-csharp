using OneRender.Image;
using OneRender.Interaction;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

public class VisitedRepaintTransitionTests
{
    // A change that repaints a visited link for its colors and also moves a custom property still transitions that property: the page must
    // not be able to tell from the missing transition that the link is visited.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ACustomPropertyTransitionsAsTheVisitedColorChanges(bool visited)
    {
        var doc = MutableDocument.Parse("<!DOCTYPE html><style>@property --n{syntax:'<length>';inherits:false;initial-value:0px}"
            + "a{transition:--n 100s linear}a.on{--n:100px}a:visited{color:red}a.on:visited{color:blue}</style><a id=a href=/seen>x</a>");
        var page = InteractivePage.Create(doc, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 100, ViewportHeight = 100, VisitedLinks = visited ? _ => true : null });
        MutableNode a = doc.GetElementById("a");
        page.Flush();
        page.Advance(0);
        a.SetAttribute("class", "on");
        page.Flush();
        page.Advance(0);
        page.Advance(50_000);

        Assert.Equal("50px", page.GetResolvedValue(a, "--n"));
    }
}

using OneRender.Image;
using OneRender.Interaction;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>A border's computed width does not depend on its style (CSS Backgrounds 3 section 3.3), so a transition starts from it.</summary>
public class HiddenBorderWidthTransitionTests
{
    [Fact]
    public void TheWidthTransitionsFromWhatAHiddenBorderHad()
    {
        InteractivePage p = InteractivePage.Create(
            MutableDocument.Parse("<!DOCTYPE html><div id=a style='border-style:none;border-width:30px;transition:border-width 3s linear'></div>"),
            new HtmlPageOptions(FontProviders.CreateDefault()));
        MutableDocument doc = p.MutableDocument!;
        p.Advance(0);
        MutableNode a = doc.GetElementById("a");
        Assert.Equal("0px", p.GetResolvedValue(a, "border-top-width"));
        a.SetAttribute("style", "border-style:solid;border-width:0;transition:border-width 3s linear");
        Assert.Equal("30px", p.GetResolvedValue(a, "border-top-width"));
        p.Advance(10);
        p.Advance(1010);
        Assert.Equal("20px", p.GetResolvedValue(a, "border-top-width"));
    }
}

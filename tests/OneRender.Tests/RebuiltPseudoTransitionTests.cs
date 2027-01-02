using OneRender.Image;
using OneRender.Interaction;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>A change of <c>content</c> makes a pseudo-element's boxes again; its transitions start from the style it had all the same.</summary>
public class RebuiltPseudoTransitionTests
{
    [Fact]
    public void ATransitionStartsWithAChangeOfContent()
    {
        InteractivePage p = InteractivePage.Create(
            MutableDocument.Parse("<!DOCTYPE html><style>#a::before{content:'1';display:block;padding-left:1px;transition:padding-left 10s linear}#a.to::before{content:'2';padding-left:11px}</style><div id=a></div>"),
            new HtmlPageOptions(FontProviders.CreateDefault()));
        MutableDocument doc = p.MutableDocument!;
        p.Advance(0);
        MutableNode a = doc.GetElementById("a");
        a.SetAttribute("class", "to");
        Assert.Equal("1px", p.GetResolvedValue(a, "padding-left", PseudoElementTarget.Before));
        p.Advance(10);
        p.Advance(5010);
        Assert.Equal("6px", p.GetResolvedValue(a, "padding-left", PseudoElementTarget.Before));
    }
}

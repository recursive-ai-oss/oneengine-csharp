using System.Collections.Generic;
using OneRender.Image;
using OneRender.Interaction;
using RecursiveAI.OneHtml.Events;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>CSS Values 4: a width interpolated below zero is held at zero, and that is the value a styled outline reports.</summary>
public class OutlineWidthResolvedTests
{
    [Fact]
    public void AWidthTakenToZeroReadsAsZero()
    {
        InteractivePage p = InteractivePage.Create(MutableDocument.Parse("<div id=a style='outline:solid orange;outline-width:3px'></div>"), new HtmlPageOptions(FontProviders.CreateDefault()));
        p.Advance(0);
        MutableNode a = p.MutableDocument!.GetElementById("a");
        Assert.Equal("3px", p.GetResolvedValue(a, "outline-width"));
        a.SetAttribute("style", "outline:solid orange;outline-width:23px;transition:outline-width 100s -50s cubic-bezier(0,-0.5667,1,-0.5667)");
        Assert.Equal("0px", p.GetResolvedValue(a, "outline-width"));
    }
}

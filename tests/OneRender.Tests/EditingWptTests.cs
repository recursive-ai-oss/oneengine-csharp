using OneRender.Image;
using OneRender.Interaction;
using OneRender.TestSupport;
using OneRender.Text;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

// Selection, field and inert behavior the selection, textcontrols and inert tests of WPT ask for.
public class EditingWptTests
{
    private static InteractivePage Make(string html) =>
        InteractivePage.Create(MutableDocument.Parse("<!DOCTYPE html>" + html), new HtmlPageOptions(FontProviders.CreateDefault()));

    [Fact]
    public void APressOffTheContentPutsTheCaretAtTheNearestPosition()
    {
        InteractivePage p = Make("<div>hello, world</div>");
        p.PointerSelectsText = true;
        p.HandlePointer(Ix.Down(0, 0));
        p.HandlePointer(Ix.Up(0, 0));
        Assert.Equal(SelectionType.Caret, p.DocumentSelection.Type);
        Assert.Equal(0, p.DocumentSelection.AnchorOffset);
    }

    [Fact]
    public void ASelectionMadeByAFocusListenerOutlivesThePress()
    {
        InteractivePage p = Make("<input id=i value=hello>");
        MutableNode i = p.MutableDocument!.GetElementById("i");
        p.Events.AddEventListener(EventTarget.Of(p.NodeOf(i)), "focus", e => p.SetSelection(p.NodeOf(i), 0, 5));
        p.HandlePointer(Ix.Down(12, 12));
        p.HandlePointer(Ix.Up(12, 12));
        Assert.True(p.GetSelection(p.NodeOf(i), out int start, out int end));
        Assert.Equal((0, 5), (start, end));
    }

    [Theory]
    [InlineData("<input id=t>")]
    [InlineData("<div><button id=t>x</button></div>")]
    public void WhatWasInertInTheMarkupTakesFocusOnceTheAttributeIsGone(string inside)
    {
        InteractivePage p = Make("<div inert id=h>" + inside + "</div>");
        MutableDocument doc = p.MutableDocument!;
        p.Focus(p.NodeOf(doc.GetElementById("t")));
        Assert.True(p.FocusedElement.IsNull);
        doc.GetElementById("h").RemoveAttribute("inert");
        p.Focus(p.NodeOf(doc.GetElementById("t")));
        Assert.False(p.FocusedElement.IsNull);
    }

    [Fact]
    public void ASelectionAcrossShadowTreesRunsInShadowIncludingOrder()
    {
        InteractivePage p = Make("<div id=a>Outer1</div><div id=h></div><div id=b>Outer2</div>");
        MutableDocument doc = p.MutableDocument!;
        MutableNode inner = doc.CreateTextNode("Inner1");
        doc.GetElementById("h").AttachShadow(new ShadowRootInit(ShadowRootMode.Open)).AppendChild(inner);
        Assert.True(p.SetBaseAndExtent(doc.GetElementById("b").FirstChild, 3, inner, 2));
        Assert.True(p.DocumentSelection.IsBackward);
        Assert.Equal("ner1\nOut", p.GetDocumentSelectionText());
    }
}

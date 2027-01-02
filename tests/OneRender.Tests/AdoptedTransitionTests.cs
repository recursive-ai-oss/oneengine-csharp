using System.Collections.Generic;
using OneRender.Image;
using OneRender.Interaction;
using RecursiveAI.OneHtml.Events;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>What is queued for an element that went to another document reaches it there.</summary>
public class AdoptedTransitionTests
{
    // CSS Transitions 1 section 3: a transition of an element no longer in the document is cancelled, and section 5 has the event fire.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ATransitionOfAnAdoptedElementTellsIt(bool appended)
    {
        InteractivePage p = Page("<!DOCTYPE html><div id=a style='transition:margin-left 100ms'></div>");
        InteractivePage other = Page("<!DOCTYPE html><body>");
        MutableNode a = p.MutableDocument!.GetElementById("a");
        var log = new List<string>();
        a.AddEventListener("transitioncancel", (RecursiveAI.OneHtml.Events.DomEvent e) => log.Add(e.Type));
        _ = p.GetResolvedValue(a, "margin-left");
        a.SetAttribute("style", "transition:margin-left 100ms;margin-left:100px");
        _ = p.GetResolvedValue(a, "margin-left");
        p.Advance(16);
        MutableNode moved = other.MutableDocument!.AdoptNode(a);
        if (appended)
        {
            other.MutableDocument!.Root.LastChild.LastChild.AppendChild(moved);
        }

        p.Advance(32);
        p.Advance(48);
        Assert.Equal(["transitioncancel"], log);
    }

    private static InteractivePage Page(string html)
    {
        InteractivePage p = InteractivePage.Create(MutableDocument.Parse(html), new HtmlPageOptions(FontProviders.CreateDefault()));
        p.Advance(0);
        return p;
    }
}

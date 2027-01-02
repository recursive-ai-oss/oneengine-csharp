using System.Collections.Generic;
using OneRender.Image;
using OneRender.Interaction;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>Removing an element cancels what runs on it, events wait for a frame, and keyframes follow the values they are computed from.</summary>
public class MotionRemovalAndContextTests
{
    private const string Sheet =
        "<style>@keyframes t{from{margin-left:0}to{margin-left:100px}}#a{width:10px;transition:margin-left 10s}#a.go{margin-left:100px}.n{animation:t 100s}"
        + "@keyframes c{from{column-count:inherit}to{column-count:6}}#k{animation:c 20s -5s linear paused}</style>";

    private static InteractivePage Make(out MutableDocument doc)
    {
        InteractivePage p = InteractivePage.Create(
            MutableDocument.Parse("<!DOCTYPE html>" + Sheet + "<body><div id=w><div id=a></div></div><div id=p><div id=k></div></div>"),
            new HtmlPageOptions(FontProviders.CreateDefault()));
        doc = p.MutableDocument!;
        return p;
    }

    [Fact]
    public void AMovedElementWithAPausedAnimationHearsTheCancelBeforeTheStart()
    {
        InteractivePage p = InteractivePage.Create(
            MutableDocument.Parse("<!DOCTYPE html><style>@keyframes s{from{left:0}}#a{animation:s 100s paused}</style><div id=c></div><div id=a></div>"),
            new HtmlPageOptions(FontProviders.CreateDefault()));
        MutableDocument doc = p.MutableDocument!;
        var log = new List<string>();
        foreach (string type in (string[])["animationstart", "animationcancel"])
        {
            p.Events.AddEventListener(EventTarget.Of(p.Page.Document.GetElementById("a")), type, e => log.Add(e.Type));
        }

        p.Advance(100);
        MutableNode a = doc.GetElementById("a");
        doc.GetElementById("c").AppendChild(a);
        p.GetResolvedValue(a, "left");
        p.Advance(200);
        p.Advance(300);
        Assert.Equal(["animationstart", "animationcancel", "animationstart"], log);
    }

    [Theory]
    [InlineData("go", "transitionrun,transitionstart", "transitioncancel")]
    [InlineData("n", "animationstart", "animationcancel")]
    public void RemovingAnElementCancelsItsMotion(string cls, string before, string cancel)
    {
        InteractivePage p = Make(out MutableDocument doc);
        MutableNode a = doc.GetElementById("a");
        List<string> log = [];
        foreach (string type in new[] { "transitionrun", "transitionstart", "transitioncancel", "animationstart", "animationcancel" })
        {
            p.Events.AddEventListener(EventTarget.Of(p.Page.Document.GetElementById("a")), type, e => log.Add(e.Type));
        }

        p.Advance(0);
        a.SetAttribute("class", cls);
        p.Advance(10);
        p.Advance(1000);
        Assert.Equal(before, string.Join(',', log));
        log.Clear();

        a.Remove();
        p.GetResolvedValue(doc.GetElementById("w"), "width");
        Assert.Empty(log);
        p.Advance(1100);
        Assert.Equal(cancel, string.Join(',', log));
    }

    // What followed an inherited value of a removed element must not keep it, and what runs elsewhere goes on.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RemovingATransitioningElementLeavesNoInheritedValueBehind(bool keepTheChild)
    {
        InteractivePage p = InteractivePage.Create(
            MutableDocument.Parse("<!DOCTYPE html><style>li{color:#000;transition:color 10s linear}li.go{color:rgb(200,0,0)}</style>"
                + "<body><ul><li id=a><span id=s>x</span></li><li id=b><span id=t>y</span></li></ul><div id=d></div>"),
            new HtmlPageOptions(FontProviders.CreateDefault()));
        MutableDocument doc = p.MutableDocument!;
        MutableNode a = doc.GetElementById("a"), s = doc.GetElementById("s"), t = doc.GetElementById("t");
        p.Advance(0);
        a.SetAttribute("class", "go");
        doc.GetElementById("b").SetAttribute("class", "go");
        p.Advance(10);
        p.Advance(5010);
        Assert.Equal("rgb(100, 0, 0)", p.GetResolvedValue(s, "color"));

        if (keepTheChild)
        {
            doc.GetElementById("d").AppendChild(s);
        }

        a.Remove();
        if (keepTheChild)
        {
            Assert.Equal("rgb(0, 0, 0)", p.GetResolvedValue(s, "color"));
        }

        Assert.Equal("rgb(100, 0, 0)", p.GetResolvedValue(t, "color"));
        p.Advance(7510);
        Assert.Equal("rgb(150, 0, 0)", p.GetResolvedValue(t, "color"));
        p.Advance(20000);
        Assert.Equal("rgb(200, 0, 0)", p.GetResolvedValue(t, "color"));
    }

    [Fact]
    public void AnEventOfARemovedElementOutlivesLaterFlushes()
    {
        InteractivePage p = Make(out MutableDocument doc);
        MutableNode a = doc.GetElementById("a");
        List<string> log = [];
        p.Events.AddEventListener(EventTarget.Of(p.Page.Document.GetElementById("a")), "animationcancel", e => log.Add(e.Type));
        p.Advance(0);
        a.SetAttribute("class", "n");
        p.Advance(10);
        a.Remove();
        p.GetResolvedValue(doc.GetElementById("w"), "width");
        for (int i = 0; i < 3; i++)
        {
            doc.GetElementById("w").AppendChild(doc.CreateElement("span"));
            p.GetResolvedValue(doc.GetElementById("w"), "width");
        }

        Assert.True(p.IsAnimating);
        p.Advance(100);
        Assert.Equal(["animationcancel"], log);
    }

    [Fact]
    public void AnInheritKeyframeFollowsTheParent()
    {
        InteractivePage p = Make(out MutableDocument doc);
        MutableNode parent = doc.GetElementById("p"), k = doc.GetElementById("k");
        parent.SetAttribute("style", "column-count:2");
        p.Advance(0);
        Assert.Equal("3", p.GetResolvedValue(k, "column-count"));

        parent.SetAttribute("style", "column-count:10");
        Assert.Equal("9", p.GetResolvedValue(k, "column-count"));
    }
}

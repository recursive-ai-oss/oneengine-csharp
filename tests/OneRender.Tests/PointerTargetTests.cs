using OneRender.Image;
using OneRender.Interaction;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>Where pointer and mouse events go when capture changes and when the element under the pointer is taken out.</summary>
public class PointerTargetTests
{
    private static (InteractivePage Page, MutableDocument Doc, List<string> Log) Load(string body)
    {
        var md = MutableDocument.Parse("<!DOCTYPE html><style>body{margin:0}div{width:100px;height:50px}#p{height:auto}</style><body>" + body);
        InteractivePage p = InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300 });
        return (p, md, []);
    }

    private static void Listen(InteractivePage p, MutableDocument md, List<string> log, string id, params string[] types)
    {
        foreach (string type in types)
        {
            p.Events.AddEventListener(EventTarget.Of(p.NodeOf(md.GetElementById(id))), type, _ => log.Add(type + "@" + id));
        }
    }

    [Fact]
    public void BoundaryEventsOfASetCaptureComeBeforeGotPointerCapture()
    {
        var (p, md, log) = Load("<div id=a></div><div id=b></div>");
        foreach (string id in new[] { "a", "b" })
        {
            Listen(p, md, log, id, "pointerover", "pointerout", "gotpointercapture");
        }

        p.HandlePointer(Ix.Down(10, 10, 1));
        p.SetPointerCapture(1, p.NodeOf(md.GetElementById("b")));
        log.Clear();
        p.HandlePointer(Ix.Move(11, 10, 2, MouseButtons.Primary));
        Assert.Equal(["pointerout@a", "pointerover@b", "gotpointercapture@b"], log);
    }

    [Theory]
    [InlineData("pointerover")]
    [InlineData("pointermove")]
    public void TheParentHearsTheMouseEventOfAPointerWhoseTargetAListenerRemoved(string removeOn)
    {
        var (p, md, log) = Load("<div id=p><div id=c></div></div>");
        MutableNode child = md.GetElementById("c");
        p.Events.AddEventListener(EventTarget.Of(p.NodeOf(child)), removeOn, _ => child.Remove());
        Listen(p, md, log, "p", "mousemove");
        p.HandlePointer(Ix.Move(10, 10, 1));
        Assert.Equal(["mousemove@p"], log);
    }

    [Fact]
    public void SpaceClicksOnlyTheElementItWentDownOn()
    {
        var (p, md, log) = Load("<button id=a>a</button><button id=b>b</button>");
        Listen(p, md, log, "a", "click");
        Listen(p, md, log, "b", "click");
        p.Focus(p.NodeOf(md.GetElementById("a")));
        p.HandleKey(Ix.Key(" "));
        p.Focus(p.NodeOf(md.GetElementById("b")));
        p.HandleKey(Ix.Key(" ", false));
        Assert.Empty(log);
        p.HandleKey(Ix.Key(" "));
        p.HandleKey(Ix.Key(" ", false));
        Assert.Equal(["click@b"], log);
    }
}

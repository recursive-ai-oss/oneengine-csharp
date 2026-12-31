using System.Linq;
using OneRender.Image;
using OneRender.Layout;
using OneRender.Interaction;
using OneRender.TestSupport;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Events;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>Clicks on scroll buttons and markers (CSS Overflow 5 section 3): what the page's scripts and default actions see.</summary>
public class ScrollPartClickTests
{
    private static (MutableDocument Doc, InteractivePage Page) Open(string html)
    {
        MutableDocument md = MutableDocument.Parse("<!DOCTYPE html><style>body{margin:0}</style>" + html);
        return (md, InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300, Scrollbars = Layout.ScrollbarMode.Hidden }));
    }

    private static void Click(InteractivePage p, double x, double y)
    {
        p.HandlePointer(Ix.Move(x, y));
        p.HandlePointer(Ix.Down(x, y));
        p.HandlePointer(Ix.Up(x, y));
    }

    private sealed class Follow : ActivationBehavior
    {
        public int Count;

        public override void Activate(MutableNode element, RecursiveAI.OneHtml.Events.DomEvent e) => Count++;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AButtonThatScrollsKeepsTheClickFromTheLinkAroundIt(bool scrolls)
    {
        (MutableDocument md, InteractivePage p) = Open("<style>a{display:block}#s{width:100px;height:50px;white-space:nowrap}"
            + "#s span{display:inline-block;width:300px;height:10px}#s::scroll-button(inline-end){content:'';position:absolute;top:0;left:0;width:20px;height:20px}</style>"
            + $"<a id=a href='#x'><div id=s style='overflow:{(scrolls ? "auto" : "visible")}'><span></span></div></a>");
        MutableNode a = md.DocumentElement.LastChild.FirstChild;
        var follow = new Follow();
        a.SetActivationBehavior(follow);
        Click(p, 10, 10);
        Assert.Equal(scrolls ? 0 : 1, follow.Count);
    }

    [Fact]
    public void AClickOnAButtonOrMarkerIsAClickOnItsElement()
    {
        (MutableDocument md, InteractivePage p) = Open("<style>#s{height:100px;width:100px;overflow:scroll;scroll-marker-group:before}#s::scroll-marker-group{height:10px}"
            + "#t{height:100px;width:200px}#s::scroll-button(right){content:'';height:10px;width:10px}#t::scroll-marker{content:'';height:10px;width:10px;display:block}</style>"
            + "<div id=s><div id=t></div></div>");
        MutableNode s = md.DocumentElement.LastChild.FirstChild;
        int scroller = 0, target = 0;
        s.AddEventListener("click", _ => scroller++);
        s.FirstChild.AddEventListener("click", _ => target++);
        Click(p, 5, 115);
        Assert.Equal((1, 0), (scroller, target));
        Click(p, 5, 5);
        Assert.Equal((2, 1), (scroller, target));
    }

    [Fact]
    public void EventsOnAMarkerNameItAsThePseudoElement()
    {
        (MutableDocument md, InteractivePage p) = Open("<style>#s{width:200px;height:100px;overflow:scroll;scroll-marker-group:before}#s::scroll-marker-group{height:20px}"
            + "li{height:100px}li::scroll-marker{content:'S';display:block;width:40px;height:20px}</style><ul id=s><li id=a>x</li></ul>");
        MutableNode item = md.GetElementById("a");
        var seen = new List<string>();
        foreach (string type in new[] { "pointerdown", "mousedown", "mouseup", "click", "dblclick", "mouseover" })
        {
            item.AddEventListener(type, e => seen.Add(e.Type + " " + (p.TryGetEventPseudoElement(e, out PseudoElementTarget pseudo, out _) ? pseudo : PseudoElementTarget.None)));
        }

        bool own = false;
        item.AddEventListener("pointerdown", e => own = e.HasOwnActivation);
        Rect box = p.GetScrollControls(Ix.Id(p, "s")).Single(c => c.Kind == ScrollControlKind.Marker).Bounds;
        double x = box.X + 5, y = box.Y + 5;
        Click(p, x, y);
        Click(p, x, y);

        Assert.True(own);
        Assert.Contains("click ScrollMarker", seen);
        Assert.Contains("dblclick ScrollMarker", seen);
        Assert.Contains("pointerdown ScrollMarker", seen);
        Assert.Contains("mouseup ScrollMarker", seen);
        Assert.Contains("mouseover None", seen);
        Assert.DoesNotContain("mouseover ScrollMarker", seen);
    }

    [Fact]
    public void APressOnAMarkerClearsTheSelection()
    {
        (MutableDocument md, InteractivePage p) = Open("<style>#s{width:200px;height:100px;overflow:scroll;scroll-marker-group:before}"
            + "#s div{height:100px}#s div::scroll-marker{content:'';display:inline-block;width:50px;height:50px}</style><div id=s><div>Hello</div><div>World</div></div>");
        MutableNode first = md.DocumentElement.LastChild.FirstChild.FirstChild;
        Assert.Equal("before links", p.GetResolvedValue(first.Parent, "scroll-marker-group"));
        Assert.True(p.SetBaseAndExtent(first, 0, first, 1));
        Click(p, 20, 20);
        Assert.False(p.TryGetSelectionRange(out _, out _, out _, out _));
    }
}

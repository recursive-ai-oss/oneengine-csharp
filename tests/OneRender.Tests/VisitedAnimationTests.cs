using System.Globalization;
using System.Text;
using OneRender.Image;
using OneRender.Interaction;
using OneRender.Painting;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>
/// Selectors 4 section 8.3: nothing a page can ask about differs between a visited and an unvisited link, while animations and transitions
/// run. Only the paint does.
/// </summary>
public class VisitedAnimationTests
{
    private const string Page = "<!DOCTYPE html><style>body{margin:0}"
        + "@keyframes k{from{color:rgb(10,10,10);background-color:rgb(10,10,10);width:10px}to{color:rgb(20,20,20);background-color:rgb(20,20,20);width:20px}}"
        + "@keyframes w{from{width:10px}to{width:20px}}"
        + "a{display:block;color:rgb(0,0,100);height:20px}a::before{content:'b';transition:color 100s linear}span{transition:color 100s linear}"
        + "#anim{animation:k 1000s -500s steps(2,end)}#held{animation:k 1000s -500s steps(2,end)}#wide{animation:w 1000s -500s steps(2,end)}"
        + "#move{transition:color 100s linear,width 100s linear;width:100px}#move.on{color:rgb(0,100,0);width:200px}"
        + "a:visited{color:rgb(200,0,0);border-color:rgb(1,2,3)}#held:visited{color:rgb(0,128,0)!important}</style>"
        + "<a id=anim href=/a><span id=inside>x</span></a><a id=held href=/h>h</a><a id=wide href=/w>w</a><a id=move href=/m><span id=child>m</span></a>";

    private static InteractivePage Create(bool visited, out MutableDocument doc, List<string> events)
    {
        doc = MutableDocument.Parse(Page);
        var page = InteractivePage.Create(doc, new HtmlPageOptions(FontProviders.CreateDefault())
        {
            ViewportWidth = 200,
            ViewportHeight = 100,
            VisitedLinks = visited ? _ => true : null,
        });
        foreach (string type in (string[])["animationstart", "animationcancel", "transitionrun", "transitionstart", "transitioncancel", "transitionend"])
        {
            page.Events.AddEventListener(EventTarget.Of(page.Page.Document.Root), type, e => events.Add(e.Type));
        }

        return page;
    }

    private static string Observe(InteractivePage page, MutableDocument doc)
    {
        var s = new StringBuilder();
        foreach (string id in (string[])["anim", "inside", "held", "wide", "move", "child"])
        {
            MutableNode n = doc.GetElementById(id);
            s.Append(id);
            foreach (string property in (string[])["color", "background-color", "border-top-color", "outline-color", "width"])
            {
                s.Append(' ').Append(page.GetResolvedValue(n, property));
            }

            s.Append(' ').Append(page.GetResolvedValue(n, "color", PseudoElementTarget.Before)).Append(' ').Append(page.GetBoundingClientRect(n)).Append('\n');
        }

        foreach (PageAnimation a in page.GetAnimations())
        {
            s.Append(CultureInfo.InvariantCulture, $"{a.Origin} {a.AnimationName}{a.TransitionProperty} {a.PseudoElement} {a.PlayState} {a.CurrentTime}");
            foreach (AnimationKeyframe frame in a.GetKeyframes())
            {
                s.Append(CultureInfo.InvariantCulture, $" [{frame.ComputedOffset} {string.Join(';', frame.Values)}]");
            }

            s.Append('\n');
        }

        return s.ToString();
    }

    private static List<string> Run(bool visited, bool toldLater)
    {
        var events = new List<string>();
        InteractivePage page = Create(visited && !toldLater, out MutableDocument doc, events);
        var seen = new List<string>();
        page.Flush();
        page.Advance(0);
        page.Advance(16);
        seen.Add(Observe(page, doc));
        if (toldLater)
        {
            page.SetVisitedLinks(visited ? _ => true : null);
            page.Flush();
            page.Advance(32);
        }
        else
        {
            page.Advance(32);
        }

        seen.Add(Observe(page, doc));
        doc.GetElementById("move").SetAttribute("class", "on");
        page.Flush();
        page.Advance(48);
        page.Advance(50_000);
        seen.Add(Observe(page, doc));
        page.Advance(200_000);
        seen.Add(Observe(page, doc));
        seen.Add(string.Join(',', events));
        return seen;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void APageCannotTellAVisitedLinkFromAnUnvisitedOne(bool toldLater)
    {
        List<string> unvisited = Run(false, toldLater), visited = Run(true, toldLater);

        Assert.Equal(unvisited, visited);
        Assert.Contains("anim rgb(15, 15, 15) rgb(15, 15, 15)", unvisited[0]);
        Assert.Contains("held rgb(15, 15, 15)", unvisited[0]);
        Assert.Contains("transitionend", unvisited[^1]);
    }

    private static (int, int, int) Painted(InteractivePage page, int x, int y)
    {
        var list = new RetainedDisplayList();
        page.Repaint(new Painter(), list, new PaintOptions(100, 100) { Fonts = page.Page.Options.Fonts });
        byte[] p = DisplayListRasterizer.Render(list.Current, 100, 100, new RasterOptions()).Pixels;
        int at = ((y * 100) + x) * 4;
        return (p[at], p[at + 1], p[at + 2]);
    }

    // The squares show their element's color: an animation runs on a visited link as on another, and where nothing animates the
    // :visited color is painted, without blending through the unvisited one while a transition runs.
    [Theory]
    [InlineData("animation:k 1000s linear", "", 100, 100)]
    [InlineData("animation:k 1000s linear", "!important", 200, 200)]
    [InlineData("transition:color 100s linear", "", 200, 200)]
    [InlineData("", "", 200, 200)]
    public void TheVisitedColorIsPainted(string motion, string importance, int atRest, int later)
    {
        var doc = MutableDocument.Parse("<!DOCTYPE html><style>body{margin:0}@keyframes k{from,to{color:rgb(100,0,0)}}a{display:block;color:rgb(0,0,100);" + motion
            + "}a.on{color:rgb(0,50,0)}a:visited{color:rgb(200,0,0)" + importance + "}div,span{display:block;width:40px;height:40px;background:currentColor}"
            + "a::before{content:'';display:block;height:20px;background:currentColor}</style><a id=a href=/seen><span></span></a>");
        var page = InteractivePage.Create(doc, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 100, ViewportHeight = 100 });
        page.SetVisitedLinks(_ => true);
        page.Flush();
        page.Advance(0);
        page.Advance(16);
        Assert.Equal(atRest, Painted(page, 10, 40).Item1);

        doc.GetElementById("a").SetAttribute("class", "on");
        page.Flush();
        page.Advance(32);
        page.Advance(1000);
        Assert.Equal((later, 0, 0), Painted(page, 10, 40));
        Assert.Equal((later, 0, 0), Painted(page, 10, 10));
    }

    // An inline svg and generated text in a visited link take its painted color.
    [Theory]
    [InlineData("<svg width=40 height=40 style='display:block'><rect width=40 height=40 fill=currentColor /></svg>")]
    [InlineData("<svg width=40 height=40 style='display:block;fill:currentColor'><rect width=40 height=40 /></svg>")]
    [InlineData("<span></span>")]
    public void WhatTakesTheLinksColorIsPaintedWithTheVisitedOne(string content)
    {
        var page = InteractivePage.Create("<!DOCTYPE html><style>body{margin:0}a{display:block;color:rgb(0,0,100);font:40px/40px Ahem,sans-serif}a:visited{color:rgb(200,0,0)}"
            + "span::before{content:'';display:block;width:40px;height:40px;background:currentColor}</style><a href=/seen>" + content + "</a>",
            new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 100, ViewportHeight = 100 });
        page.SetVisitedLinks(_ => true);
        page.Flush();

        Assert.Equal((200, 0, 0), Painted(page, 10, 10));
    }

    // Only the :visited color changes with the class: nothing the page can read moves, and the boxes below are painted again.
    [Fact]
    public void AChangeOfTheVisitedColorAloneRepaintsWhatInheritsIt()
    {
        var doc = MutableDocument.Parse("<!DOCTYPE html><style>body{margin:0}a{color:rgb(0,0,100)}a:visited{color:rgb(200,0,0)}a.on:visited{color:rgb(100,0,0)}"
            + "div{width:40px;height:40px;background:currentColor}</style><a id=a href=/seen><div></div></a>");
        var page = InteractivePage.Create(doc, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 100, ViewportHeight = 100 });
        page.SetVisitedLinks(_ => true);
        var painter = new Painter();
        var list = new RetainedDisplayList();
        var options = new PaintOptions(100, 100) { Fonts = page.Page.Options.Fonts };
        int Red()
        {
            page.Repaint(painter, list, options);
            return DisplayListRasterizer.Render(list.Current, 100, 100, new RasterOptions()).Pixels[((20 * 100) + 10) * 4];
        }

        page.Flush();
        Assert.Equal(200, Red());
        doc.GetElementById("a").SetAttribute("class", "on");
        page.Flush();
        Assert.Equal(100, Red());
        Assert.Equal("rgb(0, 0, 100)", page.GetResolvedValue(doc.GetElementById("a"), "color"));
    }
}

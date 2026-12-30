using System.Collections.Generic;
using OneRender.Image;
using OneRender.Interaction;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>A state-preserving move changes styles like any other change (CSS Transitions 1 section 3), and hover follows with the next frame.</summary>
public class MoveBeforeTests
{
    private static InteractivePage Make(string html, out MutableDocument doc)
    {
        InteractivePage p = InteractivePage.Create(MutableDocument.Parse(html), new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 800, ViewportHeight = 600 });
        doc = p.MutableDocument!;
        return p;
    }

    [Theory]
    [InlineData("layout")]
    [InlineData("style")]
    [InlineData("frame")]
    public void AStyleChangeMadeByMoveBeforeStartsATransition(string how)
    {
        InteractivePage p = Make("<!DOCTYPE html><style>body{margin:0}section{position:relative}"
            + "#item{width:100px;height:100px;background:green;transition:left 10s steps(1,jump-both);position:absolute;left:0}#new #item{left:400px}</style>"
            + "<body><section id=old>\n    <div id=item></div>\n  </section>\n  <section id=new>\n  </section>", out MutableDocument doc);
        MutableNode item = doc.GetElementById("item");
        p.Advance(0);
        Assert.Equal(0, p.GetBoundingClientRect(item).X);

        List<string> log = [];
        doc.GetElementById("new").MoveBefore(item, default);
        foreach (string type in new[] { "transitionrun", "transitionstart", "transitioncancel" })
        {
            p.Events.AddEventListener(EventTarget.Of(p.NodeOf(item)), type, e => log.Add(e.Type));
        }

        if (how == "layout")
        {
            p.GetBoundingClientRect(item);
        }
        else if (how == "style")
        {
            p.FlushStyles();
        }

        Assert.Equal("", p.Page.MutationFallbackReason ?? "");
        p.Advance(16);
        p.Advance(32);
        Assert.Equal("transitionrun,transitionstart", string.Join(',', log));
        Assert.Equal(200, p.GetBoundingClientRect(item).X);
    }

    [Fact]
    public void RemovingAndInsertingAgainStartsNoTransition()
    {
        InteractivePage p = Make("<!DOCTYPE html><style>#item{transition:margin-left 10s}#new #item{margin-left:400px}</style>"
            + "<body><div id=old><div id=item>x</div></div><div id=new></div>", out MutableDocument doc);
        MutableNode item = doc.GetElementById("item");
        p.Advance(0);
        List<string> log = [];
        p.Events.AddEventListener(EventTarget.Of(p.NodeOf(item)), "transitionrun", e => log.Add(e.Type));
        item.Remove();
        doc.GetElementById("new").AppendChild(item);
        p.Advance(16);
        p.Advance(32);
        Assert.Empty(log);
        Assert.Equal("400px", p.GetResolvedValue(item, "margin-left"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AStyleQueryDoesNotPutAStationaryPointerOverANewElement(bool frameBetween)
    {
        InteractivePage p = Make("<!DOCTYPE html><style>body{margin:0}.c{width:100px;height:100px;color:blue}.i:hover .c{color:red}</style>"
            + "<body><div id=w><div class=i><div class=c id=a></div></div></div>", out MutableDocument doc);
        p.Advance(0);
        p.HandlePointer(new PointerInput { Action = PointerAction.Move, X = 5, Y = 5, Time = 1 });
        Assert.Equal("rgb(255, 0, 0)", p.GetResolvedValue(doc.GetElementById("a"), "color"));

        MutableNode body = doc.GetElementById("w").Parent;
        doc.GetElementById("w").Remove();
        if (frameBetween)
        {
            p.Advance(10);
        }

        body.SetInnerHtml("<div><div class=i><div class=c id=b></div></div></div>");
        MutableNode b = doc.GetElementById("b");
        var styles = p.FlushStyles();
        Assert.Equal("blue", styles.GetStyle(styles.Document.GetElementById("b")).GetPropertyValue("color"));

        p.Advance(20);
        Assert.Equal("rgb(255, 0, 0)", p.GetResolvedValue(b, "color"));
    }
}

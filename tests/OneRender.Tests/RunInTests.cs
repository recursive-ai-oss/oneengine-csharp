using OneRender.Image;
using OneRender.Interaction;
using OneRender.Painting;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>display: run-in (CSS Display 3 §7): a run-in sequence joins the inline content of the block that follows it.</summary>
public class RunInTests
{
    private const string Css = "body{margin:0}div{display:block}.r{display:run-in}#t{border:2px solid black}";

    private static InteractivePage Page(string body, string extra = "") => Ix.Page(body, 400, 400, Css + extra);

    [Fact]
    public void TheKeywordComputesAndSerializes()
    {
        InteractivePage p = Page("<div id=r class=r>a</div><div id=t>b</div>");
        Assert.Equal("run-in", p.GetResolvedValue(Ix.Id(p, "r"), "display"));
    }

    [Fact]
    public void ARunInJoinsTheFirstLineOfTheFollowingBlock()
    {
        InteractivePage p = Page("<div id=r class=r>Head</div> <div id=t>Text</div>");
        var r = p.Layout.GetBoundingClientRect(Ix.Id(p, "r"));
        var t = p.Layout.GetBoundingClientRect(Ix.Id(p, "t"));
        Assert.Equal(t.Y + 2, r.Y);
        Assert.Equal(t.X + 2, r.X);
        Assert.True(r.Width > 0 && r.Width < t.Width);
    }

    [Fact]
    public void ABlockInsideTheRunInKeepsItWhereItIs()
    {
        InteractivePage p = Page("<div id=r class=r>Head<div></div></div><div id=t>Text</div>");
        var r = p.Layout.GetBoundingClientRect(Ix.Id(p, "r"));
        var t = p.Layout.GetBoundingClientRect(Ix.Id(p, "t"));
        Assert.True(r.Y < t.Y);
    }

    [Fact]
    public void AnAbsolutelyPositionedBoxBetweenDoesNotStopTheRunIn()
    {
        InteractivePage p = Page("<div id=r class=r>Head</div><div style='position:absolute'></div><div id=t>Text</div>");
        var r = p.Layout.GetBoundingClientRect(Ix.Id(p, "r"));
        var t = p.Layout.GetBoundingClientRect(Ix.Id(p, "t"));
        Assert.Equal(t.Y + 2, r.Y);
    }

    [Fact]
    public void ABlockThatStartsAFormattingContextIsNotRunInto()
    {
        InteractivePage p = Page("<div id=r class=r>Head</div><div id=t style='overflow:hidden'>Text</div>");
        var r = p.Layout.GetBoundingClientRect(Ix.Id(p, "r"));
        var t = p.Layout.GetBoundingClientRect(Ix.Id(p, "t"));
        Assert.True(r.Y < t.Y);
    }

    // A run-in with no block to run into, or one that holds a block, is a block box (the CSS 2.1 drafts, section 9.2.3).
    [Theory]
    [InlineData("<div id=r class=r>Head</div> text<div id=t>T</div>")]
    [InlineData("<div id=r class=r>Head</div>")]
    [InlineData("<div id=r class=r>Head</div><span>mid</span><div id=t>T</div>")]
    [InlineData("<div id=r class=r>Head</div><div id=t style='overflow:hidden'>T</div>")]
    [InlineData("<div style='white-space:pre'><div id=r class=r>Head</div> <div id=t>T</div></div>")]
    [InlineData("<div id=r class=r>Head<div></div></div><div id=t>T</div>")]
    public void ARunInWithNothingToRunIntoIsABlock(string body)
    {
        InteractivePage p = Page(body);
        var r = p.Layout.GetBoundingClientRect(Ix.Id(p, "r"));
        Assert.Equal((0, 400), (r.X, r.Width));
    }

    [Fact]
    public void ALongSequenceOfRunInsIsLookedAtOnce()
    {
        var body = string.Concat(System.Linq.Enumerable.Repeat("<div class=r>a</div>", 20_000)) + "<div id=t>T</div>";
        InteractivePage p = Page(body);
        Assert.True(p.Layout.GetBoundingClientRect(Ix.Id(p, "t")).Height > 0);
    }

    // The block after a run-in stops being next to it, or starts to be, when the document or a style changes.
    [Theory]
    [InlineData("text", "<div id=r class=r>Head</div><div id=t>T</div>")]
    [InlineData("element", "<div id=r class=r>Head</div><div id=t>T</div>")]
    [InlineData("fill", "<div id=r class=r>Head</div> <div id=t>T</div>")]
    [InlineData("space", "<div id=c style='white-space:pre'><div id=r class=r>Head</div><div id=t>T</div></div>")]
    [InlineData("shown", "<div id=r class=r>Head</div><span id=m style='display:none'>mid</span><div id=t>T</div>")]
    [InlineData("inflow", "<div id=r class=r>Head</div><span id=m style='position:absolute'>mid</span><div id=t>T</div>")]
    [InlineData("inflow", "<div id=r class=r>Head</div><span id=m style='float:right'>mid</span><div id=t>T</div>")]
    [InlineData("inflow", "<div id=r class=r>Head</div><div id=m style='display:inline;position:fixed'>mid</div><div id=t>T</div>")]
    [InlineData("inline", "<div id=r class=r>Head</div><div id=m>mid</div><div id=t>T</div>")]
    [InlineData("scroll", "<div id=r class=r>Head</div><div id=t>T</div>")]
    [InlineData("unscroll", "<div id=r class=r>Head</div><div id=t style='overflow:hidden'>T</div>")]
    public void AChangedRunInEqualsAFreshPage(string change, string body)
    {
        string html = "<!DOCTYPE html><style>" + Css + "</style><body>" + body;
        HtmlPageOptions Options() => new(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 400 };
        MutableDocument md = MutableDocument.Parse(html), changed = MutableDocument.Parse(html);
        InteractivePage p = InteractivePage.Create(md, Options());
        Change(md, change);
        Change(changed, change);
        InteractivePage fresh = InteractivePage.Create(changed, Options());
        var a = new DisplayList();
        var b = new DisplayList();
        p.Page.Paint(a);
        fresh.Page.Paint(b);
        Assert.Equal(b.Count, a.Count);
        foreach (string id in (string[])["r", "t"])
        {
            var x = p.Layout.GetBoundingClientRect(Ix.Id(p, id));
            var y = fresh.Layout.GetBoundingClientRect(Ix.Id(fresh, id));
            Assert.Equal((y.X, y.Y, y.Width, y.Height), (x.X, x.Y, x.Width, x.Height));
        }
    }

    private static void Change(MutableDocument md, string change)
    {
        MutableNode t = md.GetElementById("t");
        switch (change)
        {
            case "text":
                t.Parent.InsertBefore(md.CreateTextNode("mid"), t);
                break;
            case "element":
                MutableNode made = md.CreateElement("span");
                made.AppendChild(md.CreateTextNode("mid"));
                t.Parent.InsertBefore(made, t);
                break;
            case "fill":
                t.PreviousSibling.SetTextContent("mid");
                break;
            case "space":
                t.Parent.InsertBefore(md.CreateTextNode(" "), t);
                break;
            case "shown" or "inflow":
                md.GetElementById("m").RemoveAttribute("style");
                break;
            case "scroll":
                t.SetAttribute("style", "overflow:hidden");
                break;
            case "unscroll":
                t.RemoveAttribute("style");
                break;
            default:
                md.GetElementById("m").SetAttribute("style", "display:inline");
                break;
        }
    }
}

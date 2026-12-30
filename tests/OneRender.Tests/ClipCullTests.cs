using System;
using System.Text;
using OneRender.Image;
using OneRender.Interaction;
using OneRender.Painting;
using OneRender.Tree;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>
/// A paint leaves out positioned and atomic boxes far outside the clips of their containing block chain. The pixels must be those of a
/// paint that leaves nothing out, at first paint and after anything that can bring such a box into view.
/// </summary>
public class ClipCullTests
{
    private const int W = 600, H = 420;

    private const string Css = "<!DOCTYPE html><html><head><style>body{margin:0;font:12px sans-serif}" +
        ".clip{overflow:hidden;width:300px;height:100px;border:1px solid #000;position:relative}" +
        ".ab{position:absolute;left:10px;width:80px;height:20px;background:#09f}" +
        ".ib{display:inline-block;width:80px;height:20px;background:#0a5}" +
        ".row{position:relative;height:24px;border-bottom:1px solid #ccc}.row .ab{left:200px;top:2px}</style></head><body>";

    private static byte[] Pixels(DisplayList list) => DisplayListRasterizer.Render(list, W, H, new RasterOptions { Background = PaintColor.White }).Pixels;

    private sealed class Run
    {
        public readonly InteractivePage Page;
        private readonly MutableDocument _doc;
        public readonly Painter Painter = new();
        public readonly RetainedDisplayList List = new();
        public readonly PaintOptions Options;

        public Run(string body)
        {
            var fonts = FontProviders.CreateDefault();
            _doc = MutableDocument.Parse(Css + body);
            Page = InteractivePage.Create(_doc, new HtmlPageOptions(fonts) { ViewportWidth = W, ViewportHeight = H });
            Options = new PaintOptions(W, H) { Fonts = fonts, Scroll = Page.Page.Scroll };
            Page.Repaint(Painter, List, in Options);
        }

        public MutableNode Node(string id) => _doc.Root.QuerySelector("#" + id);

        public Box BoxOf(string id) => Page.Page.Boxes.PrincipalBox(Page.Page.Styled.FindBySource(Page.Page.Document.GetElementById(id).Index));

        // Returns how many items a paint that leaves nothing out has beyond the shown list's.
        public int Check(string what)
        {
            Painter.DisableCulling = true;
            try
            {
                var fresh = new RetainedDisplayList();
                Page.Repaint(new Painter(), fresh, in Options);
                Assert.True(Pixels(fresh.Current).AsSpan().SequenceEqual(Pixels(List.Current)), what + " differs from a paint that leaves nothing out");
                return fresh.Current.Count - List.Current.Count;
            }
            finally
            {
                Painter.DisableCulling = false;
            }
        }

        public void Restyle(string id, string style)
        {
            Node(id).SetAttribute("style", style);
            Page.Repaint(Painter, List, in Options);
            Check(id + " { " + style + " }");
        }
    }

    private static string Far(int count, string cls = "ab", string extra = "")
    {
        var sb = new StringBuilder();
        for (int i = 0; i < count; i++)
        {
            sb.Append("<div class='").Append(cls).Append("' id=f").Append(i).Append(" style='top:").Append(900 + (i * 22)).Append("px;").Append(extra).Append("'>far ").Append(i).Append("</div>");
        }

        return sb.ToString();
    }

    [Fact]
    public void BoxesFarOutsideAClipAreLeftOutOfTheList()
    {
        var run = new Run("<div class=clip id=c>" + Far(100) + "<div class=ab style='top:5px'>near</div></div>");
        int saved = run.Check("first paint");
        Assert.True(saved > 150, $"left out {saved} items, {run.List.Current.Count} shown");
    }

    [Fact]
    public void PositionedContentOfAScrollerShowsAFreshPaintAtEveryPosition()
    {
        var sb = new StringBuilder("<div id=s style='overflow:auto;width:400px;height:300px;position:relative'>");
        for (int i = 0; i < 400; i++)
        {
            sb.Append("<div class=row><span class=ib>a ").Append(i).Append("</span><span class=ab>b ").Append(i).Append("</span>");
            if (i % 31 == 3)
            {
                sb.Append("<div style='position:relative;overflow:hidden;height:20px;width:100px'><i class=ab style='left:0;top:0'>in</i><i class=ab style='top:400px'>out</i></div>");
            }

            sb.Append("</div>");
        }

        var run = new Run(sb.Append("</div>").ToString());
        Assert.True(run.Check("first paint") > 300);
        var rng = new Random(5);
        double y = 0;
        for (int step = 0; step < 40; step++)
        {
            y = step % 3 == 0 ? rng.Next(0, 10000) : Math.Max(0, y + rng.Next(-400, 400));
            run.Page.Page.Scroll.SetOffset(run.BoxOf("s"), 0, y);
            Assert.True(run.Painter.PatchScroll(run.List) >= 0);
            run.Check("scrolled to " + y);
        }
    }

    [Theory]
    [InlineData("overflow-x:clip;overflow-y:visible")]
    [InlineData("overflow:visible")]
    [InlineData("overflow:clip;overflow-clip-margin:1000px")]
    [InlineData("overflow:visible;contain:paint")]
    public void AClipThatDoesNotCutAtItsPaddingBoxHidesNothing(string overflow)
    {
        new Run("<div class=clip style='" + overflow + "'><div class=ab style='top:380px'>shown below</div></div>").Check(overflow);
    }

    [Theory]
    [InlineData("top:900px;transform:translateY(-880px)")]
    [InlineData("top:900px;translate:0 -880px")]
    [InlineData("top:900px;box-shadow:0 -900px 0 0 #f00")]
    [InlineData("top:900px;outline:2px solid #f00;outline-offset:900px")]
    [InlineData("top:900px;margin-top:-880px")]
    [InlineData("top:-880px;position:relative")]
    [InlineData("position:sticky;top:10px;margin-top:900px")]
    [InlineData("position:fixed;top:300px")]
    public void ABoxThatReachesTheViewFromFarAwayIsPainted(string style)
    {
        new Run("<div class=clip><div class=ab style='" + style + "'>moved</div></div>").Check(style);
        new Run("<div class=clip><div class=ib style='" + style + "'>moved</div></div>").Check("inline-block " + style);
    }

    [Theory]
    [InlineData("<i style='display:block;width:10px;height:10px;box-shadow:0 -900px 0 20px #f00'></i>")]
    [InlineData("<i style='display:block;width:10px;height:10px;outline:900px solid #f00'></i>")]
    [InlineData("<b style='display:block;text-shadow:0 -895px #f00'>shadow</b>")]
    [InlineData("<div style='margin-top:-890px'>pulled up</div>")]
    [InlineData("<div style='position:relative;top:-890px'>relative</div>")]
    [InlineData("<svg width=20 height=20 style='overflow:visible'><rect y=-900 width=20 height=20 fill=red></rect></svg>")]
    public void WhatABoxHoldsMayReachTheView(string inner)
    {
        new Run("<div class=clip><div class=ab style='top:900px'>" + inner + "</div></div>").Check(inner);
    }

    [Fact]
    public void AnSvgWithVisibleOverflowAndATransformedAncestorArePainted()
    {
        new Run("<div class=clip><svg width=20 height=20 style='overflow:visible;position:absolute;top:900px'><rect y=-890 width=20 height=20 fill=red></rect></svg></div>").Check("svg");
        new Run("<div class=clip><div style='transform:translateY(-880px)'><div class=ab style='top:900px'>moved</div></div></div>").Check("transformed ancestor");
        new Run("<div class=clip style='transform:translateY(200px)'><div class=ab style='top:900px'>far</div><div class=ab style='top:5px'>near</div></div>").Check("transformed clip");
        new Run("<div class=clip style='transform:scale(1)'><div style='position:fixed;top:5px' class=ab>fixed in transform</div>" + Far(3) + "</div>").Check("fixed in transform");
    }

    [Fact]
    public void ABoxAnchoredInAScrolledListIsShownWhereItsAnchorIs()
    {
        var run = new Run("<div style='position:relative;overflow:hidden;width:400px;height:300px'><div id=s style='overflow:auto;width:200px;height:200px'>" +
            "<div style='height:900px'></div><div style='anchor-name:--a;height:20px;background:#fc0'>anchor</div><div style='height:900px'></div></div>" +
            "<div class=ab style='position-anchor:--a;top:anchor(top);left:250px'>follows</div></div>");
        run.Check("first paint");
        foreach (double y in new[] { 850.0, 900, 300, 0 })
        {
            run.Page.Page.Scroll.SetOffset(run.BoxOf("s"), 0, y);
            run.Page.SyncAnchorScroll();
            run.Page.Repaint(run.Painter, run.List, in run.Options);
            Assert.True(run.Painter.PatchScroll(run.List) >= 0);
            run.Check("anchor scrolled to " + y);
        }
    }

    [Fact]
    public void ALeftOutBoxComesBackWhenAChangeBringsItIntoView()
    {
        foreach (string style in new[]
        {
            "top:10px", "top:900px;transform:translateY(-880px)", "top:900px;margin-top:-880px", "top:900px;box-shadow:0 -890px 0 0 #f00",
            "top:900px;height:900px;margin-top:-850px", "top:900px;position:relative;top:-60px",
        })
        {
            var run = new Run("<div class=clip id=c>" + Far(20) + "<div class=ab style='top:5px'>near</div></div>");
            run.Restyle("f0", style);
        }

        foreach (string style in new[] { "height:1400px", "overflow:visible", "overflow:clip;overflow-clip-margin:900px", "height:100px;transform:translateY(1px)" })
        {
            var run = new Run("<div class=clip id=c>" + Far(20) + "</div>");
            run.Restyle("c", style);
        }
    }

    [Theory]
    [InlineData("flex")]
    [InlineData("grid")]
    public void AnAnonymousItemFarOutsideAClipPaints(string display)
    {
        new Run("<div class=clip><div style='position:absolute;top:900px;outline:1px solid;display:" + display + "'>anonymous item</div></div>").Check(display);
    }

    [Fact]
    public void ContentThatMovesUpInsideAClipIsPainted()
    {
        var run = new Run("<div class=clip id=c><div id=spacer style='height:900px'></div>" +
            "<div class=ib id=a>one</div><div style='position:relative'><span class=ab>two</span>x</div></div>");
        run.Check("first paint");
        run.Restyle("spacer", "height:10px");
        run.Restyle("spacer", "height:900px");
        run.Node("spacer").Remove();
        run.Page.Repaint(run.Painter, run.List, in run.Options);
        run.Check("spacer removed");
    }

    [Fact]
    public void ContentThatGrowsIntoViewIsPainted()
    {
        var run = new Run("<div class=clip><div class=ab id=g style='top:-600px;height:auto'><span id=t>x</span></div><div class=ab style='top:5px;left:200px'>near</div></div>");
        run.Check("first paint");
        var sb = new StringBuilder();
        for (int i = 0; i < 45; i++)
        {
            sb.Append("line ").Append(i).Append("<br>");
        }

        run.Node("t").SetInnerHtml(sb.ToString());
        run.Page.Repaint(run.Painter, run.List, in run.Options);
        run.Check("grown");
    }
}

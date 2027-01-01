using System;
using System.Linq;
using OneRender.Image;
using OneRender.Interaction;
using OneRender.Painting;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

// Changes that are patched into the list although the page has something a patch once could not account for: an image the host does not
// supply, a root that grows, and a decoration that comes and goes with its box.
public sealed class PatchReachTests
{
    private const int W = 400, H = 300;

    internal sealed class View
    {
        private readonly PaintOptions _options;

        public MutableDocument Document { get; }

        public InteractivePage Page { get; }

        public Painter Painter { get; } = new();

        public RetainedDisplayList List { get; } = new();

        public View(string html)
        {
            var fonts = FontProviders.CreateDefault();
            Document = MutableDocument.Parse("<!DOCTYPE html>" + html);
            Page = InteractivePage.Create(Document, new HtmlPageOptions(fonts) { ViewportWidth = W, ViewportHeight = H, Scrollbars = Layout.ScrollbarMode.Hidden }, null);
            _options = new PaintOptions(W, H) { Fonts = fonts, Scroll = Page.Page.Scroll };
            Page.Repaint(Painter, List, in _options);
        }

        public MutableNode Element(string selector) => Document.Root.QuerySelector(selector);

        public void Hover(double x, double y, double time) => Page.HandlePointer(new PointerInput { Action = PointerAction.Move, X = x, Y = y, Time = time });

        // Repaints after a change and holds the list, its pixels and what the painter reports against a full paint of the same state.
        public void Check(bool? patched, string where)
        {
            int before = Painter.PatchedPaints + Painter.UnitRepaints;
            Page.Repaint(Painter, List, in _options);
            var fresh = new Painter();
            var full = new RetainedDisplayList();
            fresh.Paint(Page.Page.Fragments, full, in _options);
            var damage = new DamageRegion();
            DisplayList.ComputeDamage(full.Current, List.Current, damage);
            Assert.True(damage.Count == 0, where + ": the list differs from a painted one");
            Assert.True(DisplayListRasterizer.Render(List.Current, W, H, new RasterOptions()).Pixels.AsSpan()
                .SequenceEqual(DisplayListRasterizer.Render(full.Current, W, H, new RasterOptions()).Pixels), where + ": the pixels differ");
            Assert.Equal(fresh.Diagnostics.Items.Order(), Painter.Diagnostics.Items.Order());
            Assert.True(patched is null || (Painter.PatchedPaints + Painter.UnitRepaints > before) == patched, $"{where}: patched is {!patched}, decline {Painter.LastPatchDecline} at {Painter.LastReclassifyFragment} {(Painter.LastReclassifyFragment >= 0 ? Page.Page.Fragments.Boxes.Make(Page.Page.Fragments.BoxOf(Painter.LastReclassifyFragment)).Node.TagName : "")}");
        }
    }

    [Theory]
    [InlineData("flex")]
    [InlineData("grid")]
    public void AChangeInAFlexOrGridContainerWithTextOverflowIsPatched(string display)
    {
        var view = new View("<style>body{margin:8px;font-size:10px}#a{display:" + display + ";width:80px;overflow:hidden;white-space:nowrap;text-overflow:ellipsis}p{margin:4px 0}</style>"
            + "<a id=a><span id=s>a label that is much wider than its box</span></a>" + string.Concat(Enumerable.Repeat("<p>more</p>", 8)));
        view.Element("#s").SetAttribute("style", "color:#800");
        view.Check(true, "recoloured");
        view.Element("#a").SetAttribute("style", "color:#080");
        view.Check(true, "container recoloured");
    }

    private const string Missing = "<style>body{margin:8px;font-size:10px}#m{background:url(gone.png) #ccc;width:100px;height:20px}p{margin:4px 0}</style>";

    [Theory]
    [InlineData("<div id=m>one</div>")]
    [InlineData("<style>body{background:url(gone.png) #eee}</style><div id=m style='background:red'>one</div>")]
    public void APageWithAMissingBackgroundIsPatched(string body)
    {
        var view = new View(Missing + body + "<p id=other>other</p><p>more</p><p>more</p><p>more</p>");
        Assert.NotEmpty(view.Painter.Diagnostics.Items);

        view.Element("#other").SetAttribute("style", "color:#080");
        view.Check(true, "another box");
        view.Element("#other").SetAttribute("style", "color:#008;background:#ffc");
        view.Check(true, "another box again");

        // The box that reports is painted again, and says what it said.
        view.Element("#m").SetAttribute("style", view.Element("#m").GetAttribute("style") + ";color:#800");
        view.Check(true, "the reporting box");
    }

    [Fact]
    public void ABoxThatStopsReportingIsPaintedInFull()
    {
        var view = new View(Missing + "<div id=m>one</div><p>more</p><p>more</p><p>more</p>");
        view.Element("#m").SetAttribute("style", "background:red");
        view.Check(false, "the background went");
        Assert.Empty(view.Painter.Diagnostics.Items);
    }

    [Fact]
    public void AddingBesideAMissingBackgroundIsPatchedAndRemovingItIsNot()
    {
        var view = new View(Missing + "<div id=c><div id=m>one</div></div><div id=list><p>a</p><p>b</p></div><p>more</p><p>more</p><p>more</p>");
        MutableNode added = view.Document.CreateElement("p");
        added.SetAttribute("style", "color:#080");
        view.Element("#list").AppendChild(added);
        view.Check(true, "added");

        view.Element("#m").Remove();
        view.Page.Repaint(view.Painter, view.List, new PaintOptions(W, H) { Fonts = FontProviders.CreateDefault(), Scroll = view.Page.Page.Scroll });
        Assert.Empty(view.Painter.Diagnostics.Items);
    }

    [Theory]
    [InlineData("")]
    [InlineData("<style>html{background:#eee}body{border:2px solid red}</style>")]
    [InlineData("<style>body{background:#eee;border-left:3px solid blue}</style>")]
    [InlineData("<style>html{background:linear-gradient(red,white) no-repeat}</style>")]
    public void ADocumentThatGrowsAndShrinksIsPatched(string style)
    {
        var view = new View("<style>body{margin:8px;font-size:10px}p{margin:4px 0}</style>" + style + "<p>a</p><p>b</p><p>c</p><p>d</p><div id=last style='height:20px;background:green'></div>");
        view.Element("#last").SetAttribute("style", "height:60px;background:green");
        view.Check(true, "grown");
        view.Element("#last").SetAttribute("style", "height:10px;background:green");
        view.Check(true, "shrunk");
    }

    [Theory]
    [InlineData("a:hover{text-decoration:underline}", "a <b>bold</b> link")]
    [InlineData("a:hover{text-decoration:underline;color:#800}", "a link that is long enough to break over more than one line of this narrow page")]
    [InlineData("a{text-decoration:underline}a:hover{text-decoration:none}", "a <span>nested <i>deeply</i></span> link")]
    [InlineData("a:hover{text-decoration:underline}", "a link <span style='display:inline-block'>with a box</span>")]
    public void AHoveredLinksUnderlineIsPatched(string rule, string content)
    {
        var view = new View("<style>body{margin:0;font-size:10px;width:200px}p{margin:0}a{text-decoration:none}" + rule + "</style><p><a href=x>" + content + "</a></p>"
            + string.Concat(Enumerable.Repeat("<p>more</p>", 8)));
        for (int i = 0; i < 2; i++)
        {
            int items = view.List.Current.Count;
            view.Hover(3, 5, 10 + (i * 100));
            view.Check(true, "hovered");
            Assert.NotEqual(items, view.List.Current.Count);
            view.Hover(300, 200, 60 + (i * 100));
            view.Check(true, "left");
        }
    }

    // The block's text is decorated by the link but is not inside the link's own pieces.
    [Fact]
    public void AnUnderlinedLinkAroundABlockShowsTheSameAsAFullPaint()
    {
        var view = new View("<style>body{margin:0;font-size:10px}a{text-decoration:none}a:hover{text-decoration:underline}</style><a href=x>before<div>inside</div>after</a>"
            + string.Concat(Enumerable.Repeat("<p>more</p>", 8)));
        int items = view.List.Current.Count;
        view.Hover(3, 5, 10);
        view.Check(true, "hovered");
        Assert.True(view.List.Current.Count > items, "nothing was underlined");
        view.Hover(300, 200, 100);
        view.Check(true, "left");
    }
}

// Counted alone: nothing else may allocate or collect meanwhile.
[Collection("AllocationCounts")]
public sealed class PatchReachAllocationTests
{
    private const int W = 400, H = 300;

    // Hovering on a page with a missing image and a table with collapsed borders is patched, but for the paint that now and then clears out what
    // replaced ranges left behind; the patches allocate nothing once warm.
    [Theory]
    [InlineData("link")]
    [InlineData("<div>a block in a link</div>")]
    public void HoveringALinkInATableOfAPageWithAMissingImageAllocatesNothingOnceWarm(string content)
    {
        var view = new PatchReachTests.View("<style>body{margin:0;font-size:10px}table{border-collapse:collapse}td{border:1px solid black;width:100px}a{text-decoration:none}a:hover{text-decoration:underline}"
            + "#m{background:url(gone.png) #ccc;height:10px}</style><table><tr><td><a href=x>" + content + "</a></td><td>two</td></tr></table><div id=m></div>" + string.Concat(Enumerable.Repeat("<p>more</p>", 8)));
        var options = new PaintOptions(W, H) { Fonts = FontProviders.CreateDefault(), Scroll = view.Page.Page.Scroll };
        view.Page.Repaint(view.Painter, view.List, in options);
        long painted = 0;
        int patched = 0;
        for (int i = 0; i < 2000; i++)
        {
            view.Hover(i % 2 == 0 ? 5 : 300, i % 2 == 0 ? 6 : 200, i * 100);
            int before = view.Painter.PatchedPaints;
            long start = GC.GetAllocatedBytesForCurrentThread();
            view.Page.Repaint(view.Painter, view.List, in options);
            long bytes = GC.GetAllocatedBytesForCurrentThread() - start;
            view.List.ClearDamage();
            painted += i >= 1000 && view.Painter.PatchedPaints > before ? bytes : 0;
            patched += i >= 1000 ? view.Painter.PatchedPaints - before : 0;
        }

        Assert.True(patched > 950, $"patched {patched}, decline {view.Painter.LastPatchDecline}");
        Assert.True(painted == 0, $"{painted} bytes in {patched} patches");
    }

    // A scale of zero, or a turned back face, comes and goes by the matrix alone.
    [Theory]
    [InlineData("0%,100%{transform:scale(0)}50%{transform:scale(1)}")]
    [InlineData("0%,20%{transform:scaleX(0)}to{transform:scaleX(1)}")]
    [InlineData("from{transform:rotateY(180deg)}to{transform:rotateY(0deg)}")]
    public void AnAnimationThroughShowingNothingIsAlwaysPatched(string keyframes)
    {
        var fonts = FontProviders.CreateDefault();
        InteractivePage page = InteractivePage.Create("<!DOCTYPE html><style>body{margin:0}@keyframes k{" + keyframes + "}"
            + "div{margin:40px;width:60px;height:40px;background:linear-gradient(#36c,#fc3);backface-visibility:hidden;animation:k 1s linear infinite}</style><div>text</div>",
            new HtmlPageOptions(fonts) { ViewportWidth = W, ViewportHeight = H });
        var painter = new Painter();
        var list = new RetainedDisplayList();
        var options = new PaintOptions(W, H) { Fonts = fonts, Scroll = page.Page.Scroll };
        page.Repaint(painter, list, in options);
        for (int t = 0; t <= 2000; t += 100)
        {
            page.Advance(t);
            Assert.True(page.PatchAnimations(painter, list) >= 0, $"at {t} ms the page needs painting again");
            var fresh = new DisplayList();
            new Painter().Paint(page.Page.Fragments, fresh, in options);
            Assert.True(DisplayListRasterizer.Render(fresh, W, H, new RasterOptions()).Pixels.AsSpan()
                .SequenceEqual(DisplayListRasterizer.Render(list.Current, W, H, new RasterOptions()).Pixels), $"at {t} ms the pixels differ");
        }
    }
}

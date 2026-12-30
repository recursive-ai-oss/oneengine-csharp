using System.Linq;
using OneRender.Painting;
using RecursiveAI.OneHtml.Mutation;
using OneRender.Interaction;
using OneRender.Layout;
using OneRender.Style;
using OneRender.Image;
using OneRender.Text;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Css;
using Xunit;

namespace OneRender.Tests;

/// <summary>
/// HTML §15.5.5 (details and summary) and CSS Containment 2 §3: the content of a details element sits in its <c>::details-content</c> box,
/// which skips its contents with <c>content-visibility: hidden</c> while the details is closed.
/// </summary>
public class DetailsContentTests
{
    private static double Height(InteractivePage p, string id) => p.Layout.GetBoundingClientRect(Ix.Id(p, id)).Height;


    [Fact]
    public void ItemsReachedThroughDisplayContentsHaveABlockDisplay()
    {
        const string children = "<summary style='display:inline'>s</summary><div style='display:inline'>c</div></details></div>";
        InteractivePage p = Ix.Page("<style>details[open]::details-content{display:contents}</style>"
            + "<div id=a><details style='display:grid' open>" + children
            + "<div id=b style='display:grid'><details style='display:contents' open>" + children);
        foreach (string id in (string[])["a", "b"])
        {
            var summary = Ix.Id(p, id).FirstElementChild.FirstElementChild;
            Assert.Equal("block", p.GetResolvedValue(summary, "display"));
            Assert.Equal("block", p.GetResolvedValue(summary.NextElementSibling, "display"));
        }
    }

    [Fact]
    public void AClosedDetailsShowsOnlyItsSummaryAndAnOpenOneShowsTheContent()
    {
        InteractivePage closed = Ix.Page("<details id=d><summary id=s>Title</summary><div id=c style='height:50px'>Body</div></details>");
        Assert.True(Height(closed, "s") > 0);
        // HTML rendering section 15.5.4: the content of a closed details has no boxes, so its rectangle is empty.
        Assert.Equal(0, Height(closed, "c"));
        Assert.Equal(Height(closed, "s"), Height(closed, "d"));

        InteractivePage open = Ix.Page("<details id=d open><summary id=s>Title</summary><div id=c style='height:50px'>Body</div></details>");
        Assert.Equal(50, Height(open, "c"));
        Assert.Equal(Height(open, "s") + 50, Height(open, "d"));
    }

    [Fact]
    public void TheSummaryComesFirstWhereverItIsWritten()
    {
        InteractivePage p = Ix.Page("<details id=d open><div id=c style='height:50px'></div><summary id=s>Title</summary></details>");
        Assert.True(p.Layout.GetBoundingClientRect(Ix.Id(p, "s")).Y < p.Layout.GetBoundingClientRect(Ix.Id(p, "c")).Y);
    }

    [Fact]
    public void ContentIsNotFocusableWhileTheDetailsIsClosed()
    {
        InteractivePage closed = Ix.Page("<details><summary id=s>Title</summary><button id=b>Go</button></details>");
        Assert.Equal(["s"], closed.GetTabOrder().Select(n => Ix.IdOf(n)).ToArray());
        InteractivePage open = Ix.Page("<details open><summary id=s>Title</summary><button id=b>Go</button></details>");
        Assert.Equal(["s", "b"], open.GetTabOrder().Select(n => Ix.IdOf(n)).ToArray());
    }

    [Fact]
    public void ContentVisibilityHiddenSkipsTheContentsOfAnyElement()
    {
        InteractivePage p = Ix.Page("<div id=h style='content-visibility:hidden'><div id=c style='height:40px'></div><button id=b>x</button></div><div id=v style='content-visibility:visible'><div id=w style='height:40px'></div></div>");
        Assert.Equal(40, Height(p, "c"));
        Assert.Equal(0, Height(p, "h"));
        Assert.Equal(40, Height(p, "w"));
        Assert.Empty(p.GetTabOrder());
    }

    [Fact]
    public void AnAuthorRuleForTheBoxCanShowTheContentsOfAClosedDetails()
    {
        InteractivePage p = Ix.Page("<style>details::details-content{content-visibility:visible}</style><details id=d><summary id=s>Title</summary><div id=c style='height:50px'></div></details>");
        Assert.Equal(50, Height(p, "c"));
    }

    [Fact]
    public void TheContentInheritsFromTheBox()
    {
        InteractivePage p = Ix.Page("<style>details::details-content{font-size:40px;line-height:50px}</style><details open><summary>S</summary><div id=c>Body</div></details>");
        Assert.Equal(50, Height(p, "c"));
    }

    [Fact]
    public void ContentVisibilityDoesNotApplyToRubyBoxes()
    {
        // Containment 2 §3: size containment does not apply to non-atomic inline boxes, so a hidden ruby still shows.
        InteractivePage p = Ix.Page("<p><ruby id=r style='content-visibility:hidden;font:20px/1 sans-serif'>base<rt>note</rt></ruby></p>");
        Assert.True(Height(p, "r") > 0);
    }

    [Fact]
    public void PaintContainmentClipsHitTestingToThePaddingBox()
    {
        InteractivePage p = Ix.Page("<div id=a style='contain:paint;width:100px;height:100px'><div id=b style='width:300px;height:100px'></div></div><div id=c style='height:50px'></div>");
        Assert.Equal("b", Ix.IdOf(p.ElementFromPoint(50, 50)));
        Assert.NotEqual("b", Ix.IdOf(p.ElementFromPoint(200, 50)));
    }

    [Fact]
    public void ADetailsWithoutABoxPassesThatOnToItsContentWrapper()
    {
        // Display 3 §2.5: with display: contents on the details, its content adds no line break between the text around it.
        InteractivePage p = Ix.Page("<style>details,summary{display:contents}</style><p id=p>P<details open><summary>A</summary><span id=s>S</span></details>S</p>");
        Assert.True(Height(p, "p") < 2 * Height(p, "s"));
    }

    [Fact]
    public void ADetailsWithoutASummaryShowsTheDefaultSummaryAndHidesItsContentWhileClosed()
    {
        InteractivePage p = Ix.Page("<details id=d><div id=c style='height:50px'>Body</div></details>");
        Assert.Equal(0, Height(p, "c"));
        Assert.True(Height(p, "d") > 0);
        InteractivePage open = Ix.Page("<details id=d open><div id=c style='height:50px'>Body</div></details>");
        Assert.Equal(50, Height(open, "c"));
        Assert.True(Height(open, "d") > 50);
    }

    [Fact]
    public void ContentVisibilityAutoImpliesPaintContainment()
    {
        InteractivePage p = Ix.Page("<div id=a style='content-visibility:auto;width:100px;height:100px'><div id=b style='width:300px;height:100px'></div></div>");
        Assert.Equal("b", Ix.IdOf(p.ElementFromPoint(50, 50)));
        Assert.NotEqual("b", Ix.IdOf(p.ElementFromPoint(200, 50)));
    }

    [Fact]
    public void AColumnSpannerInsideAnOpenMulticolDetailsStillSpans()
    {
        InteractivePage p = Ix.Page("<details id=d open style='column-count:3;width:400px'><summary>S</summary><h3 id=h style='column-span:all;margin:0'>spanner</h3><div id=c>block</div></details>");
        Assert.Equal(400, p.Layout.GetBoundingClientRect(Ix.Id(p, "h")).Width);
    }

    [Fact]
    public void TheChildrenOfAClosedDetailsGetNoBoxesAndAnOpenOneDoes()
    {
        // HTML rendering section 15.5.4: only the summary of a closed details is rendered.
        string Page(string attr) => "<!DOCTYPE html><body style='margin:0'><details" + attr + "><summary>S</summary><div id=a style='height:30px'>x<p>y</p></div><span>z</span></details></body>";
        var fonts = OneRender.Image.FontProviders.CreateDefault();
        string[] closed = [.. GeometryProbe.LayOut(Page(""), null, null, 400, 300, fonts).Select(b => b.Tag)];
        Assert.Equal(["html", "body", "details", "summary"], closed);
        Assert.Contains("p", GeometryProbe.LayOut(Page(" open"), null, null, 400, 300, fonts).Select(b => b.Tag));
    }

    [Fact]
    public void AClickOnTheDefaultSummaryTogglesTheDetails()
    {
        InteractivePage p = InteractivePage.Create("<!DOCTYPE html><details id=d style='margin:0;padding:4px'><div style='height:100px'>x</div></details>", new HtmlPageOptions(FontProviders.CreateDefault()));
        double Height() => p.Layout.GetBoundingClientRect(p.Page.Document.GetElementById("d")).Height;
        void Click(double y)
        {
            p.HandlePointer(new PointerInput { Action = PointerAction.Down, X = 300, Y = y, Button = 0, Buttons = MouseButtons.Primary });
            p.HandlePointer(new PointerInput { Action = PointerAction.Up, X = 300, Y = y, Button = 0 });
        }

        double closed = Height();
        Click(12);
        Assert.Equal(closed + 100, Height());
        Click(60);
        Assert.Equal(closed + 100, Height());
        Click(12);
        Assert.Equal(closed, Height());
    }

    private static byte[] Raster(InteractivePage p)
    {
        var list = new DisplayList();
        p.Page.Paint(list);
        return DisplayListRasterizer.Render(list, 400, 300).Pixels;
    }

    [Fact]
    public void ElementsInTheContentInheritFromTheBox()
    {
        InteractivePage p = Ix.Page("<style>details::details-content{color:green}</style><details open><summary id=s>S</summary><div id=c><span id=d>x</span></div></details>");
        Assert.Equal("rgb(0, 128, 0)", p.GetResolvedValue(Ix.Id(p, "c"), "color"));
        Assert.Equal("rgb(0, 128, 0)", p.GetResolvedValue(Ix.Id(p, "d"), "color"));
        Assert.Equal("rgb(0, 0, 0)", p.GetResolvedValue(Ix.Id(p, "s"), "color"));
    }

    [Theory]
    [InlineData("details::details-content::before{content:'[before]'}details::details-content::after{content:'[after]'}", " contents ", "", "[before] contents [after]")]
    [InlineData("details::details-content::before{content:'[before]'}", "", "", "[before]")]
    [InlineData("details::details-content::first-letter{font-size:2em}details::details-content::first-line{font-weight:bold}", "The contents<br>are here",
        ".x::first-letter{font-size:2em}.x::first-line{font-weight:bold}", "<div class=x>The contents<br>are here</div>")]
    public void TheBoxTakesGeneratedContentAndItsFirstLine(string rules, string content, string referenceRules, string reference)
    {
        InteractivePage a = Ix.Page("<style>" + rules + "</style><details open><summary>summary</summary>" + content + "</details>");
        InteractivePage b = Ix.Page("<style>" + referenceRules + "</style><details open><summary>summary</summary>" + reference + "</details>");
        Assert.Equal(Raster(b), Raster(a));
    }

    [Fact]
    public void TheBoxIsHoveredWhenThePointerIsOnTheContentAndNotOnTheSummary()
    {
        InteractivePage p = Ix.Page("<style>details{width:200px;height:100px}summary{height:30px}details::details-content:hover{color:green}"
            + "details::details-content:hover::before{content:'!'}</style><details open><summary>summary</summary><div id=i>contents</div></details>");
        string? Colour() => p.GetResolvedValue(Ix.Id(p, "i"), "color");
        foreach ((double x, double y, string colour) in new[]
        {
            (300.0, 35.0, "rgb(0, 0, 0)"), (100.0, 35.0, "rgb(0, 128, 0)"), (100.0, 10.0, "rgb(0, 0, 0)"), (100.0, 35.0, "rgb(0, 128, 0)"),
            (100.0, 70.0, "rgb(0, 128, 0)"), (300.0, 35.0, "rgb(0, 0, 0)"),
        })
        {
            p.HandlePointer(Ix.Move(x, y));
            Assert.Equal((x, y, colour), (x, y, Colour()));
        }
    }

    [Theory]
    [InlineData("class")]
    [InlineData("ancestor")]
    [InlineData("append")]
    [InlineData("summary")]
    [InlineData("empty")]
    public void AChangeAroundTheBoxEqualsAFreshPage(string change)
    {
        const string html = "<style>.on details::details-content, details.on::details-content{color:green;font-size:30px}"
            + "details.on::details-content::before{content:'['}details.on::details-content::after{content:']'}details.gen::details-content::before{content:'+'}"
            + "</style><div id=w><details id=d class=gen open><summary>S</summary><div id=c>body</div>tail</details></div>";
        HtmlPageOptions Options() => new(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300 };
        MutableDocument md = MutableDocument.Parse(html), changed = MutableDocument.Parse(html);
        InteractivePage p = InteractivePage.Create(md, Options());
        foreach (MutableDocument doc in (MutableDocument[])[md, changed])
        {
            MutableNode d = doc.GetElementById("d");
            switch (change)
            {
                case "class":
                    d.SetAttribute("class", "on");
                    break;
                case "ancestor":
                    doc.GetElementById("w").SetAttribute("class", "on");
                    break;
                case "append":
                    MutableNode made = doc.CreateElement("p");
                    made.AppendChild(doc.CreateTextNode("more"));
                    d.AppendChild(made);
                    break;
                case "summary":
                    doc.GetElementById("w").SetAttribute("class", "on");
                    MutableNode summary = doc.CreateElement("summary");
                    summary.AppendChild(doc.CreateTextNode("first"));
                    d.InsertBefore(summary, d.FirstChild);
                    break;
                case "empty":
                    d.SetAttribute("class", "");
                    break;
            }
        }

        InteractivePage fresh = InteractivePage.Create(changed, Options());
        Assert.Equal(fresh.GetResolvedValue(Ix.Id(fresh, "c"), "color"), p.GetResolvedValue(Ix.Id(p, "c"), "color"));
        Assert.Equal(Raster(fresh), Raster(p));
    }

    [Fact]
    public void ManyChildrenAndSummariesUnderTheBoxCascadeInLinearTime()
    {
        var html = new System.Text.StringBuilder("<style>details::details-content{color:green}</style><details open>");
        for (int i = 0; i < 40_000; i++)
        {
            html.Append("<b></b>");
        }

        html.Append("<summary>first</summary>");
        for (int i = 0; i < 40_000; i++)
        {
            html.Append("<summary></summary>");
        }

        Document doc = Document.Parse(html.Append("<i id=last>x</i></details>").ToString());
        DocumentStyles styles = DocumentStyles.Create(doc);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        foreach (Node child in doc.GetElementById("last").ParentElement.Children)
        {
            styles.GetStyle(child);
        }

        Assert.Equal("green", styles.GetStyle(doc.GetElementById("last")).GetPropertyValue("color"));
        Assert.True(watch.Elapsed.TotalSeconds < 60, watch.Elapsed.ToString());
    }
}

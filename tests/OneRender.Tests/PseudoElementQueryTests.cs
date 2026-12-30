using OneRender.Interaction;
using OneRender.Layout;
using OneRender.Image;
using RecursiveAI.OneHtml.Mutation;

namespace OneRender.Tests;

// The box of a ::before or ::after, and the resolved values of ::first-letter. Expected values are what Chrome gives for the same pages.
public class PseudoElementQueryTests
{
    private static (InteractivePage Page, MutableDocument Document) Load(string html)
    {
        var document = MutableDocument.Parse(html);
        var page = InteractivePage.Create(document, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 800, ViewportHeight = 600 });
        return (page, document);
    }

    private static MutableNode ById(MutableDocument document, string id) => document.GetElementById(id);

    [Fact]
    public void ABeforeBoxHasItsOwnRectangle()
    {
        var (page, document) = Load("<!DOCTYPE html><style>body{margin:0}#t::before{content:'';display:inline-block;width:100px;height:100px}</style><div id=t></div>");
        MutableNode t = ById(document, "t");

        Assert.True(page.Layout.TryGetPseudoElementRect(t, PseudoElementTarget.Before, out Rect rect));
        Assert.Equal((0d, 0d, 100d, 100d), (rect.X, rect.Y, rect.Width, rect.Height));
        Assert.False(page.Layout.TryGetPseudoElementRect(t, PseudoElementTarget.After, out rect));
        Assert.Equal(default, rect);
        Assert.False(page.Layout.TryGetPseudoElementRect(t, PseudoElementTarget.None, out _));
        Assert.False(page.Layout.TryGetPseudoElementRect(t, PseudoElementTarget.FirstLetter, out _));
        page.Dispose();
    }

    [Fact]
    public void APseudoBoxRectangleFollowsEditsScrollingAndTransforms()
    {
        var (page, document) = Load("<!DOCTYPE html><style>body{margin:0}#s{overflow:scroll;height:100px}#t{height:500px}"
            + "#t::after{content:'';display:block;width:40px;height:20px;transform:translateX(7px)}.tall::after{height:30px!important}</style><div id=s><div id=t><div style=height:50px></div></div></div>");
        MutableNode t = ById(document, "t");
        ById(document, "s").SetAttribute("style", "margin-top:5px");
        Assert.True(page.Layout.TryGetPseudoElementRect(t, PseudoElementTarget.After, out Rect rect));
        Assert.Equal((7d, 55d, 40d, 20d), (rect.X, rect.Y, rect.Width, rect.Height));

        page.ScrollTo(ById(document, "s"), new ScrollToOptions { Top = 10 });
        t.SetAttribute("class", "tall");
        Assert.True(page.Layout.TryGetPseudoElementRect(t, PseudoElementTarget.After, out rect));
        Assert.Equal((7d, 45d, 40d, 30d), (rect.X, rect.Y, rect.Width, rect.Height));
        page.Dispose();
    }

    [Fact]
    public void AMovedPseudoElementSaysWhichItIs()
    {
        var (page, document) = Load("<!DOCTYPE html><style>body{margin:10px}#t{width:300px;height:100px}#t::before{content:'';display:block;position:relative;width:300px;height:100px}"
            + "#t.shift::before{top:60px}</style><div id=t></div>");
        InteractivePage.LayoutChangeLog log = page.TrackLayoutChanges(true);
        ById(document, "t").SetAttribute("class", "shift");
        var moved = new List<MutableNode>();
        log.Read(moved, []);

        InteractivePage.LayoutChange change = Assert.Single(log.MovedPseudoElements);
        Assert.Equal(PseudoElementTarget.Before, change.PseudoElement);
        Assert.False(change.MayShowElsewhere);
        Assert.Equal((70d, 10d), (change.After.Y, change.Before.Y));
        page.Dispose();
    }

    [Theory]
    [InlineData("background-image", "url(\"http://example.test/base/x.png\")")]
    [InlineData("color", "rgb(255, 0, 0)")]
    [InlineData("font-size", "40px")]
    [InlineData("float", "left")]
    [InlineData("display", "block")]
    [InlineData("height", "60px")]
    [InlineData("margin-left", "40px")]
    [InlineData("line-height", "60px")]
    [InlineData("letter-spacing", "1px")]
    [InlineData("--u", "url(c.png)")]
    public void FirstLetterAnswersWithResolvedValues(string property, string expected)
    {
        var (page, document) = Load("<!DOCTYPE html><base href=\"http://example.test/base/\"><style>body{margin:0;font:20px/1.5 monospace}"
            + "#a{width:400px;color:red;letter-spacing:1px}#a::first-letter{--u:url(c.png);background-image:url(x.png);font-size:2em;float:left;margin-left:10%}</style>"
            + "<div id=a> <span>Hello</span></div>");

        Assert.Equal(expected, page.GetResolvedValue(ById(document, "a"), property, PseudoElementTarget.FirstLetter));
        page.Dispose();
    }

    [Fact]
    public void FirstLetterWithoutABoxOrRulesAnswersAsTheBrowserDoes()
    {
        var (page, document) = Load("<!DOCTYPE html><base href=\"http://example.test/base/\"><style>#n{display:none;background-image:url(z.png)}#n::first-letter{background-image:url('y.png')}</style>"
            + "<div id=b style=color:blue;width:200px>World</div><div id=n>No</div>");
        MutableNode b = ById(document, "b"), n = ById(document, "n");
        string? First(MutableNode e, string p) => page.GetResolvedValue(e, p, PseudoElementTarget.FirstLetter);

        Assert.Equal("rgb(0, 0, 255)", First(b, "color"));
        Assert.Equal("none", First(b, "background-image"));
        Assert.Equal("inline", First(b, "display"));
        Assert.Equal("auto", First(b, "width"));
        Assert.Equal("url(\"http://example.test/base/y.png\")", First(n, "background-image"));
        Assert.Equal("url(\"http://example.test/base/z.png\")", page.GetResolvedValue(n, "background-image"));
        page.Dispose();
    }
}

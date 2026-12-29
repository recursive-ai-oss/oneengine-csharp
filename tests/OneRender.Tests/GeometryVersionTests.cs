using System.Linq;
using OneRender.Image;
using OneRender.Interaction;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary><see cref="InteractivePage.GeometryVersion"/> stands still while nothing can have moved, and changes when something did.</summary>
public class GeometryVersionTests
{
    private const string Html = "<!DOCTYPE html><style>body{margin:0;font:12px Liberation Sans}p{margin:0;height:16px}#s{height:50px;overflow:auto}</style>"
        + "<p id=a>alpha</p><p id=count><span id=n>00</span></p><div id=s><p>one</p><p>two</p><p>three</p><p>four</p><p>five</p></div>"
        + "<svg width=40 height=40><rect id=r width=10 height=10></rect></svg><p style='height:800px'>tall</p>";

    [Theory]
    [InlineData("a", "style", "opacity:.95;color:red", false)]
    [InlineData("a", "style", "background:blue;box-shadow:0 0 3px red;opacity:.9", false)]
    [InlineData("a", "data-x", "1", false)]
    [InlineData("a", "style", "height:30px", true)]
    [InlineData("a", "style", "transform:translateX(5px)", true)]
    [InlineData("a", "style", "clip-path:inset(2px)", true)]
    [InlineData("s", "style", "overflow:visible", true)]
    [InlineData("r", "x", "20", true)]
    public void AnEditMovesTheNumberOnlyWhenItCanMoveABox(string id, string attribute, string value, bool moves)
    {
        var (doc, page) = Make();
        // The first opacity below 1 makes a stacking context, which is layout's business; the edit under test comes after it.
        Set(doc, "a", "style", "opacity:.95");
        page.Flush();
        long before = page.GeometryVersion;
        Assert.Equal(before, page.GeometryVersion);

        Set(doc, id, attribute, value);
        page.Flush();

        Assert.Equal(moves, page.GeometryVersion != before);
    }

    [Fact]
    public void TextReplacedByTheSameTextLeavesTheNumber()
    {
        var (doc, page) = Make();
        MutableNode n = doc.GetElementById("n");
        long before = page.GeometryVersion;
        for (int i = 0; i < 3; i++)
        {
            n.SetTextContent("00");
            page.Flush();
        }

        Assert.Equal(before, page.GeometryVersion);
        n.SetTextContent("000000");
        page.Flush();
        Assert.NotEqual(before, page.GeometryVersion);
    }

    [Fact]
    public void ScrollingAndAResizeChangeTheNumber()
    {
        var (doc, page) = Make();
        long before = page.GeometryVersion;
        page.ScrollTo(doc.GetElementById("s"), new ScrollToOptions { Top = 20 });
        long scrolled = page.GeometryVersion;
        Assert.NotEqual(before, scrolled);
        page.Resize(300, 200);
        Assert.NotEqual(scrolled, page.GeometryVersion);
    }

    private static (MutableDocument Doc, InteractivePage Page) Make()
    {
        var doc = MutableDocument.Parse(Html);
        var page = InteractivePage.Create(doc, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300 });
        page.Flush();
        return (doc, page);
    }

    private static void Set(MutableDocument doc, string id, string name, string value) => doc.GetElementById(id).SetAttribute(name, value);
}

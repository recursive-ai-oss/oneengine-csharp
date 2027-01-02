using OneRender.Image;
using OneRender.Interaction;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>A generated grid container holds a grid item for its string, empty or not (CSS Grid 2 section 6, as browsers apply it).</summary>
public class GeneratedGridItemTests
{
    private const string Sheet = "<!DOCTYPE html><style>.s{width:100px;height:100px;overflow:auto}.a::after{content:'';display:grid;grid-template-columns:200px;height:50px}"
        + ".b::after{content:'';display:grid;grid-auto-rows:30px}</style>";

    private static InteractivePage Open(MutableDocument document) =>
        InteractivePage.Create(document, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 400 });

    private static (int, int) Size(InteractivePage p, string id)
    {
        var e = p.FlushStyles().Document.GetElementById(id);
        return (p.Layout.ScrollWidth(e), p.Layout.OffsetHeight(e));
    }

    [Fact]
    public void TheEmptyStringTakesACell()
    {
        InteractivePage p = Open(MutableDocument.Parse(Sheet + "<div class='s a' id=a></div><div class=b id=b></div>"));
        p.Flush();
        Assert.Equal(200, Size(p, "a").Item1);
        Assert.Equal(30, Size(p, "b").Item2);
    }

    [Fact]
    public void AClassGivenLaterLaysOutAsAFreshPageDoes()
    {
        MutableDocument document = MutableDocument.Parse(Sheet + "<div class=s id=a></div>");
        InteractivePage p = Open(document);
        p.Flush();
        foreach (var (name, width) in new[] { ("s a", 200), ("s", 100), ("s a", 200) })
        {
            document.GetElementById("a").SetAttribute("class", name);
            p.Flush();
            Assert.Equal(width, Size(p, "a").Item1);
        }
    }
}

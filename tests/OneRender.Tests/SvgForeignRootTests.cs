using System.Linq;
using OneRender.Image;
using OneRender.Interaction;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>SVG 2 §13.5: an svg directly in a foreignObject is a CSS box of its own, and an svg that is the document lays out its
/// foreignObject content.</summary>
public class SvgForeignRootTests
{
    private static HtmlPageOptions Options => new(FontProviders.CreateDefault()) { ViewportWidth = 400, ViewportHeight = 300 };

    [Fact]
    public void AnSvgDirectlyInAForeignObjectCanBePositioned()
    {
        InteractivePage page = InteractivePage.Create(
            "<body style='margin:0'><svg width='300' height='200' style='display:block'><foreignObject width='200' height='200'>"
            + "<svg style='position:absolute;left:100px;top:20px;width:50px;height:40px'></svg></foreignObject></svg>", Options);
        Assert.Contains(page.Page.ElementBoxes(), b => b.X == 100 && b.Y == 20 && b.Width == 50 && b.Height == 40);
    }

    [Fact]
    public void AnSvgDocumentLaysOutItsForeignObjectContent()
    {
        var document = MutableDocument.ParseXml(
            "<svg xmlns='http://www.w3.org/2000/svg' width='300' height='200'><foreignObject x='20' y='30' width='100' height='100'>"
            + "<div xmlns='http://www.w3.org/1999/xhtml' style='width:60px;height:10px'/></foreignObject></svg>", "image/svg+xml");
        InteractivePage page = InteractivePage.Create(document, Options);
        Assert.Contains(page.Page.ElementBoxes(), b => b.X == 20 && b.Y == 30 && b.Width == 60 && b.Height == 10);
    }
}

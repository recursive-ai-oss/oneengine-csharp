using OneRender.Image;
using OneRender.Interaction;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>CSSOM View §6, the client and scroll sizes of the root element and the body in a quirks-mode document.</summary>
public class QuirksScrollMetricsTests
{
    private static (MutableDocument Doc, InteractivePage Page) Quirks(string html, int w, int h)
    {
        MutableDocument md = MutableDocument.Parse(html);
        return (md, InteractivePage.Create(md, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = w, ViewportHeight = h, Scrollbars = Layout.ScrollbarMode.Hidden }));
    }

    [Theory]
    [InlineData("")]
    [InlineData("<!DOCTYPE html>")]
    public void TheRootElementReadsItsOwnBoxInQuirksModeAndTheViewportOtherwise(string doctype)
    {
        (MutableDocument md, InteractivePage p) = Quirks(doctype + "<body></body>", 300, 500);
        MutableNode body = md.DocumentElement.LastChild;
        Assert.Equal(500, p.Layout.ClientHeight(md.DocumentElement));
        body.SetAttribute("style", "overflow:hidden;margin:0;border-style:solid;border-width:10px 0 0 20px");
        body.SetInnerHtml("<div style='border-style:solid;border-width:30px 0 0 40px;width:660px;height:870px'></div>");
        bool quirks = doctype.Length == 0;

        Assert.Equal(300, p.Layout.ClientWidth(md.DocumentElement));
        Assert.Equal(quirks ? 910 : 500, p.Layout.ClientHeight(md.DocumentElement));
        Assert.Equal(910, p.Layout.ScrollHeight(md.DocumentElement));
        Assert.Equal(quirks ? 910 : 900, p.Layout.ScrollHeight(body));
        Assert.Equal(quirks ? 720 : 700, p.Layout.ScrollWidth(body));
        if (quirks)
        {
            Assert.Equal(500, p.Layout.ClientHeight(body));
        }
    }

    [Fact]
    public void APotentiallyScrollableBodyReadsItsOwnScrollingArea()
    {
        (MutableDocument md, InteractivePage p) = Quirks(
            "<style>body{border:1px solid;width:200px;height:40px;padding:0 40px 50px 0}</style><body><div id=d></div></body>", 800, 600);
        MutableNode body = md.DocumentElement.LastChild, div = body.FirstChild;
        Assert.Equal(600, p.Layout.ScrollHeight(body));
        body.SetAttribute("style", "overflow-y:scroll");
        Assert.Equal(600, p.Layout.ScrollHeight(body));
        md.DocumentElement.SetAttribute("style", "overflow-y:scroll");
        Assert.Equal(90, p.Layout.ScrollHeight(body));
        div.SetAttribute("style", "height:170px");
        Assert.Equal(220, p.Layout.ScrollHeight(body));
        div.SetAttribute("style", "height:190px");
        Assert.Equal(240, p.Layout.ScrollHeight(body));
    }
}

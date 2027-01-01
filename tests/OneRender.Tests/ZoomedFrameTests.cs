using OneRender.Image;
using OneRender.Interaction;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

/// <summary>A frame element with zoom: its document keeps the viewport it would have without, and is drawn and hit scaled.</summary>
public class ZoomedFrameTests
{
    private const string Inner = "<style>html,body{margin:0;background:white}div{width:50vw;height:20px;background:red}</style><div id=d></div>";

    private static string Page(string zoom) =>
        "<!DOCTYPE html><style>body{margin:0}iframe{border:0;display:block;width:100px;height:50px;" + zoom + "}</style><iframe srcdoc=\"" + Inner + "\"></iframe>";

    [Fact]
    public void PaintsTheDocumentScaled()
    {
        RgbaImage image = HtmlRender.ToImage(Page("zoom:2"), new HtmlRenderOptions { Width = 220, Height = 120 });

        // Half of a 100px viewport is 50px, drawn 100px wide and 40px high.
        Assert.Equal(0, Green(image, 95, 35));
        Assert.Equal(255, Green(image, 105, 35));
        Assert.Equal(255, Green(image, 95, 45));
    }

    private static byte Green(RgbaImage image, int x, int y) => image.Pixels[(((y * image.Width) + x) * 4) + 1];

    [Theory]
    [InlineData("zoom:2", 95, 35, true)]
    [InlineData("zoom:2", 105, 35, false)]
    [InlineData("", 45, 15, true)]
    [InlineData("", 55, 15, false)]
    public void IsHitWhereItIsDrawn(string zoom, double x, double y, bool onTheBox)
    {
        var document = MutableDocument.Parse(Page(zoom));
        using InteractivePage page = InteractivePage.Create(document, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 220, ViewportHeight = 120 });
        page.Flush();

        Assert.True(page.TryElementFromPointInFrame(x, y, out _, out Node element));
        Assert.Equal(onTheBox, element.GetAttribute("id") == "d");
    }
}

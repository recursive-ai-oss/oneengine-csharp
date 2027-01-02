using OneRender.Image;
using OneRender.Interaction;
using OneRender.Painting;
using RecursiveAI.OneHtml;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

public class OutOfFlowPaintOrderTests
{
    private const string Cover = "<div class=a><div></div></div>";
    private const string Style = "<!doctype html><style>body{margin:0}.a{position:absolute;top:0;left:0}.a div{position:relative;width:50px;height:50px;background:blue}"
        + ".s{position:relative;width:50px;height:50px;background:green}table{border-spacing:0}td{padding:0}</style>";

    [Theory]
    [InlineData("<div style='position:relative'>" + Cover + "<div class=s></div></div>")]
    [InlineData("<div style='position:relative'>" + Cover + "<div class=s style='display:inline-block'></div></div>")]
    [InlineData("<div style='position:relative'>" + Cover + "<div class=s style='display:inline-block;position:sticky;top:0'></div></div>")]
    [InlineData("<table style='position:relative'>" + Cover + "<thead class=s style='position:sticky;top:0'><tr><td style='width:50px;height:50px'></table>")]
    public void APositionedBoxPaintsOverAnAbsoluteBoxThatComesBeforeIt(string body)
    {
        Assert.Equal((0, 128, 0), Pixel(body));
        Node hit = Ix.Page(Style + body, 100, 100).ElementFromPoint(10, 10);
        Assert.NotEqual("a", hit.Parent.GetAttribute("class"));
    }

    [Fact]
    public void AnAbsoluteBoxAfterAPositionedOneStillPaintsOverIt()
    {
        Assert.Equal((0, 0, 255), Pixel("<div style='position:relative'><div class=s style='display:inline-block'></div>" + Cover + "</div>"));
    }

    // The out-of-flow boxes are outside the inner clip, inside the outer one, and fade with the rest as one group.
    [Theory]
    [InlineData("absolute")]
    [InlineData("fixed")]
    public void AnOpacityGroupKeepsItsOutOfFlowBoxesOutOfAClipTheyEscape(string position)
    {
        var page = Ix.Page("<!doctype html><style>body{margin:0}</style><div style='overflow:hidden;width:80px;height:80px;transform:translateX(0)'>"
            + "<div style='overflow:hidden;width:40px;height:40px'><div style='width:90px;height:90px;background:red;opacity:0.5'>"
            + "<div style='position:" + position + ";top:0;width:100px;height:20px;background:blue'></div></div></div></div>", 100, 100);
        var list = new DisplayList();
        page.Page.Paint(list);
        byte[] pixels = DisplayListRasterizer.Render(list, 100, 100).Pixels;
        (int, int, int) At(int x, int y) => (pixels[((y * 100) + x) * 4], pixels[(((y * 100) + x) * 4) + 1], pixels[(((y * 100) + x) * 4) + 2]);

        // Blue over red in one group at half opacity: no red shows through the blue.
        (int r, int g, int b) = At(10, 10);
        Assert.InRange(r, 126, 129);
        Assert.InRange(g, 126, 129);
        Assert.Equal(255, b);
        Assert.Equal(At(10, 10), At(60, 10));
        Assert.Equal((255, 255, 255), At(90, 10));
        Assert.Equal((255, 255, 255), At(60, 30));
        Assert.InRange(At(10, 30).Item2, 126, 129);
    }

    // The clipping box is the opacity group itself, and the containing block is the scroller around it.
    [Fact]
    public void AnOpacityClipDoesNotCutAnAbsoluteBoxHeldFurtherOut()
    {
        var page = Ix.Page("<!doctype html><style>body{margin:0}</style><div id=s style='width:80px;height:80px;overflow:auto;position:relative'>"
            + "<div style='height:0;overflow:hidden;opacity:0.5;margin:100px'><div style='position:absolute;width:40px;height:40px;background:blue'></div>"
            + "</div></div>", 100, 100);
        page.ScrollTo(page.Page.Document.GetElementById("s"), new ScrollToOptions { Left = 60, Top = 60 });
        var list = new DisplayList();
        page.Page.Paint(list);
        byte[] pixels = DisplayListRasterizer.Render(list, 100, 100).Pixels;
        (int, int) At(int x, int y) => (pixels[((y * 100) + x) * 4], pixels[(((y * 100) + x) * 4) + 2]);

        Assert.InRange(At(45, 45).Item1, 126, 129);
        Assert.InRange(At(75, 75).Item1, 126, 129);
        Assert.Equal((255, 255), At(35, 35));
    }

    private static (int, int, int) Pixel(string body)
    {
        InteractivePage page = Ix.Page(Style + body, 100, 100);
        var list = new DisplayList();
        page.Page.Paint(list);
        byte[] pixels = DisplayListRasterizer.Render(list, 100, 100).Pixels;
        int at = ((10 * 100) + 10) * 4;
        return (pixels[at], pixels[at + 1], pixels[at + 2]);
    }
}

using OneRender.Image;
using OneRender.Interaction;
using OneRender.Painting;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace OneRender.Tests;

public class ShapedClipLayerTests
{
    private static byte[] Render(string child)
    {
        string html = "<!DOCTYPE html><style>body{margin:0}#c{width:80px;height:80px;overflow:clip;border-radius:30px}"
            + "#k{height:90px;background:rgb(0,0,255);" + child + "}</style><div id=c><div id=k></div></div>";
        InteractivePage live = InteractivePage.Create(MutableDocument.Parse(html), new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 100, ViewportHeight = 100 });
        live.Advance(0);
        var list = new RetainedDisplayList();
        live.Repaint(new Painter(), list, new PaintOptions(100, 100));
        return DisplayListRasterizer.Render(list.Current, 100, 100, new RasterOptions()).Pixels;
    }

    // Compositing and Blending 1 section 3: an isolated group alone changes no pixel, at the rounded edge of a clip either.
    [Theory]
    [InlineData("isolation:isolate")]
    [InlineData("opacity:0.999")]
    public void ALayerIsClippedAsSmoothlyAsABox(string layered)
    {
        byte[] plain = Render(""), group = Render(layered);
        int partly = 0, apart = 0;
        for (int i = 0; i < plain.Length; i += 4)
        {
            partly += plain[i] is > 16 and < 240 ? 1 : 0;
            apart = System.Math.Max(apart, System.Math.Abs(plain[i] - group[i]));
        }

        Assert.True(partly > 20, "the clip edge is not smoothed: " + partly);
        Assert.InRange(apart, 0, 2);
    }
}

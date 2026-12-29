using RecursiveAI.OneHtml.Mutation;
using OneRender.Image;
using OneRender.Interaction;
using OneRender.Painting;

namespace OneRender.Tests;

/// <summary>Planes of a 3D rendering context that cross or overlap in a cycle are ordered point by point (CSS Transforms 2 §4.1.2).</summary>
public class CrossingPlanesTests
{
    private const string Head = "<!DOCTYPE html><html><body style='margin:0'>";
    private const string Box = "width:40px;height:40px;position:absolute;left:0;top:0;";

    private static readonly (int, int, int) Red = (255, 0, 0);
    private static readonly (int, int, int) Green = (0, 128, 0);
    private static readonly (int, int, int) Blue = (0, 0, 255);

    // A blue plane and a red one turned through it: red is behind on the left of the middle and in front on the right.
    private static string Crossing(string turn) =>
        "<div style='transform-style:preserve-3d;width:40px;height:40px'><div style='" + Box + "background:#00f'></div>"
        + "<div id=turned style='" + Box + "background:#f00;transform:" + turn + "'></div></div>";

    private static (int R, int G, int B) Px(RgbaImage img, int x, int y)
    {
        int o = ((y * img.Width) + x) * 4;
        return (img.Pixels[o], img.Pixels[o + 1], img.Pixels[o + 2]);
    }

    private static InteractivePage Page(string body) => InteractivePage.Create(
        MutableDocument.Parse(Head + body), new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 100, ViewportHeight = 100 });

    private static DisplayList Paint(InteractivePage page)
    {
        var list = new DisplayList();
        new Painter().Paint(page.Page.Fragments, list, new PaintOptions(100, 100) { Scroll = page.Page.Scroll });
        return list;
    }

    private static RgbaImage Render(DisplayList list) => DisplayListRasterizer.Render(list, 100, 100, new RasterOptions { Background = PaintColor.White });

    private static List<PlaneDepth> Planes(DisplayList list)
    {
        var planes = new List<PlaneDepth>();
        for (int i = 0; i < list.Count; i++)
        {
            if (list[i].TryGetPlaneDepth(out PlaneDepth plane))
            {
                planes.Add(plane);
            }
        }

        return planes;
    }

    [Fact]
    public void CrossingPlanesShowTheNearerOneAtEachPoint()
    {
        DisplayList list = Paint(Page(Crossing("rotateY(-45deg)")));
        Assert.NotEmpty(Planes(list));
        Assert.Equal(8, list.RequiredMinor);
        RgbaImage img = Render(list);
        Assert.Equal(Blue, Px(img, 12, 20));
        Assert.Equal(Red, Px(img, 28, 20));
    }

    [Theory]
    [InlineData("translateZ(1px)")]
    [InlineData("translateX(10px)")]
    [InlineData("translateZ(30px) rotateY(20deg)")]
    public void PlanesAlreadyInOrderCarryNoDepth(string turn)
    {
        DisplayList list = Paint(Page(Crossing(turn)));
        Assert.Empty(Planes(list));
        Assert.True(list.RequiredMinor < 8);
    }

    [Fact]
    public void ThreeBarsInACycleEachCoverTheNext()
    {
        // Red lies over green, green over blue and blue over red, so no order of whole planes is right.
        const string Bar = "position:absolute;transform:";
        RgbaImage img = Render(Paint(Page("<div style='position:absolute;top:0;left:0;transform-style:preserve-3d'>"
            + "<div style='" + Bar + "rotateY(20deg);width:90px;height:20px;left:0;top:10px;background:#f00'></div>"
            + "<div style='" + Bar + "rotateX(20deg);width:20px;height:90px;left:10px;top:0;background:#008000'></div>"
            + "<div style='" + Bar + "rotate(-45deg) rotateX(-20deg);width:100px;height:20px;left:0;top:40px;background:#00f'></div></div>")));
        Assert.Equal(Red, Px(img, 20, 20));
        Assert.Equal(Green, Px(img, 20, 62));
        Assert.Equal(Blue, Px(img, 70, 22));
    }

    [Fact]
    public void TranslucentPlanesBlendInDepthOrderAtEachPoint()
    {
        RgbaImage img = Render(Paint(Page("<div style='transform-style:preserve-3d;width:40px;height:40px'><div style='" + Box + "background:rgba(0,0,255,.5)'></div>"
            + "<div style='" + Box + "background:rgba(255,0,0,.5);transform:rotateY(-45deg)'></div></div>")));
        (int leftR, _, int leftB) = Px(img, 12, 20);
        (int rightR, _, int rightB) = Px(img, 28, 20);
        Assert.True(leftB > leftR, "blue over red on the left");
        Assert.True(rightR > rightB, "red over blue on the right");
    }

    [Fact]
    public void ContentAfterTheContextStaysOnTop()
    {
        RgbaImage img = Render(Paint(Page(Crossing("rotateY(-45deg)") + "<div style='position:absolute;left:0;top:0;width:40px;height:10px;background:#008000'></div>")));
        Assert.Equal(Green, Px(img, 28, 5));
        Assert.Equal(Red, Px(img, 28, 20));
    }

    [Fact]
    public void TheClipAroundTheContextCutsItsPlanes()
    {
        RgbaImage img = Render(Paint(Page("<div style='overflow:hidden;width:40px;height:10px'>" + Crossing("rotateY(-45deg)") + "</div>")));
        Assert.Equal(Red, Px(img, 28, 5));
        Assert.Equal((255, 255, 255), Px(img, 28, 20));
    }

    [Fact]
    public void APartialDrawingAndACopyMatchTheWholeOne()
    {
        DisplayList list = Paint(Page(Crossing("rotateY(-45deg)")));
        RgbaImage whole = Render(list);
        var copy = new DisplayList();
        copy.CopyFrom(list);
        Assert.True(whole.Pixels.AsSpan().SequenceEqual(Render(copy).Pixels));
        var surface = new RgbaImage(100, 100, (byte[])whole.Pixels.Clone());
        DisplayListRasterizer.RenderRegion(list, surface, new RectI(10, 5, 25, 20), new RasterOptions { Background = PaintColor.White });
        Assert.True(whole.Pixels.AsSpan().SequenceEqual(surface.Pixels));
    }

    [Fact]
    public void APlaneThatStartsAndStopsCrossingRepaintsLikeAFreshPage()
    {
        MutableDocument doc = MutableDocument.Parse(Head + Crossing("translateZ(1px)"));
        InteractivePage page = InteractivePage.Create(doc, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 100, ViewportHeight = 100 });
        var painter = new Painter();
        var list = new RetainedDisplayList();
        var paint = new PaintOptions(100, 100) { Scroll = page.Page.Scroll };
        page.Repaint(painter, list, paint);
        RgbaImage surface = Render(list.Current);
        foreach (string turn in new[] { "rotateY(-45deg)", "rotateY(45deg)", "translateZ(-1px)", "rotateX(30deg)", "translateZ(1px)" })
        {
            doc.GetElementById("turned")!.SetAttribute("style", Box + "background:#f00;transform:" + turn);
            page.Repaint(painter, list, paint);
            RgbaImage fresh = Render(Paint(Page(Crossing(turn))));
            DisplayListRasterizer.RenderDamage(list.Current, surface, list.Damage, new RasterOptions { Background = PaintColor.White });

            Assert.True(fresh.Pixels.AsSpan().SequenceEqual(surface.Pixels), turn);
        }
    }

    [Fact]
    public void PaintingCrossingPlanesAgainAllocatesNothingOnceWarm()
    {
        InteractivePage page = Page(Crossing("rotateY(-45deg)"));
        var painter = new Painter();
        var list = new DisplayList();
        var options = new PaintOptions(100, 100) { Scroll = page.Page.Scroll };
        for (int i = 0; i < 50; i++)
        {
            painter.Paint(page.Page.Fragments, list, options);
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 50; i++)
        {
            painter.Paint(page.Page.Fragments, list, options);
        }

        long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.NotEmpty(Planes(list));
        Assert.Equal(0, bytes);
    }
}

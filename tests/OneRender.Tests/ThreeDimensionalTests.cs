using RecursiveAI.OneHtml.Mutation;
using OneRender.Image;
using OneRender.Interaction;
using OneRender.Painting;

namespace OneRender.Tests;

/// <summary>3D rendering contexts, perspective and backface visibility (CSS Transforms 2 §4 and §5), painted and hit.</summary>
public class ThreeDimensionalTests
{
    private const string Head = "<!DOCTYPE html><html><body style='margin:0'>";

    private static RgbaImage Render(string body) =>
        HtmlRender.ToImage(Head + body, new HtmlRenderOptions { Width = 100, Height = 100 });

    private static (int R, int G, int B) Px(RgbaImage img, int x, int y)
    {
        int o = ((y * img.Width) + x) * 4;
        return (img.Pixels[o], img.Pixels[o + 1], img.Pixels[o + 2]);
    }

    private static readonly (int, int, int) Red = (255, 0, 0);
    private static readonly (int, int, int) Blue = (0, 0, 255);
    private static readonly (int, int, int) White = (255, 255, 255);

    private const string Box = "width:40px;height:40px;position:absolute;left:0;top:0;";

    [Fact]
    public void PlanesOfAContextPaintByDepthNotByTreeOrder()
    {
        RgbaImage img = Render("<div style='transform-style:preserve-3d'><div style='" + Box + "background:#f00;transform:translateZ(1px)'></div>"
            + "<div style='" + Box + "background:#00f;transform:translateZ(0)'></div></div>");
        Assert.Equal(Red, Px(img, 20, 20));
    }

    [Fact]
    public void APlaneBehindItsParentIsCoveredByIt()
    {
        RgbaImage img = Render("<div style='transform-style:preserve-3d;width:40px;height:40px;background:#00f'><div style='" + Box + "background:#f00;transform:translateZ(-1px)'></div></div>");
        Assert.Equal(Blue, Px(img, 20, 20));
    }

    [Fact]
    public void UntransformedContentKeepsPaintingOrderWithAnUntransformedContext()
    {
        RgbaImage img = Render("<div style='transform-style:preserve-3d;position:relative'><div style='" + Box + "background:#f00;transform-style:preserve-3d'></div>"
            + "<div style='" + Box + "background:#00f'></div></div>");
        Assert.Equal(Blue, Px(img, 20, 20));
    }

    [Fact]
    public void RotationsAccumulateInAContextAndFlattenOutsideOne()
    {
        // Two quarter turns about x make a half turn: the box is seen, mirrored. Flattened one at a time each leaves an edge-on plane.
        const string Child = "<div style='width:40px;height:40px;background:#f00;transform:rotateX(90deg)'></div></div>";
        Assert.Equal(Red, Px(Render("<div style='width:40px;transform-style:preserve-3d;transform:rotateX(90deg)'>" + Child), 20, 20));
        Assert.Equal(White, Px(Render("<div style='width:40px;transform:rotateX(90deg)'>" + Child), 20, 20));
    }

    [Fact]
    public void AHiddenBackHidesOnlyItsOwnPlane()
    {
        RgbaImage img = Render("<div style='width:40px;height:40px;background:#00f;transform-style:preserve-3d;backface-visibility:hidden;transform:rotateY(180deg)'>"
            + "<div style='width:20px;height:40px;background:#f00;transform:rotateY(180deg)'></div></div>");
        // The child faces the viewer again; its place is the right half once the parent has turned it.
        Assert.Equal(Red, Px(img, 30, 20));
        Assert.Equal(White, Px(img, 10, 20));
    }

    [Fact]
    public void AMirroringIsNotABackFace()
    {
        RgbaImage img = Render("<div style='width:40px;height:40px;background:#f00;backface-visibility:hidden;transform:scaleX(-1)'></div>");
        Assert.Equal(Red, Px(img, 20, 20));
    }

    [Fact]
    public void PerspectiveAppliesToChildElementsOnly()
    {
        // The block inside the inline box is no child of the element with the perspective.
        RgbaImage img = Render("<div style='perspective:100px;width:40px'><span><div style='width:40px;height:40px;background:#f00;transform:translateZ(-100px)'></div></span></div>");
        Assert.Equal(Red, Px(img, 2, 2));
    }

    [Fact]
    public void TransformsDoNotApplyToInlineBoxes()
    {
        RgbaImage img = Render("<div style='font:20px/1 Liberation Sans'><span style='transform:translateY(50px);background:#f00'>&nbsp;&nbsp;&nbsp;&nbsp;</span></div>");
        Assert.Equal(Red, Px(img, 5, 10));
        Assert.Equal(White, Px(img, 5, 60));
    }

    [Fact]
    public void AnOpacityOrPerspectiveLayerCoversWhatIsProjectedOutOfIt()
    {
        RgbaImage img = Render("<div style='margin:30px;width:40px;height:40px;perspective:100px;opacity:0.99'>"
            + "<div style='width:40px;height:40px;background:#f00;transform:rotateY(40deg)'></div></div>");
        // The near edge of the turned square is taller than the box it is in.
        Assert.NotEqual(White, Px(img, 37, 28));
    }

    [Fact]
    public void HitTestingFollowsDepthAccumulatedRotationAndHiddenBacks()
    {
        MutableDocument doc = MutableDocument.Parse(Head + "<div style='transform-style:preserve-3d;width:40px;height:40px'>"
            + "<div id=near style='" + Box + "transform:translateZ(1px)'></div><div id=far style='" + Box + "'></div></div>"
            + "<div id=turned style='width:40px;height:40px;backface-visibility:hidden;transform:rotateY(180deg)'></div></body></html>");
        InteractivePage page = InteractivePage.Create(doc, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 100, ViewportHeight = 100 });
        Assert.Equal("near", page.ElementFromPoint(20, 20).GetAttribute("id"));
        Assert.NotEqual("turned", page.ElementFromPoint(20, 60).GetAttribute("id"));
    }

    [Theory]
    [InlineData(10, 20, "flat")]
    [InlineData(30, 20, "turned")]
    public void HitTestingPlanesThatCrossTakesTheOneInFrontAtThePoint(int x, int y, string expected)
    {
        // The turned plane goes through the flat one half way across: behind it on the left, in front on the right.
        MutableDocument doc = MutableDocument.Parse(Head + "<div style='transform-style:preserve-3d;width:40px;height:40px'>"
            + "<div id=flat style='" + Box + "'></div><div id=turned style='" + Box + "transform:rotateY(-45deg)'></div></div></body></html>");
        InteractivePage page = InteractivePage.Create(doc, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 100, ViewportHeight = 100 });
        Assert.Equal(expected, page.ElementFromPoint(x, y).GetAttribute("id"));
    }

    [Fact]
    public void HitTestingTakesEachParticipantsOwnDepth()
    {
        // Transforms 2 section 4.1: a child that extends the context has a plane of its own, here behind its parent's.
        MutableDocument doc = MutableDocument.Parse(Head + "<div style='transform-style:preserve-3d;width:40px;height:40px'>"
            + "<div id=front style='width:40px;height:40px;transform-style:preserve-3d'><div id=back style='width:40px;height:40px;transform:translateZ(-20px)'></div></div></div></body></html>");
        InteractivePage page = InteractivePage.Create(doc, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 100, ViewportHeight = 100 });
        Assert.Equal("front", page.ElementFromPoint(20, 20).GetAttribute("id"));
    }

    [Fact]
    public void HitTestingNestedTurnedBoxesUsesTheDepthAtThePoint()
    {
        MutableDocument doc = MutableDocument.Parse("<!DOCTYPE html><html><head><style>html, body { margin: 0; padding: 0; } #scene { width: 400px; height: 400px; position: absolute; border: 1px solid black; perspective: 600px; cursor: crosshair; top: 50px; left: 50px; transform: scale(1.0); } #box1 { width: 400px; height: 400px; position: absolute; top: 0; left: 0; pointer-events: auto; background: lightgreen; transform: translateZ(-40px) rotate3d(0, 1, 0, 40deg); transform-style: preserve-3d; } #box5 { width: 400px; height: 400px; position: absolute; top: 0; left: 0; pointer-events: auto; background: darkviolet; opacity: 0.7; transform: translateZ(0px) rotate3d(0, 1, 0, 100deg); } #box2 { background: green; width: 330px; height: 330px; position: absolute; left: 30px; top: 30px; } #box3 { background: lightyellow; width: 250px; height: 250px; position: absolute; left: 30px; top: 30px; } #box4 { background: blue; width: 180px; height: 180px; position: absolute; left: 40px; top: 40px; }</style></head><body><div id=\"scene\"><div id=\"box1\"><div id=\"box2\"><div id=\"box3\"><div id=\"box4\"></div></div></div><div id=\"box5\"></div></div></div></body></html>");
        InteractivePage page = InteractivePage.Create(doc, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 800, ViewportHeight = 600 });
        (int X, int Y, string Id)[] points = [(90, 30, "box1"), (200, 430, "box1"), (110, 80, "box2"), (245, 390, "box2"), (140, 110, "box3"), (245, 340, "box3"),
            (180, 160, "box4"), (248, 250, "box4"), (255, 170, "box5"), (255, 337, "box5")];
        foreach ((int x, int y, string id) in points)
        {
            Assert.Equal((x, y, id), (x, y, page.ElementFromPoint(x, y).GetAttribute("id")));
        }
    }

    [Fact]
    public void AnAnimatedContextRepaintsLikeAFreshPaint()
    {
        MutableDocument doc = MutableDocument.Parse("<!DOCTYPE html><html><head><style>@keyframes spin{to{transform:rotateY(360deg)}}"
            + "body{margin:0}#c{width:60px;height:60px;transform-style:preserve-3d;animation:spin 1s linear infinite}"
            + "#c div{position:absolute;width:60px;height:60px;background:#f00;transform:translateZ(20px)}#c div+div{background:#00f;transform:translateZ(-20px)}</style></head>"
            + "<body><div id=c><div></div><div></div></div></body></html>");
        InteractivePage page = InteractivePage.Create(doc, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 100, ViewportHeight = 100 }, new InteractionOptions { AnimationStartTime = 0 });
        var painter = new Painter();
        var list = new RetainedDisplayList();
        var paint = new PaintOptions(100, 100) { Scroll = page.Page.Scroll };
        page.Repaint(painter, list, paint);
        var raster = new RasterOptions { Background = PaintColor.White };
        for (int i = 1; i <= 10; i++)
        {
            page.Advance(i * 90);
            if (page.PatchAnimations(painter, list) <= 0)
            {
                page.Repaint(painter, list, paint);
            }

            var fresh = new DisplayList();
            new Painter().Paint(page.Page.Fragments, fresh, paint);
            Assert.True(DisplayListRasterizer.Render(fresh, 100, 100, raster).Pixels.AsSpan().SequenceEqual(DisplayListRasterizer.Render(list.Current, 100, 100, raster).Pixels), "frame " + i);
        }
    }

    [Fact]
    public void ARepaintAfterScrollingAPerspectiveScrollerMovesItsOrigin()
    {
        MutableDocument doc = MutableDocument.Parse(Head + "<div id=h style='width:40px;height:40px;overflow:hidden;perspective:2px;perspective-origin:0 0'>"
            + "<div style='height:40px'></div><div style='width:20px;height:20px;background:#f00;transform:translateZ(1px)'></div><div style='height:60px'></div></div>");
        InteractivePage page = InteractivePage.Create(doc, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 100, ViewportHeight = 100 });
        var painter = new Painter();
        var list = new RetainedDisplayList();
        var paint = new PaintOptions(100, 100) { Scroll = page.Page.Scroll };
        page.Repaint(painter, list, paint);
        page.ScrollTo(doc.GetElementById("h"), new ScrollToOptions { Top = 40 });
        page.Repaint(painter, list, paint);
        RgbaImage img = DisplayListRasterizer.Render(list.Current, 100, 100, new RasterOptions { Background = PaintColor.White });
        // The square is at the top of the scrollport, twice its size about the box's own corner.
        Assert.Equal(Red, Px(img, 30, 30));
    }

    // The planes are sorted and the matrices walked on every frame of an animation in a context.
    [Theory]
    [InlineData("#c{animation:spin 10s linear infinite}")]
    [InlineData("#c div{animation:spin 10s linear infinite}")]
    [InlineData("#c div{animation:fade 10s linear infinite}")]
    public void AnimatingInAContextAllocatesNothingOnceWarm(string motion)
    {
        MutableDocument doc = MutableDocument.Parse("<!DOCTYPE html><html><head><style>@keyframes spin{to{transform:rotateY(360deg)}}@keyframes fade{to{opacity:.3}}"
            + "body{margin:0}#c{width:60px;height:60px;transform-style:preserve-3d;perspective:200px}"
            + "#c div{position:absolute;width:60px;height:60px;background:#f00;transform:translateZ(20px)}#c div+div{background:#00f;transform:translateZ(-20px)}"
            + motion + "</style></head><body><div id=c><div></div><div></div></div></body></html>");
        InteractivePage page = InteractivePage.Create(doc, new HtmlPageOptions(FontProviders.CreateDefault()) { ViewportWidth = 100, ViewportHeight = 100 }, new InteractionOptions { AnimationStartTime = 0 });
        var painter = new Painter();
        var list = new RetainedDisplayList();
        var paint = new PaintOptions(100, 100) { Scroll = page.Page.Scroll };
        page.Repaint(painter, list, paint);
        void Frame(int t)
        {
            page.Advance(t);
            if (page.PatchAnimations(painter, list) <= 0)
            {
                page.Repaint(painter, list, paint);
            }
        }

        for (int t = 16; t < 1600; t += 16)
        {
            Frame(t);
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int t = 1600; t < 2400; t += 16)
        {
            Frame(t);
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }
}
